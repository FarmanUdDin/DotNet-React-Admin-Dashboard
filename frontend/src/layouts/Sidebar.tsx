import { NavLink } from 'react-router-dom'
import { ChevronsLeft, ChevronsRight, LogOut, X } from 'lucide-react'
import { BrandMark } from '@/components/shared/BrandMark'
import { useAuth } from '@/features/auth/hooks/auth-context'
import { cn } from '@/utils/cn'
import { visibleNavigation } from './navigation'

interface SidebarProps {
  collapsed: boolean
  onToggleCollapsed: () => void
  /** Mobile drawer state. */
  mobileOpen: boolean
  onCloseMobile: () => void
  onLogout: () => void
}

export function Sidebar({ collapsed, onToggleCollapsed, mobileOpen, onCloseMobile, onLogout }: SidebarProps) {
  const { user } = useAuth()
  const items = visibleNavigation(user)

  const content = (compact: boolean) => (
    <div className="flex h-full flex-col">
      <div className={cn('flex h-16 shrink-0 items-center border-b border-white/5', compact ? 'justify-center px-2' : 'justify-between px-5')}>
        <BrandMark variant="light" showName={!compact} />
      </div>

      <nav aria-label="Main navigation" className="flex-1 overflow-y-auto px-3 py-4">
        <ul className="space-y-1">
          {items.map(({ label, to, icon: Icon, comingSoon }) => (
            <li key={to}>
              {comingSoon ? (
                <span
                  aria-disabled="true"
                  title={`${label} (coming soon)`}
                  className={cn('flex h-10 cursor-not-allowed items-center gap-3 rounded-control px-3 text-sidebar-muted/70', compact && 'justify-center px-0')}
                >
                  <Icon className="size-[18px] shrink-0" aria-hidden />
                  {!compact && (
                    <>
                      <span className="flex-1">{label}</span>
                      <span className="rounded bg-white/5 px-1.5 py-0.5 text-[10px] font-medium tracking-wide uppercase">Soon</span>
                    </>
                  )}
                  {compact && <span className="sr-only">{label} (coming soon)</span>}
                </span>
              ) : (
                <NavLink
                  to={to}
                  onClick={onCloseMobile}
                  title={compact ? label : undefined}
                  className={({ isActive }) =>
                    cn(
                      'flex h-10 items-center gap-3 rounded-control px-3 font-medium transition-colors',
                      compact && 'justify-center px-0',
                      isActive ? 'bg-sidebar-active text-white shadow-sm' : 'text-sidebar-text hover:bg-sidebar-hover hover:text-white',
                    )
                  }
                >
                  {({ isActive }) => (
                    <>
                      <Icon className={cn('size-[18px] shrink-0', isActive ? 'text-primary-200' : undefined)} aria-hidden />
                      {compact ? <span className="sr-only">{label}</span> : label}
                    </>
                  )}
                </NavLink>
              )}
            </li>
          ))}
        </ul>
      </nav>

      <div className="space-y-1 border-t border-white/5 p-3">
        <button
          type="button"
          onClick={onLogout}
          title={compact ? 'Sign out' : undefined}
          className={cn('flex h-10 w-full items-center gap-3 rounded-control px-3 font-medium text-sidebar-text hover:bg-sidebar-hover hover:text-white', compact && 'justify-center px-0')}
        >
          <LogOut className="size-[18px] shrink-0" aria-hidden />
          {compact ? <span className="sr-only">Sign out</span> : 'Sign out'}
        </button>
      </div>
    </div>
  )

  return (
    <>
      {/* Desktop: persistent, collapsible. */}
      <aside className={cn('fixed inset-y-0 left-0 z-30 hidden bg-sidebar transition-[width] duration-200 lg:block', collapsed ? 'w-[72px]' : 'w-64')}>
        {content(collapsed)}
        <button
          type="button"
          onClick={onToggleCollapsed}
          aria-label={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
          aria-expanded={!collapsed}
          className="absolute top-20 -right-3 flex size-6 items-center justify-center rounded-full border border-line bg-surface text-ink-muted shadow-card hover:text-ink"
        >
          {collapsed ? <ChevronsRight className="size-3.5" aria-hidden /> : <ChevronsLeft className="size-3.5" aria-hidden />}
        </button>
      </aside>

      {/* Mobile and tablet: off-canvas drawer. */}
      {mobileOpen && (
        <div className="fixed inset-0 z-40 lg:hidden" role="dialog" aria-modal="true" aria-label="Navigation">
          <div className="absolute inset-0 bg-ink/40" onClick={onCloseMobile} aria-hidden />
          <aside className="absolute inset-y-0 left-0 w-72 max-w-[85vw] bg-sidebar shadow-popover">
            {content(false)}
            <button
              type="button"
              onClick={onCloseMobile}
              aria-label="Close navigation"
              className="absolute top-4 right-3 rounded-control p-1.5 text-sidebar-text hover:bg-sidebar-hover hover:text-white"
            >
              <X className="size-5" aria-hidden />
            </button>
          </aside>
        </div>
      )}
    </>
  )
}
