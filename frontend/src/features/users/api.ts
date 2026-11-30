import { keepPreviousData, queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { apiClient } from '@/services/api/api-client'
import type { PagedResult, RoleName } from '@/types/api'

/** UserDetailsResponse (no password hashes, stamps or tokens). */
export interface UserDetails {
  id: string
  firstName: string
  lastName: string
  email: string
  isActive: boolean
  isLockedOut: boolean
  roles: RoleName[]
  createdAt: string
  updatedAt: string
}

/** RoleResponse */
export interface Role {
  id: string
  name: RoleName
  description: string | null
  userCount: number
}

/**
 * PasswordSetupResponse: a single-use token the admin passes to the new user (no password is ever
 * created or shown). The user redeems it with POST /auth/setup-password.
 */
export interface PasswordSetup {
  userId: string
  email: string
  token: string
  expiresAtUtc: string
}

/** CreatedUserResponse */
export interface CreatedUser {
  user: UserDetails
  passwordSetup: PasswordSetup
}

/** CreateUserRequest: no password field exists in the contract. */
export interface CreateUserRequest {
  firstName: string
  lastName: string
  email: string
  roles: RoleName[]
}

/** UpdateUserRequest */
export interface UpdateUserRequest {
  firstName: string
  lastName: string
  email: string
}

export const userKeys = {
  all: ['users'] as const,
  list: (params: Record<string, string | number>) => [...userKeys.all, 'list', params] as const,
  roles: () => ['roles'] as const,
}

export const userQueries = {
  list: (params: Record<string, string | number>) =>
    queryOptions({
      queryKey: userKeys.list(params),
      queryFn: async ({ signal }) => (await apiClient.get<PagedResult<UserDetails>>('/users', { params, signal })).data,
      placeholderData: keepPreviousData,
    }),

  roles: () =>
    queryOptions({
      queryKey: userKeys.roles(),
      queryFn: async ({ signal }) => (await apiClient.get<Role[]>('/roles', { signal })).data,
      staleTime: 60_000,
    }),
}

function useInvalidateUsers() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([queryClient.invalidateQueries({ queryKey: userKeys.all }), queryClient.invalidateQueries({ queryKey: userKeys.roles() })])
}

export function useCreateUser() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: async (request: CreateUserRequest) => (await apiClient.post<CreatedUser>('/users', request)).data,
    onSuccess: () => void invalidate(),
  })
}

export function useUpdateUser() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: async ({ id, request }: { id: string; request: UpdateUserRequest }) =>
      (await apiClient.put<UserDetails>(`/users/${id}`, request)).data,
    onSuccess: () => void invalidate(),
  })
}

export function useSetUserRoles() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: async ({ id, roles }: { id: string; roles: RoleName[] }) =>
      (await apiClient.put<UserDetails>(`/users/${id}/roles`, { roles })).data,
    onSuccess: () => void invalidate(),
  })
}

export function useSetUserStatus() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: async ({ id, isActive }: { id: string; isActive: boolean }) =>
      (await apiClient.patch<UserDetails>(`/users/${id}/status`, { isActive })).data,
    onSuccess: () => void invalidate(),
  })
}

export function useCreatePasswordSetup() {
  return useMutation({
    mutationFn: async (id: string) => (await apiClient.post<PasswordSetup>(`/users/${id}/password-setup`)).data,
  })
}
