import type { RoleName } from '@/types/api'

/** AdminFlow.Application.Features.Authentication.DTOs.UserResponse */
export interface AuthUser {
  id: string
  firstName: string
  lastName: string
  email: string
  roles: RoleName[]
}

/**
 * AdminFlow.Application.Features.Authentication.DTOs.AuthResponse, returned by login and refresh.
 * The refresh token is deliberately absent: it only travels in the HttpOnly cookie.
 */
export interface AuthResponse {
  accessToken: string
  expiresAtUtc: string
  tokenType: 'Bearer'
  user: AuthUser
}

/** LoginRequest */
export interface LoginRequest {
  email: string
  password: string
}

/** SetupPasswordRequest (redeems an administrator invitation) */
export interface SetupPasswordRequest {
  email: string
  token: string
  newPassword: string
  confirmNewPassword: string
}

/** ChangePasswordRequest */
export interface ChangePasswordRequest {
  currentPassword: string
  newPassword: string
  confirmNewPassword: string
}
