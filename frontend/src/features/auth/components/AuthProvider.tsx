import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { onSessionExpired, onSessionRefreshed, refreshSession } from '@/services/auth/session'
import { tokenStore } from '@/services/auth/token-store'
import { authApi } from '../services/auth-api'
import type { AuthUser, LoginRequest } from '../types/auth'
import { AuthContext, type AuthContextValue, type AuthStatus, type LogoutResult } from '../hooks/auth-context'

interface AuthState {
  status: AuthStatus
  user: AuthUser | null
  /** Why the user is anonymous, for a friendly message on the login page. */
  reason?: 'expired'
  notice?: string
}

/**
 * Owns the authentication state. On start-up it tries to restore the session from the HttpOnly
 * refresh cookie before deciding the user is signed out, so protected routes render only once the
 * outcome is known. The access token itself never enters React state or storage.
 */
export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const [state, setState] = useState<AuthState>({ status: 'loading', user: null })

  useEffect(() => {
    let active = true

    // Single-flight: React StrictMode's double effect shares the same refresh request.
    refreshSession()
      .then((response) => {
        if (active) setState({ status: 'authenticated', user: response.user })
      })
      .catch(() => {
        if (active) setState({ status: 'anonymous', user: null })
      })

    const unsubscribeRefreshed = onSessionRefreshed((response) => {
      setState({ status: 'authenticated', user: response.user })
    })

    const unsubscribeExpired = onSessionExpired(() => {
      queryClient.clear()
      setState({ status: 'anonymous', user: null, reason: 'expired' })
    })

    return () => {
      active = false
      unsubscribeRefreshed()
      unsubscribeExpired()
    }
  }, [queryClient])

  const login = useCallback(
    async (request: LoginRequest) => {
      const response = await authApi.login(request)
      queryClient.clear()
      tokenStore.set(response.accessToken)
      setState({ status: 'authenticated', user: response.user })
      return response.user
    },
    [queryClient],
  )

  /** Clears local state even if the server cannot be reached; the result says which happened. */
  const logout = useCallback(async (): Promise<LogoutResult> => {
    let serverConfirmed = true
    try {
      await authApi.logout()
    } catch {
      serverConfirmed = false
    } finally {
      tokenStore.clear()
      queryClient.clear()
      setState({ status: 'anonymous', user: null })
    }

    return { serverConfirmed }
  }, [queryClient])

  /** For flows where the server already ended the session (e.g. after a password change). */
  const endSessionLocally = useCallback(
    (notice?: string) => {
      tokenStore.clear()
      queryClient.clear()
      setState({ status: 'anonymous', user: null, notice })
    },
    [queryClient],
  )

  const value = useMemo<AuthContextValue>(
    () => ({
      status: state.status,
      user: state.user,
      sessionExpired: state.reason === 'expired',
      notice: state.notice ?? null,
      login,
      logout,
      refresh: refreshSession,
      endSessionLocally,
    }),
    [state, login, logout, endSessionLocally],
  )

  return <AuthContext value={value}>{children}</AuthContext>
}
