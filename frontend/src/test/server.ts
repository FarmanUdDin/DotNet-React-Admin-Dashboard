import { http, HttpResponse } from 'msw'
import { setupServer } from 'msw/node'
import type { AuthResponse, AuthUser } from '@/features/auth/types/auth'
import type { RoleName } from '@/types/api'

/** `*` matches any origin, so handlers work whatever the jsdom base URL is. */
export const api = (path: string) => `*/api/v1${path}`

export function makeUser(roles: RoleName[] = ['Admin'], overrides: Partial<AuthUser> = {}): AuthUser {
  return {
    id: '7f6b2c1e-0000-4000-8000-000000000001',
    firstName: 'Ada',
    lastName: 'Lovelace',
    email: 'ada@example.test',
    roles,
    ...overrides,
  }
}

export function makeAuthResponse(roles: RoleName[] = ['Admin'], accessToken = 'access-token-1'): AuthResponse {
  return {
    accessToken,
    expiresAtUtc: new Date(Date.now() + 15 * 60_000).toISOString(),
    tokenType: 'Bearer',
    user: makeUser(roles),
  }
}

export const problem = (status: number, title: string, extra: Record<string, unknown> = {}) =>
  HttpResponse.json({ type: 'about:blank', title, status, traceId: 'test-trace', ...extra }, { status, headers: { 'Content-Type': 'application/problem+json' } })

/** Default: no session (refresh fails), like a first visit. Tests override what they need. */
export const server = setupServer(
  http.post(api('/auth/refresh'), () => problem(401, 'The session is invalid or has expired. Please sign in again.', { code: 'auth.invalid_refresh_token' })),
  http.post(api('/auth/logout'), () => new HttpResponse(null, { status: 204 })),
)
