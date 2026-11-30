import { cn } from '@/utils/cn'

const sizes = { sm: 'size-4 border-2', md: 'size-6 border-2', lg: 'size-10 border-[3px]' }

export function Spinner({ size = 'md', className, label }: { size?: keyof typeof sizes; className?: string; label?: string }) {
  return (
    <span
      role={label ? 'status' : undefined}
      aria-label={label}
      aria-hidden={label ? undefined : true}
      className={cn('inline-block animate-spin rounded-full border-current border-r-transparent text-primary-600', sizes[size], className)}
    />
  )
}

/** Full-height loading state, e.g. while the session is being restored. */
export function LoadingScreen({ label = 'Loading…' }: { label?: string }) {
  return (
    <div className="flex min-h-[50vh] flex-1 flex-col items-center justify-center gap-3 text-ink-subtle">
      <Spinner size="lg" label={label} />
      <p className="text-sm">{label}</p>
    </div>
  )
}
