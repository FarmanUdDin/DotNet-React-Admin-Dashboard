import { keepPreviousData, queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { apiClient } from '@/services/api/api-client'
import type { OrderStatus, PagedResult } from '@/types/api'
import { customerKeys } from '../customers/api'
import { productKeys } from '../products/api'

/** OrderSummaryResponse */
export interface OrderSummary {
  id: string
  orderNumber: string
  customerId: string
  customerName: string
  orderDate: string
  status: OrderStatus
  itemCount: number
  totalAmount: number
}

/** OrderItemResponse */
export interface OrderItem {
  id: string
  productId: string
  productName: string
  sku: string
  quantity: number
  unitPrice: number
  lineTotal: number
}

/** OrderDetailsResponse. All amounts are calculated by the server. */
export interface OrderDetails {
  id: string
  orderNumber: string
  customer: { id: string; firstName: string; lastName: string; email: string }
  orderDate: string
  status: OrderStatus
  /** The transitions the server will accept from the current status. */
  allowedTransitions: OrderStatus[]
  subtotal: number
  tax: number
  totalAmount: number
  notes: string | null
  items: OrderItem[]
  createdAt: string
  updatedAt: string
}

/** CreateOrderRequest: ids and quantities only; the server prices everything. */
export interface CreateOrderRequest {
  customerId: string
  notes?: string | null
  items: { productId: string; quantity: number }[]
}

export const orderKeys = {
  all: ['orders'] as const,
  list: (params: Record<string, string | number>) => [...orderKeys.all, 'list', params] as const,
  detail: (id: string) => [...orderKeys.all, 'detail', id] as const,
}

export const orderQueries = {
  list: (params: Record<string, string | number>) =>
    queryOptions({
      queryKey: orderKeys.list(params),
      queryFn: async ({ signal }) => (await apiClient.get<PagedResult<OrderSummary>>('/orders', { params, signal })).data,
      placeholderData: keepPreviousData,
    }),

  detail: (id: string) =>
    queryOptions({
      queryKey: orderKeys.detail(id),
      queryFn: async ({ signal }) => (await apiClient.get<OrderDetails>(`/orders/${id}`, { signal })).data,
    }),
}

/** Orders change stock (products), customers' order counts and every dashboard figure. */
function useInvalidateAfterOrderChange() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: orderKeys.all }),
      queryClient.invalidateQueries({ queryKey: productKeys.all }),
      queryClient.invalidateQueries({ queryKey: customerKeys.all }),
      queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
    ])
}

export function useCreateOrder() {
  const queryClient = useQueryClient()
  const invalidate = useInvalidateAfterOrderChange()
  return useMutation({
    mutationFn: async (request: CreateOrderRequest) => (await apiClient.post<OrderDetails>('/orders', request)).data,
    onSuccess: (order) => {
      queryClient.setQueryData(orderKeys.detail(order.id), order)
      void invalidate()
    },
  })
}

export function useChangeOrderStatus() {
  const queryClient = useQueryClient()
  const invalidate = useInvalidateAfterOrderChange()
  return useMutation({
    mutationFn: async ({ id, status }: { id: string; status: OrderStatus }) =>
      (await apiClient.patch<OrderDetails>(`/orders/${id}/status`, { status })).data,
    onSuccess: (order) => {
      // The response is the authoritative new state; show it immediately.
      queryClient.setQueryData(orderKeys.detail(order.id), order)
      void invalidate()
    },
    // A 409 means the order changed elsewhere: reload it so the UI shows the real status.
    onError: (_error, { id }) => void queryClient.invalidateQueries({ queryKey: orderKeys.detail(id) }),
  })
}
