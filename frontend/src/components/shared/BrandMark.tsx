import { cn } from '@/utils/cn'

/** AdminFlow logo: icon plus wordmark (the wordmark can be hidden in the collapsed sidebar). */
export function BrandMark({ variant = 'dark', showName = true }: { variant?: 'dark' | 'light'; showName?: boolean }) {
  return (
    <span className="inline-flex items-center gap-2.5">
      <svg viewBox="0 0 32 32" className="size-8 shrink-0" aria-hidden>
        <rect width="32" height="32" rx="8" fill={variant === 'light' ? '#1a2a55' : '#0f1b3d'} />
        <path d="M9 22.5 15.2 9h1.6L23 22.5h-3.1l-1.3-3h-5.2l-1.3 3H9Zm5.4-5.6h3.2L16 13.1l-1.6 3.8Z" fill="#60a5fa" />
      </svg>
      {showName && (
        <span className={cn('text-lg font-semibold tracking-tight', variant === 'light' ? 'text-white' : 'text-ink')}>AdminFlow</span>
      )}
    </span>
  )
}
