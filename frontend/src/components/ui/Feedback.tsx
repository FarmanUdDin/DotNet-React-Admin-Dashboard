import type { ReactNode } from 'react'
import { AlertTriangle, Inbox, RotateCcw } from 'lucide-react'
import { cn } from '@/utils/cn'
import { Button } from './Button'

export function Skeleton({ className }: { className?: string }) {
  return <div aria-hidden className={cn('animate-pulse rounded-md bg-line/70', className)} />
}

interface EmptyStateProps {
  title: string
  description?: string
  icon?: ReactNode
  action?: ReactNode
  className?: string
}

export function EmptyState({ title, description, icon, action, className }: EmptyStateProps) {
  return (
    <div className={cn('flex flex-col items-center justify-center gap-2 px-6 py-10 text-center', className)}>
      <div className="mb-1 flex size-10 items-center justify-center rounded-full bg-surface-muted text-ink-subtle">
        {icon ?? <Inbox className="size-5" aria-hidden />}
      </div>
      <p className="font-medium text-ink">{title}</p>
      {description && <p className="max-w-sm text-sm text-ink-subtle">{description}</p>}
      {action}
    </div>
  )
}

interface ErrorStateProps {
  title?: string
  message: string
  onRetry?: () => void
  retrying?: boolean
  className?: string
}

/** Shown when a query fails: never replaced with fake data. */
export function ErrorState({ title = 'Could not load data', message, onRetry, retrying, className }: ErrorStateProps) {
  return (
    <div role="alert" className={cn('flex flex-col items-center justify-center gap-2 px-6 py-10 text-center', className)}>
      <div className="mb-1 flex size-10 items-center justify-center rounded-full bg-danger-50 text-danger-600">
        <AlertTriangle className="size-5" aria-hidden />
      </div>
      <p className="font-medium text-ink">{title}</p>
      <p className="max-w-md text-sm text-ink-subtle">{message}</p>
      {onRetry && (
        <Button variant="secondary" size="sm" onClick={onRetry} loading={retrying} icon={<RotateCcw className="size-3.5" aria-hidden />}>
          Try again
        </Button>
      )}
    </div>
  )
}

/** Inline alert for form-level messages. */
export function Alert({ tone = 'danger', children }: { tone?: 'danger' | 'info' | 'success'; children: ReactNode }) {
  const styles = {
    danger: 'border-danger-700/20 bg-danger-50 text-danger-700',
    info: 'border-info-700/20 bg-info-50 text-info-700',
    success: 'border-success-700/20 bg-success-50 text-success-700',
  }

  return (
    <div role={tone === 'danger' ? 'alert' : 'status'} className={cn('rounded-control border px-3 py-2.5 text-sm', styles[tone])}>
      {children}
    </div>
  )
}
