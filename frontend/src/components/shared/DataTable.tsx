import type { ReactNode } from 'react'
import { ArrowDown, ArrowUp, ArrowUpDown } from 'lucide-react'
import { EmptyState, ErrorState, Skeleton } from '@/components/ui/Feedback'
import { Pagination } from '@/components/ui/Pagination'
import { Table, TBody, Td, Th, THead } from '@/components/ui/Table'
import { errorMessage } from '@/services/api/api-error'
import type { PagedResult } from '@/types/api'
import { cn } from '@/utils/cn'

export interface Column<T> {
  id: string
  header: string
  cell: (row: T) => ReactNode
  /** The API's `sortBy` value; omit for columns the API cannot sort. */
  sortKey?: string
  className?: string
  /** Hide below the `md` breakpoint; keep key information in an always-visible column. */
  hideOnMobile?: boolean
}

interface DataTableProps<T> {
  columns: readonly Column<T>[]
  query: {
    data: PagedResult<T> | undefined
    isPending: boolean
    isError: boolean
    error: unknown
    isFetching: boolean
    isPlaceholderData: boolean
    refetch: () => unknown
  }
  rowKey: (row: T) => string
  sort?: { sortBy: string | null; sortDirection: 'asc' | 'desc' | null; onToggle: (sortKey: string) => void }
  onPageChange: (page: number) => void
  empty: { title: string; description?: string; action?: ReactNode }
  /** Rendered in a last, right-aligned column (e.g. a row action menu). */
  rowActions?: (row: T) => ReactNode
  caption: string
}

/**
 * Server-driven table: sorting and paging are requests to the API, never client-side reshuffles
 * of a partial page. Handles loading, error (with retry), empty and refreshing states.
 */
export function DataTable<T>({ columns, query, rowKey, sort, onPageChange, empty, rowActions, caption }: DataTableProps<T>) {
  if (query.isPending) {
    return (
      <div className="space-y-3 p-4" aria-busy="true" aria-label={`Loading ${caption}`}>
        {Array.from({ length: 6 }, (_, i) => (
          <Skeleton key={i} className="h-10 w-full" />
        ))}
      </div>
    )
  }

  if (query.isError || !query.data) {
    return <ErrorState message={errorMessage(query.error)} onRetry={() => void query.refetch()} retrying={query.isFetching} />
  }

  const page = query.data
  if (page.items.length === 0) {
    return <EmptyState title={empty.title} description={empty.description} action={empty.action} />
  }

  return (
    <div className={cn(query.isPlaceholderData && 'opacity-60 transition-opacity')} aria-busy={query.isFetching}>
      <Table>
        <caption className="sr-only">{caption}</caption>
        <THead>
          <tr>
            {columns.map((column) => {
              const active = sort && column.sortKey && sort.sortBy === column.sortKey ? sort.sortDirection : null
              return (
                <Th
                  key={column.id}
                  className={cn(column.className, column.hideOnMobile && 'hidden md:table-cell')}
                  aria-sort={active === 'asc' ? 'ascending' : active === 'desc' ? 'descending' : undefined}
                >
                  {sort && column.sortKey ? (
                    <button
                      type="button"
                      onClick={() => sort.onToggle(column.sortKey ?? '')}
                      className="-mx-1 inline-flex items-center gap-1 rounded px-1 uppercase hover:text-ink"
                    >
                      {column.header}
                      {active === 'asc' ? (
                        <ArrowUp className="size-3.5" aria-hidden />
                      ) : active === 'desc' ? (
                        <ArrowDown className="size-3.5" aria-hidden />
                      ) : (
                        <ArrowUpDown className="size-3.5 opacity-40" aria-hidden />
                      )}
                      <span className="sr-only">{active ? `, sorted ${active === 'asc' ? 'ascending' : 'descending'}` : ', sortable'}</span>
                    </button>
                  ) : (
                    column.header
                  )}
                </Th>
              )
            })}
            {rowActions && (
              <Th className="w-12 text-right">
                <span className="sr-only">Actions</span>
              </Th>
            )}
          </tr>
        </THead>
        <TBody>
          {page.items.map((row) => (
            <tr key={rowKey(row)} className="hover:bg-surface-muted/60">
              {columns.map((column) => (
                <Td key={column.id} className={cn(column.className, column.hideOnMobile && 'hidden md:table-cell')}>
                  {column.cell(row)}
                </Td>
              ))}
              {rowActions && <Td className="text-right">{rowActions(row)}</Td>}
            </tr>
          ))}
        </TBody>
      </Table>
      <Pagination
        page={page.page}
        pageSize={page.pageSize}
        totalCount={page.totalCount}
        totalPages={page.totalPages}
        onPageChange={onPageChange}
        disabled={query.isFetching}
      />
    </div>
  )
}
