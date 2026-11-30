import { useLocation, useNavigate } from 'react-router-dom'
import { BarChart3, ShieldCheck, Users } from 'lucide-react'
import { Alert } from '@/components/ui/Feedback'
import { BrandMark } from '@/components/shared/BrandMark'
import { LoginForm } from '../components/LoginForm'
import { useAuth } from '../hooks/auth-context'
import type { RedirectState } from '../components/RouteGuards'

type LoginLocationState = RedirectState

const highlights = [
  { icon: BarChart3, text: 'Live revenue, orders and product performance' },
  { icon: Users, text: 'Customers, catalog and orders in one place' },
  { icon: ShieldCheck, text: 'Role-based access for admins, managers and staff' },
]

export function LoginPage() {
  const { login, sessionExpired, notice } = useAuth()
  const navigate = useNavigate()
  const location = useLocation()
  const state = location.state as LoginLocationState | null

  const handleLogin = async (request: Parameters<typeof login>[0]) => {
    await login(request)
    const from = state?.from
    void navigate(from && from !== '/login' ? from : '/dashboard', { replace: true })
  }

  return (
    <div className="grid min-h-dvh lg:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)]">
      <aside className="relative hidden flex-col justify-between overflow-hidden bg-sidebar p-12 text-white lg:flex">
        <BrandMark variant="light" />
        <div className="max-w-md">
          <h2 className="text-3xl font-semibold tracking-tight">Run your business from one dashboard.</h2>
          <ul className="mt-8 space-y-4">
            {highlights.map(({ icon: Icon, text }) => (
              <li key={text} className="flex items-center gap-3 text-sidebar-text">
                <span className="flex size-9 items-center justify-center rounded-lg bg-sidebar-hover">
                  <Icon className="size-4.5 text-primary-200" aria-hidden />
                </span>
                {text}
              </li>
            ))}
          </ul>
        </div>
        <p className="text-xs text-sidebar-muted">© {new Date().getFullYear()} AdminFlow</p>
      </aside>

      <main className="flex items-center justify-center px-4 py-12 sm:px-8">
        <div className="w-full max-w-sm">
          <div className="mb-8 lg:hidden">
            <BrandMark />
          </div>
          <h1 className="text-2xl font-semibold tracking-tight text-ink">Sign in</h1>
          <p className="mt-1.5 text-ink-subtle">Welcome back. Enter your credentials to continue.</p>

          <div className="mt-6 space-y-4">
            {notice ? (
              <Alert tone="success">{notice}</Alert>
            ) : sessionExpired ? (
              <Alert tone="info">Your session has ended. Please sign in again.</Alert>
            ) : null}
            <LoginForm onSubmit={handleLogin} />
          </div>

          <p className="mt-8 text-center text-xs text-ink-subtle">
            Accounts are created by an administrator. Ask yours for an invitation.
          </p>
        </div>
      </main>
    </div>
  )
}
