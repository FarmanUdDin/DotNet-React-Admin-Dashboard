import { createContext, use } from 'react'
import type { AuthResponse, AuthUser, LoginRequest } from '../types/auth'

export type AuthStatus = 'loading' | 'authenticated' | 'anonymous'

export interface LogoutResult {
  /** False when the logout request failed: the server-side session may still be active. */
  serverConfirmed: boolean
}

export interface AuthContextValue {
  status: AuthStatus
  user: AuthUser | null
  /** True when the session ended because refreshing failed (not a deliberate logout). */
  sessionExpired: boolean
  /** A message for the login page after a flow that deliberately ended the session. */
  notice: string | null
  login: (request: LoginRequest) => Promise<AuthUser>
  logout: () => Promise<LogoutResult>
  refresh: () => Promise<AuthResponse>
  /** For flows where the server already ended the session, e.g. a password change. */
  endSessionLocally: (notice?: string) => void
}

export const AuthContext = createContext<AuthContextValue | null>(null)

export function useAuth(): AuthContextValue {
  const context = use(AuthContext)
  if (!context) {
    throw new Error('useAuth must be used inside <AuthProvider>.')
  }

  return context
}
