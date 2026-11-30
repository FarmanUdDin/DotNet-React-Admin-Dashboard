import type { ReactNode } from 'react'
import { Navigate, Outlet, useLocation } from 'react-router-dom'
import { LoadingScreen } from '@/components/ui/Spinner'
import { ForbiddenPage } from '@/components/shared/StatusPages'
import { useAuth } from '../hooks/auth-context'
import { hasPermission, type Permission } from '../permissions'

export interface RedirectState {
  from?: string
}

/**
 * Requires a signed-in user. While the session is being restored it shows a loader instead of
 * redirecting, so a page reload does not bounce the user to /login. Anonymous users are sent to
 * /login with the page they wanted, so they return there after signing in.
 */
export function RequireAuth() {
  const { status } = useAuth()
  const location = useLocation()

  if (status === 'loading') {
    return <LoadingScreen label="Restoring your session…" />
  }

  if (status === 'anonymous') {
    const from = `${location.pathname}${location.search}`
    return <Navigate to="/login" replace state={{ from } satisfies RedirectState} />
  }

  return <Outlet />
}

/** UX only: hides pages the user's role cannot use. The API enforces the same rules. */
export function RequirePermission({ permission, children }: { permission: Permission; children: ReactNode }) {
  const { user } = useAuth()
  return hasPermission(user, permission) ? children : <ForbiddenPage />
}

/** For /login: signed-in users go straight to where they were heading (or the dashboard). */
export function GuestOnly() {
  const { status } = useAuth()
  const location = useLocation()

  if (status === 'loading') {
    return <LoadingScreen label="Checking your session…" />
  }

  if (status === 'authenticated') {
    const from = (location.state as RedirectState | null)?.from
    return <Navigate to={from && from !== '/login' ? from : '/dashboard'} replace />
  }

  return <Outlet />
}
