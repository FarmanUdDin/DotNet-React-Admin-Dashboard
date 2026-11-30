import { keepPreviousData, queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { apiClient } from '@/services/api/api-client'
import type { PagedResult } from '@/types/api'

/** CategoryResponse */
export interface Category {
  id: string
  name: string
  description: string | null
  isActive: boolean
  productCount: number
  createdAt: string
  updatedAt: string
}

/** SaveCategoryRequest (create and update) */
export interface SaveCategoryRequest {
  name: string
  description?: string | null
}

export const categoryKeys = {
  all: ['categories'] as const,
  list: (params: Record<string, string | number>) => [...categoryKeys.all, 'list', params] as const,
  options: () => [...categoryKeys.all, 'options'] as const,
}

export const categoryQueries = {
  list: (params: Record<string, string | number>) =>
    queryOptions({
      queryKey: categoryKeys.list(params),
      queryFn: async ({ signal }) => (await apiClient.get<PagedResult<Category>>('/categories', { params, signal })).data,
      placeholderData: keepPreviousData,
    }),

  /** Active categories for pickers (the API caps page size at 100). */
  options: () =>
    queryOptions({
      queryKey: categoryKeys.options(),
      queryFn: async ({ signal }) =>
        (await apiClient.get<PagedResult<Category>>('/categories', { params: { pageSize: 100, sortBy: 'name' }, signal })).data.items,
      staleTime: 60_000,
    }),
}

export function useSaveCategory() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async ({ id, request }: { id?: string; request: SaveCategoryRequest }) =>
      id
        ? (await apiClient.put<Category>(`/categories/${id}`, request)).data
        : (await apiClient.post<Category>('/categories', request)).data,
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: categoryKeys.all }),
  })
}

export function useSetCategoryStatus() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async ({ id, isActive }: { id: string; isActive: boolean }) =>
      (await apiClient.patch<Category>(`/categories/${id}/status`, { isActive })).data,
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: categoryKeys.all }),
  })
}
