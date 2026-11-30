import { useId, type ReactNode } from 'react'
import { Spinner } from '@/components/ui/Spinner'
import { SearchInput } from '@/components/ui/SearchInput'

interface SearchPickerProps<T> {
  label: string
  placeholder: string
  term: string
  onTermChange: (term: string) => void
  items: T[] | undefined
  isFetching: boolean
  errorText?: string
  itemKey: (item: T) => string
  renderItem: (item: T) => ReactNode
  onSelect: (item: T) => void
  isDisabled?: (item: T) => boolean
  emptyText: string
}

/**
 * Server-side search with a short result list (the API filters; nothing is loaded wholesale).
 * Results are plain buttons, so they work with keyboard and screen readers.
 */
export function SearchPicker<T>({
  label,
  placeholder,
  term,
  onTermChange,
  items,
  isFetching,
  errorText,
  itemKey,
  renderItem,
  onSelect,
  isDisabled,
  emptyText,
}: SearchPickerProps<T>) {
  const listId = useId()

  return (
    <div className="space-y-2">
      <div className="flex items-center gap-2">
        <SearchInput value={term} onChange={onTermChange} placeholder={placeholder} label={label} className="sm:max-w-none" delayMs={250} />
        {isFetching && <Spinner size="sm" label="Searching" />}
      </div>
      {errorText ? (
        <p role="alert" className="text-sm text-danger-700">
          {errorText}
        </p>
      ) : (
        <ul id={listId} aria-label={`${label} results`} className="max-h-60 divide-y divide-line overflow-y-auto rounded-control border border-line">
          {items?.length === 0 && <li className="px-3 py-2.5 text-sm text-ink-subtle">{emptyText}</li>}
          {items?.map((item) => (
            <li key={itemKey(item)}>
              <button
                type="button"
                onClick={() => onSelect(item)}
                disabled={isDisabled?.(item)}
                className="flex w-full items-center justify-between gap-3 px-3 py-2.5 text-left text-sm hover:bg-surface-muted focus-visible:bg-surface-muted disabled:cursor-not-allowed disabled:opacity-50"
              >
                {renderItem(item)}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
