import { useAuth } from './auth-context'
import { hasPermission, type Permission } from '../permissions'

/** `true` when the signed-in user's roles include the permission (UX only; the API decides). */
export function usePermission(permission: Permission): boolean {
  const { user } = useAuth()
  return hasPermission(user, permission)
}
