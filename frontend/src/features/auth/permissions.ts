import type { RoleName } from '@/types/api'
import type { AuthUser } from './types/auth'

/**
 * Mirrors the backend authorization policies (AdminFlow.API.Authorization.AuthorizationPolicies).
 * Used only to shape the UI: hiding navigation and showing an access-denied page. The API enforces
 * every rule on its own and is the real security boundary.
 */
export const permissions = {
  viewDashboard: ['Admin', 'Manager', 'Staff'],
  manageUsers: ['Admin'],
  manageProducts: ['Admin', 'Manager'],
  viewProducts: ['Admin', 'Manager', 'Staff'],
  manageCustomers: ['Admin', 'Manager'],
  viewCustomers: ['Admin', 'Manager', 'Staff'],
  processOrders: ['Admin', 'Manager', 'Staff'],
  manageOrders: ['Admin', 'Manager'],
  viewReports: ['Admin', 'Manager'],
} as const satisfies Record<string, readonly RoleName[]>

export type Permission = keyof typeof permissions

export function hasPermission(user: AuthUser | null | undefined, permission: Permission): boolean {
  if (!user) {
    return false
  }

  const allowed: readonly RoleName[] = permissions[permission]
  return user.roles.some((role) => allowed.includes(role))
}

/** The role shown in the UI: the most privileged one the user holds. */
export function primaryRole(user: AuthUser): RoleName | undefined {
  return (['Admin', 'Manager', 'Staff'] as const).find((role) => user.roles.includes(role))
}
