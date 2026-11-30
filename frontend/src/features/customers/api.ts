import { keepPreviousData, queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { apiClient } from '@/services/api/api-client'
import type { PagedResult } from '@/types/api'
import type { OrderSummary } from '../orders/api'

/** CustomerResponse */
export interface Customer {
  id: string
  firstName: string
  lastName: string
  email: string
  phoneNumber: string | null
  address: string | null
  city: string | null
  country: string | null
  isActive: boolean
  orderCount: number
  createdAt: string
  updatedAt: string
}

/** SaveCustomerRequest (create and update). Email is required but not unique. */
export interface SaveCustomerRequest {
  firstName: string
  lastName: string
  email: string
  phoneNumber?: string | null
  address?: string | null
  city?: string | null
  country?: string | null
}

export const customerKeys = {
  all: ['customers'] as const,
  list: (params: Record<string, string | number>) => [...customerKeys.all, 'list', params] as const,
  detail: (id: string) => [...customerKeys.all, 'detail', id] as const,
  orders: (id: string, params: Record<string, string | number>) => [...customerKeys.all, 'detail', id, 'orders', params] as const,
  search: (term: string) => [...customerKeys.all, 'search', term] as const,
}

export const customerQueries = {
  list: (params: Record<string, string | number>) =>
    queryOptions({
      queryKey: customerKeys.list(params),
      queryFn: async ({ signal }) => (await apiClient.get<PagedResult<Customer>>('/customers', { params, signal })).data,
      placeholderData: keepPreviousData,
    }),

  detail: (id: string) =>
    queryOptions({
      queryKey: customerKeys.detail(id),
      queryFn: async ({ signal }) => (await apiClient.get<Customer>(`/customers/${id}`, { signal })).data,
    }),

  orders: (id: string, params: Record<string, string | number>) =>
    queryOptions({
      queryKey: customerKeys.orders(id, params),
      queryFn: async ({ signal }) =>
        (await apiClient.get<PagedResult<OrderSummary>>(`/customers/${id}/orders`, { params, signal })).data,
      placeholderData: keepPreviousData,
    }),

  /** Active customers for the order form's customer picker. */
  search: (term: string) =>
    queryOptions({
      queryKey: customerKeys.search(term),
      queryFn: async ({ signal }) =>
        (
          await apiClient.get<PagedResult<Customer>>('/customers', {
            params: { isActive: true, pageSize: 20, ...(term ? { search: term } : {}) },
            signal,
          })
        ).data.items,
      placeholderData: keepPreviousData,
    }),
}

function useInvalidateCustomers() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: customerKeys.all }),
      queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
    ])
}

export function useSaveCustomer() {
  const invalidate = useInvalidateCustomers()
  return useMutation({
    mutationFn: async ({ id, request }: { id?: string; request: SaveCustomerRequest }) =>
      id
        ? (await apiClient.put<Customer>(`/customers/${id}`, request)).data
        : (await apiClient.post<Customer>('/customers', request)).data,
    onSuccess: () => void invalidate(),
  })
}

export function useSetCustomerStatus() {
  const invalidate = useInvalidateCustomers()
  return useMutation({
    mutationFn: async ({ id, isActive }: { id: string; isActive: boolean }) =>
      (await apiClient.patch<Customer>(`/customers/${id}/status`, { isActive })).data,
    onSuccess: () => void invalidate(),
  })
}

/** DELETE /customers/{id}: only succeeds for customers without orders (409 otherwise). */
export function useDeleteCustomer() {
  const queryClient = useQueryClient()
  const invalidate = useInvalidateCustomers()
  return useMutation({
    mutationFn: async (id: string) => {
      await apiClient.delete(`/customers/${id}`)
    },
    onSuccess: (_data, id) => {
      queryClient.removeQueries({ queryKey: customerKeys.detail(id) })
      void invalidate()
    },
  })
}
