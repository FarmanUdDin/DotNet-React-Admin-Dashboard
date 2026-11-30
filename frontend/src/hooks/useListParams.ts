import { useCallback, useMemo } from 'react'
import { useSearchParams } from 'react-router-dom'

export type SortDirection = 'asc' | 'desc'

export interface ListParams {
  page: number
  search: string
  sortBy: string | null
  sortDirection: SortDirection | null
  filters: Record<string, string>
}

/**
 * List state (page, search, sort, filters) kept in the URL, so views are shareable and survive
 * reloads and back/forward navigation. `apiParams` contains only non-empty values, using the API's
 * own query-parameter names.
 */
export function useListParams(filterKeys: readonly string[] = [], pageSize = 10) {
  const [searchParams, setSearchParams] = useSearchParams()

  const value = useMemo<ListParams>(() => {
    const direction = searchParams.get('sortDirection')
    return {
      page: Math.max(1, Number(searchParams.get('page')) || 1),
      search: searchParams.get('search') ?? '',
      sortBy: searchParams.get('sortBy'),
      sortDirection: direction === 'asc' || direction === 'desc' ? direction : null,
      filters: Object.fromEntries(filterKeys.map((key) => [key, searchParams.get(key) ?? ''])),
    }
  }, [searchParams, filterKeys])

  const apiParams = useMemo(() => {
    const params: Record<string, string | number> = { page: value.page, pageSize }
    if (value.search) params.search = value.search
    if (value.sortBy) params.sortBy = value.sortBy
    if (value.sortDirection) params.sortDirection = value.sortDirection
    for (const [key, filter] of Object.entries(value.filters)) {
      if (filter) params[key] = filter
    }
    return params
  }, [value, pageSize])

  const update = useCallback(
    (changes: Record<string, string | number | null>, resetPage = true) => {
      setSearchParams(
        (current) => {
          const next = new URLSearchParams(current)
          if (resetPage) next.delete('page')
          for (const [key, changeValue] of Object.entries(changes)) {
            if (changeValue === null || changeValue === '' || (key === 'page' && changeValue === 1)) next.delete(key)
            else next.set(key, String(changeValue))
          }
          return next
        },
        { replace: true },
      )
    },
    [setSearchParams],
  )

  const setSearch = useCallback((search: string) => update({ search }), [update])
  const setPage = useCallback((page: number) => update({ page }, false), [update])
  const setFilter = useCallback((key: string, filterValue: string) => update({ [key]: filterValue }), [update])

  /** Cycles a column: ascending → descending → the API default. */
  const toggleSort = useCallback(
    (sortBy: string) => {
      if (value.sortBy !== sortBy) update({ sortBy, sortDirection: 'asc' })
      else if (value.sortDirection !== 'desc') update({ sortBy, sortDirection: 'desc' })
      else update({ sortBy: null, sortDirection: null })
    },
    [update, value.sortBy, value.sortDirection],
  )

  return { ...value, apiParams, setSearch, setPage, setFilter, toggleSort, update }
}
