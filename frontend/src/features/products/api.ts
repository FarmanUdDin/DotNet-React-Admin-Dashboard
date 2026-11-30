import { keepPreviousData, queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { apiClient } from '@/services/api/api-client'
import type { PagedResult } from '@/types/api'
import { categoryKeys } from '../categories/api'

/** ProductResponse */
export interface Product {
  id: string
  name: string
  sku: string
  description: string | null
  price: number
  stockQuantity: number
  isActive: boolean
  categoryId: string
  categoryName: string
  createdAt: string
  updatedAt: string
}

/** UpdateProductRequest. Stock is never part of an update. */
export interface UpdateProductRequest {
  name: string
  sku: string
  description?: string | null
  price: number
  categoryId: string
}

/** CreateProductRequest */
export interface CreateProductRequest extends UpdateProductRequest {
  initialStock: number
}

/** StockAdjustmentResponse */
export interface StockAdjustment {
  productId: string
  sku: string
  quantityChange: number
  stockQuantity: number
}

export const productKeys = {
  all: ['products'] as const,
  list: (params: Record<string, string | number>) => [...productKeys.all, 'list', params] as const,
  search: (term: string) => [...productKeys.all, 'search', term] as const,
}

export const productQueries = {
  list: (params: Record<string, string | number>) =>
    queryOptions({
      queryKey: productKeys.list(params),
      queryFn: async ({ signal }) => (await apiClient.get<PagedResult<Product>>('/products', { params, signal })).data,
      placeholderData: keepPreviousData,
    }),

  /** Active products matching a term, for the order form's product picker. */
  search: (term: string) =>
    queryOptions({
      queryKey: productKeys.search(term),
      queryFn: async ({ signal }) =>
        (
          await apiClient.get<PagedResult<Product>>('/products', {
            params: { isActive: true, pageSize: 20, sortBy: 'name', ...(term ? { search: term } : {}) },
            signal,
          })
        ).data.items,
      placeholderData: keepPreviousData,
    }),
}

/** Product changes affect category counts and the dashboard's product figures. */
function useInvalidateCatalog() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: productKeys.all }),
      queryClient.invalidateQueries({ queryKey: categoryKeys.all }),
      queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
    ])
}

export function useCreateProduct() {
  const invalidate = useInvalidateCatalog()
  return useMutation({
    mutationFn: async (request: CreateProductRequest) => (await apiClient.post<Product>('/products', request)).data,
    onSuccess: () => void invalidate(),
  })
}

export function useUpdateProduct() {
  const invalidate = useInvalidateCatalog()
  return useMutation({
    mutationFn: async ({ id, request }: { id: string; request: UpdateProductRequest }) =>
      (await apiClient.put<Product>(`/products/${id}`, request)).data,
    onSuccess: () => void invalidate(),
  })
}

export function useSetProductStatus() {
  const invalidate = useInvalidateCatalog()
  return useMutation({
    mutationFn: async ({ id, isActive }: { id: string; isActive: boolean }) =>
      (await apiClient.patch<Product>(`/products/${id}/status`, { isActive })).data,
    onSuccess: () => void invalidate(),
  })
}

/** PATCH /products/{id}/stock: a relative change the API applies atomically. */
export function useAdjustStock() {
  const invalidate = useInvalidateCatalog()
  return useMutation({
    mutationFn: async ({ id, quantityChange }: { id: string; quantityChange: number }) =>
      (await apiClient.patch<StockAdjustment>(`/products/${id}/stock`, { quantityChange })).data,
    onSuccess: () => void invalidate(),
  })
}
