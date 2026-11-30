import { Link } from 'react-router-dom'
import { Compass, ShieldAlert } from 'lucide-react'
import type { ReactNode } from 'react'

function StatusPage({ icon, code, title, message }: { icon: ReactNode; code: string; title: string; message: string }) {
  return (
    <div className="flex min-h-[60vh] flex-col items-center justify-center px-6 text-center">
      <div className="mb-4 flex size-14 items-center justify-center rounded-full bg-surface text-primary-600 shadow-card ring-1 ring-line">
        {icon}
      </div>
      <p className="text-sm font-semibold text-primary-600">{code}</p>
      <h1 className="mt-1 text-2xl font-semibold tracking-tight text-ink">{title}</h1>
      <p className="mt-2 max-w-md text-ink-subtle">{message}</p>
      <Link
        to="/dashboard"
        className="mt-6 inline-flex h-9 items-center rounded-control bg-primary-600 px-4 text-sm font-medium text-white shadow-sm hover:bg-primary-700"
      >
        Back to dashboard
      </Link>
    </div>
  )
}

export function ForbiddenPage() {
  return (
    <StatusPage
      icon={<ShieldAlert className="size-7" aria-hidden />}
      code="403"
      title="Access denied"
      message="Your role does not include access to this page. Contact an administrator if you need it."
    />
  )
}

export function NotFoundPage() {
  return (
    <StatusPage
      icon={<Compass className="size-7" aria-hidden />}
      code="404"
      title="Page not found"
      message="The page you are looking for does not exist or has moved."
    />
  )
}
