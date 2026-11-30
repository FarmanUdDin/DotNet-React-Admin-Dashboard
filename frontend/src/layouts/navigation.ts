import type { LucideIcon } from 'lucide-react'
import { BarChart3, FolderTree, LayoutDashboard, Package, ShoppingCart, UserCircle, Users, UsersRound } from 'lucide-react'
import { hasPermission, type Permission } from '@/features/auth/permissions'
import type { AuthUser } from '@/features/auth/types/auth'
import type { RoleName } from '@/types/api'

export interface NavItem {
  label: string
  to: string
  icon: LucideIcon
  /** Backend policy the page needs. */
  permission?: Permission
  /** Narrower audience than the permission, where the navigation spec requires it. */
  roles?: readonly RoleName[]
  /** Shown but disabled: planned for a later milestone. */
  comingSoon?: boolean
}

/**
 * Sidebar entries. Visibility follows the backend policies:
 * - Admin: everything.
 * - Manager: dashboard, catalog, customers, orders.
 * - Staff: dashboard, customers, orders.
 */
export const navigation: readonly NavItem[] = [
  { label: 'Dashboard', to: '/dashboard', icon: LayoutDashboard, permission: 'viewDashboard' },
  { label: 'Users', to: '/users', icon: Users, permission: 'manageUsers' },
  { label: 'Products', to: '/products', icon: Package, permission: 'manageProducts' },
  { label: 'Categories', to: '/categories', icon: FolderTree, permission: 'manageProducts' },
  { label: 'Customers', to: '/customers', icon: UsersRound, permission: 'viewCustomers' },
  { label: 'Orders', to: '/orders', icon: ShoppingCart, permission: 'processOrders' },
  { label: 'Reports', to: '/reports', icon: BarChart3, permission: 'viewReports', roles: ['Admin'], comingSoon: true },
  { label: 'Profile', to: '/profile', icon: UserCircle },
]

export function visibleNavigation(user: AuthUser | null): NavItem[] {
  if (!user) {
    return []
  }

  return navigation.filter(
    (item) =>
      (!item.permission || hasPermission(user, item.permission)) &&
      (!item.roles || item.roles.some((role) => user.roles.includes(role))),
  )
}
