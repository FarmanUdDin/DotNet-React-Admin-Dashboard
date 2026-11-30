import { useCallback, type ReactNode } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router-dom'
import { Card } from '@/components/ui/Card'
import { EmptyState, ErrorState, Skeleton } from '@/components/ui/Feedback'
import { Select } from '@/components/ui/Field'
import { Pagination } from '@/components/ui/Pagination'
import { SearchInput } from '@/components/ui/SearchInput'
import { Table, TBody, Td, Th, THead } from '@/components/ui/Table'
import { apiClient } from '@/services/api/api-client'
import { errorMessage } from '@/services/api/api-error'
import type { PagedResult } from '@/types/api'
import { cn } from '@/utils/cn'
import { formatNumber } from '@/utils/format'

export interface Column<T> {
  header: string
  cell: (row: T) => ReactNode
  className?: string
  /** Hide on narrow screens; the key information should stay in an always-visible column. */
  hideOnMobile?: boolean
}

export interface ListFilter {
  /** Query-string parameter sent to the API, e.g. `isActive` or `status`. */
  param: string
  label: string
  options: readonly { value: string; label: string }[]
}

interface ResourceListPageProps<T> {
  /** Cache key prefix, e.g. `products`. */
  resource: string
  /** API path relative to the base URL, e.g. `/products`. */
  endpoint: string
  description: string
  columns: readonly Column<T>[]
  rowKey: (row: T) => string
  searchPlaceholder: string
  filters?: readonly ListFilter[]
  emptyTitle: string
  pageSize?: number
}

/**
 * A server-driven list: search, filters and pagination are sent to the API, and the URL keeps them,
 * so views can be shared and survive reloads. No data is held or filtered client-side.
 */
export function ResourceListPage<T>({
  resource,
  endpoint,
  description,
  columns,
  rowKey,
  searchPlaceholder,
  filters = [],
  emptyTitle,
  pageSize = 10,
}: ResourceListPageProps<T>) {
  const [searchParams, setSearchParams] = useSearchParams()
  const page = Math.max(1, Number(searchParams.get('page')) || 1)
  const search = searchParams.get('search') ?? ''
  const filterValues = Object.fromEntries(filters.map((f) => [f.param, searchParams.get(f.param) ?? '']))

  const params: Record<string, string | number> = { page, pageSize }
  if (search) params.search = search
  for (const [key, value] of Object.entries(filterValues)) {
    if (value) params[key] = value
  }

  const query = useQuery({
    queryKey: [resource, 'list', params],
    queryFn: async ({ signal }) => (await apiClient.get<PagedResult<T>>(endpoint, { params, signal })).data,
    placeholderData: keepPreviousData,
  })

  const update = useCallback(
    (changes: Record<string, string | number | null>) => {
      setSearchParams(
        (current) => {
          const next = new URLSearchParams(current)
          for (const [key, value] of Object.entries(changes)) {
            if (value === null || value === '' || (key === 'page' && value === 1)) next.delete(key)
            else next.set(key, String(value))
          }
          return next
        },
        { replace: true },
      )
    },
    [setSearchParams],
  )

  const onSearch = useCallback((value: string) => update({ search: value, page: null }), [update])

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <p className="max-w-2xl text-ink-subtle">{description}</p>
        {query.data && (
          <p className="text-sm text-ink-subtle" aria-live="polite">
            {formatNumber(query.data.totalCount)} {query.data.totalCount === 1 ? 'record' : 'records'}
          </p>
        )}
      </div>

      <Card>
        <div className="flex flex-col gap-3 border-b border-line p-4 sm:flex-row sm:items-center">
          <SearchInput value={search} onChange={onSearch} placeholder={searchPlaceholder} />
          {filters.map((filter) => (
            <Select
              key={filter.param}
              aria-label={filter.label}
              value={filterValues[filter.param]}
              onChange={(event) => update({ [filter.param]: event.target.value, page: null })}
              options={[{ value: '', label: `All ${filter.label.toLowerCase()}` }, ...filter.options]}
              containerClassName="sm:w-48"
            />
          ))}
        </div>

        {query.isPending ? (
          <div className="space-y-3 p-4">
            {Array.from({ length: 6 }, (_, i) => (
              <Skeleton key={i} className="h-10 w-full" />
            ))}
          </div>
        ) : query.isError ? (
          <ErrorState message={errorMessage(query.error)} onRetry={() => void query.refetch()} retrying={query.isFetching} />
        ) : query.data.items.length === 0 ? (
          <EmptyState title={search || Object.values(filterValues).some(Boolean) ? 'No matching records' : emptyTitle} description={search ? 'Try a different search term or clear the filters.' : undefined} />
        ) : (
          <div className={cn(query.isPlaceholderData && 'opacity-60 transition-opacity')} aria-busy={query.isFetching}>
            <Table>
              <THead>
                <tr>
                  {columns.map((column) => (
                    <Th key={column.header} className={cn(column.className, column.hideOnMobile && 'hidden md:table-cell')}>
                      {column.header}
                    </Th>
                  ))}
                </tr>
              </THead>
              <TBody>
                {query.data.items.map((row) => (
                  <tr key={rowKey(row)} className="hover:bg-surface-muted/60">
                    {columns.map((column) => (
                      <Td key={column.header} className={cn(column.className, column.hideOnMobile && 'hidden md:table-cell')}>
                        {column.cell(row)}
                      </Td>
                    ))}
                  </tr>
                ))}
              </TBody>
            </Table>
            <Pagination
              page={query.data.page}
              pageSize={query.data.pageSize}
              totalCount={query.data.totalCount}
              totalPages={query.data.totalPages}
              onPageChange={(next) => update({ page: next })}
              disabled={query.isFetching}
            />
          </div>
        )}
      </Card>
    </div>
  )
}

