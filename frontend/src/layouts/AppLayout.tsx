import { Suspense, useCallback, useEffect, useState } from 'react'
import { Outlet, useLocation, useMatches, useNavigate } from 'react-router-dom'
import { LoadingScreen } from '@/components/ui/Spinner'
import { useToast } from '@/components/ui/toast-context'
import { ErrorBoundary } from '@/components/shared/ErrorBoundary'
import { useAuth } from '@/features/auth/hooks/auth-context'
import { cn } from '@/utils/cn'
import { Breadcrumbs } from './Breadcrumbs'
import type { RouteHandle } from './route-handle'
import { Sidebar } from './Sidebar'
import { Topbar } from './Topbar'

const COLLAPSE_KEY = 'adminflow:sidebar-collapsed'

function readCollapsed(): boolean {
  try {
    return localStorage.getItem(COLLAPSE_KEY) === '1'
  } catch {
    return false
  }
}

/** The authenticated shell: sidebar, top bar and the routed page. */
export function AppLayout() {
  const { logout } = useAuth()
  const toast = useToast()
  const navigate = useNavigate()
  const location = useLocation()
  const matches = useMatches()
  const [collapsed, setCollapsed] = useState(readCollapsed)
  const [mobileOpen, setMobileOpen] = useState(false)

  const title =
    [...matches].reverse().map((match) => (match.handle as RouteHandle | undefined)?.title).find(Boolean) ?? 'AdminFlow'

  useEffect(() => {
    document.title = `${title} · AdminFlow`
    // Public pages (login, password setup) have no layout; don't leave a stale page title behind.
    return () => {
      document.title = 'AdminFlow'
    }
  }, [title])

  // Close the drawer on navigation and on Escape.
  const [previousPath, setPreviousPath] = useState(location.pathname)
  if (location.pathname !== previousPath) {
    setPreviousPath(location.pathname)
    setMobileOpen(false)
  }

  useEffect(() => {
    if (!mobileOpen) return
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setMobileOpen(false)
    }
    document.addEventListener('keydown', onKeyDown)
    return () => document.removeEventListener('keydown', onKeyDown)
  }, [mobileOpen])

  const toggleCollapsed = () => {
    setCollapsed((value) => {
      try {
        localStorage.setItem(COLLAPSE_KEY, value ? '0' : '1')
      } catch {
        // A UI preference only; ignore storage failures.
      }
      return !value
    })
  }

  const handleLogout = useCallback(async () => {
    const { serverConfirmed } = await logout()
    if (serverConfirmed) {
      toast.success('Signed out', 'Your session has ended.')
    } else {
      toast.warning(
        'Signed out on this device only',
        'The server could not be reached, so the session could not be revoked. Sign in and out again once you are back online.',
      )
    }

    void navigate('/login', { replace: true })
  }, [logout, navigate, toast])

  return (
    <div className="min-h-dvh">
      <a href="#main" className="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-50 focus:rounded-control focus:bg-surface focus:px-3 focus:py-2 focus:shadow-popover">
        Skip to content
      </a>
      <Sidebar
        collapsed={collapsed}
        onToggleCollapsed={toggleCollapsed}
        mobileOpen={mobileOpen}
        onCloseMobile={() => setMobileOpen(false)}
        onLogout={() => void handleLogout()}
      />
      <div className={cn('flex min-h-dvh flex-col transition-[padding] duration-200', collapsed ? 'lg:pl-[72px]' : 'lg:pl-64')}>
        <Topbar title={title} onOpenMobileNav={() => setMobileOpen(true)} onLogout={() => void handleLogout()} />
        <main id="main" className="mx-auto w-full max-w-7xl flex-1 px-4 py-6 sm:px-6 lg:px-8">
          <Breadcrumbs />
          <ErrorBoundary resetKey={location.pathname}>
            <Suspense fallback={<LoadingScreen />}>
              <Outlet />
            </Suspense>
          </ErrorBoundary>
        </main>
      </div>
    </div>
  )
}
