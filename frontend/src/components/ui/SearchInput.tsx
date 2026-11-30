import { useEffect, useState } from 'react'
import { Search, X } from 'lucide-react'
import { cn } from '@/utils/cn'

interface SearchInputProps {
  value: string
  onChange: (value: string) => void
  placeholder?: string
  label?: string
  /** Debounce before onChange fires, so each keystroke does not trigger a request. */
  delayMs?: number
  className?: string
}

export function SearchInput({ value, onChange, placeholder = 'Search…', label = 'Search', delayMs = 300, className }: SearchInputProps) {
  const [draft, setDraft] = useState(value)

  // Keep the draft in sync when the value changes from outside (e.g. back navigation).
  const [previousValue, setPreviousValue] = useState(value)
  if (value !== previousValue) {
    setPreviousValue(value)
    setDraft(value)
  }

  useEffect(() => {
    if (draft === value) {
      return
    }

    const timer = window.setTimeout(() => onChange(draft.trim()), delayMs)
    return () => window.clearTimeout(timer)
  }, [draft, value, onChange, delayMs])

  return (
    <div className={cn('relative w-full', className ?? 'sm:max-w-xs')}>
      <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-ink-subtle" aria-hidden />
      <input
        type="search"
        aria-label={label}
        value={draft}
        onChange={(event) => setDraft(event.target.value)}
        placeholder={placeholder}
        maxLength={100}
        className="h-10 w-full rounded-control border border-line-strong bg-surface pr-9 pl-9 text-sm shadow-sm placeholder:text-ink-subtle focus:border-primary-500 focus:ring-2 focus:ring-primary-100 focus:outline-none [&::-webkit-search-cancel-button]:hidden"
      />
      {draft && (
        <button
          type="button"
          onClick={() => {
            setDraft('')
            onChange('')
          }}
          aria-label="Clear search"
          className="absolute top-1/2 right-2 -translate-y-1/2 rounded p-1 text-ink-subtle hover:text-ink"
        >
          <X className="size-4" aria-hidden />
        </button>
      )}
    </div>
  )
}
