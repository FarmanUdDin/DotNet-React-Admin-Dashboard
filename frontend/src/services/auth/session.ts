import { apiClient } from '@/services/api/api-client'
import { installAuthInterceptors } from '@/services/api/auth-interceptor'
import { authApi } from '@/features/auth/services/auth-api'
import type { AuthResponse } from '@/features/auth/types/auth'
import { tokenStore } from './token-store'

type Listener<T> = (value: T) => void

const refreshedListeners = new Set<Listener<AuthResponse>>()
const expiredListeners = new Set<Listener<void>>()

let inFlightRefresh: Promise<AuthResponse> | null = null

const LOCK_NAME = 'adminflow-session-refresh'

/**
 * Runs `task` while holding a cross-tab Web Lock, so two tabs never present the same refresh
 * token at once (the API treats concurrent use of one refresh token as reuse and ends the
 * session). The second tab waits and then sends the already-rotated cookie.
 */
async function withCrossTabLock<T>(task: () => Promise<T>): Promise<T> {
  if (typeof navigator !== 'undefined' && 'locks' in navigator) {
    return navigator.locks.request(LOCK_NAME, task)
  }

  return task()
}

/**
 * Exchanges the HttpOnly refresh cookie for a new access token. Single-flight: concurrent callers
 * in this tab (several requests receiving 401 at once, or React StrictMode effects) all share one
 * request, so the refresh token is presented exactly once.
 */
export function refreshSession(): Promise<AuthResponse> {
  inFlightRefresh ??= withCrossTabLock(() => authApi.refresh())
    .then((response) => {
      tokenStore.set(response.accessToken)
      refreshedListeners.forEach((listener) => listener(response))
      return response
    })
    .finally(() => {
      inFlightRefresh = null
    })

  return inFlightRefresh
}

/** Notifies listeners that the session has ended (refresh failed) and drops the token. */
export function expireSession(): void {
  tokenStore.clear()
  expiredListeners.forEach((listener) => listener())
}

/** Fires after every successful refresh, including interceptor-driven ones (roles may have changed). */
export function onSessionRefreshed(listener: Listener<AuthResponse>): () => void {
  refreshedListeners.add(listener)
  return () => refreshedListeners.delete(listener)
}

export function onSessionExpired(listener: Listener<void>): () => void {
  expiredListeners.add(listener)
  return () => expiredListeners.delete(listener)
}

installAuthInterceptors(apiClient, {
  getAccessToken: tokenStore.get,
  refreshAccessToken: () => refreshSession().then((response) => response.accessToken),
  onSessionExpired: expireSession,
})
