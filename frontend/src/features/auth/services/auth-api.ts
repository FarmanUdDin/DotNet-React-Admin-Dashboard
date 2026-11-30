import { apiClient } from '@/services/api/api-client'
import type { AuthResponse, AuthUser, ChangePasswordRequest, LoginRequest, SetupPasswordRequest } from '../types/auth'

/**
 * The real AuthController contract (backend/src/AdminFlow.API/Controllers/AuthController.cs).
 * Login, refresh and logout never trigger the 401-refresh logic themselves.
 */
export const authApi = {
  /** POST /auth/login → 200 AuthResponse; sets the HttpOnly refresh cookie. */
  async login(request: LoginRequest): Promise<AuthResponse> {
    const { data } = await apiClient.post<AuthResponse>('/auth/login', request, { skipAuth: true, skipAuthRefresh: true })
    return data
  },

  /**
   * POST /auth/refresh → 200 AuthResponse and a rotated cookie. Authenticated by the cookie and
   * protected by the X-Requested-With header (set on the client by default).
   */
  async refresh(): Promise<AuthResponse> {
    const { data } = await apiClient.post<AuthResponse>('/auth/refresh', null, { skipAuth: true, skipAuthRefresh: true })
    return data
  },

  /** POST /auth/logout → 204; revokes the refresh token and clears the cookie. */
  async logout(): Promise<void> {
    await apiClient.post('/auth/logout', null, { skipAuth: true, skipAuthRefresh: true })
  },

  /**
   * POST /auth/setup-password → 204. Redeems an administrator invitation (single-use token) and
   * sets the account's first password. Anonymous; the response is identical for unknown emails
   * and invalid tokens.
   */
  async setupPassword(request: SetupPasswordRequest): Promise<void> {
    await apiClient.post('/auth/setup-password', request, { skipAuth: true, skipAuthRefresh: true })
  },

  /** GET /auth/me → current user with fresh roles. */
  async me(signal?: AbortSignal): Promise<AuthUser> {
    const { data } = await apiClient.get<AuthUser>('/auth/me', { signal })
    return data
  },

  /** POST /auth/change-password → 204; the backend then ends every session of the user. */
  async changePassword(request: ChangePasswordRequest): Promise<void> {
    await apiClient.post('/auth/change-password', request)
  },
}
