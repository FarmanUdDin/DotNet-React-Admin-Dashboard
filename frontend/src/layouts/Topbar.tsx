import { useNavigate } from 'react-router-dom'
import { ChevronDown, LogOut, Menu, UserCircle } from 'lucide-react'
import { Dropdown, DropdownItem } from '@/components/ui/Dropdown'
import { useAuth } from '@/features/auth/hooks/auth-context'
import { primaryRole } from '@/features/auth/permissions'
import { initials } from '@/utils/format'

interface TopbarProps {
  title: string
  onOpenMobileNav: () => void
  onLogout: () => void
}

export function Topbar({ title, onOpenMobileNav, onLogout }: TopbarProps) {
  const { user } = useAuth()
  const navigate = useNavigate()

  return (
    <header className="sticky top-0 z-20 flex h-16 items-center gap-3 border-b border-line bg-surface/90 px-4 backdrop-blur sm:px-6">
      <button
        type="button"
        onClick={onOpenMobileNav}
        aria-label="Open navigation"
        className="-ml-1 rounded-control p-2 text-ink-muted hover:bg-surface-muted hover:text-ink lg:hidden"
      >
        <Menu className="size-5" aria-hidden />
      </button>

      <h1 className="min-w-0 flex-1 truncate text-lg font-semibold tracking-tight text-ink">{title}</h1>

      {user && (
        <Dropdown
          triggerLabel={`Account menu for ${user.firstName} ${user.lastName}`}
          trigger={
            <>
              <span className="flex size-9 items-center justify-center rounded-full bg-primary-600 text-sm font-semibold text-white" aria-hidden>
                {initials(user.firstName, user.lastName)}
              </span>
              <span className="hidden text-left leading-tight sm:block">
                <span className="block text-sm font-medium text-ink">
                  {user.firstName} {user.lastName}
                </span>
                <span className="block text-xs text-ink-subtle">{primaryRole(user) ?? 'User'}</span>
              </span>
              <ChevronDown className="hidden size-4 text-ink-subtle sm:block" aria-hidden />
            </>
          }
        >
          {(close) => (
            <>
              <div className="border-b border-line px-3 py-2.5">
                <p className="truncate text-sm font-medium text-ink">
                  {user.firstName} {user.lastName}
                </p>
                <p className="truncate text-xs text-ink-subtle">{user.email}</p>
              </div>
              <DropdownItem
                icon={<UserCircle className="size-4 text-ink-subtle" aria-hidden />}
                onSelect={() => {
                  close()
                  void navigate('/profile')
                }}
              >
                Profile
              </DropdownItem>
              <DropdownItem
                icon={<LogOut className="size-4 text-ink-subtle" aria-hidden />}
                onSelect={() => {
                  close()
                  onLogout()
                }}
              >
                Sign out
              </DropdownItem>
            </>
          )}
        </Dropdown>
      )}
    </header>
  )
}
