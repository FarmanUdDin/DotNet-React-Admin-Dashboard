import type { ReactNode } from 'react'
import { useAuth } from '../hooks/auth-context'
import { hasPermission, type Permission } from '../permissions'

/**
 * Renders children only when the signed-in user's roles allow the action. This is UX only:
 * the API authorizes every request independently, so hiding a button is never the protection.
 */
export function Can({ permission, children, fallback = null }: { permission: Permission; children: ReactNode; fallback?: ReactNode }) {
  const { user } = useAuth()
  return hasPermission(user, permission) ? children : fallback
}
