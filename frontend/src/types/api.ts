/**
 * Shapes shared by every AdminFlow API response. They mirror the C# DTOs in
 * AdminFlow.Application (System.Text.Json web defaults: camelCase, enums as names).
 */

/** AdminFlow.Application.Common.Pagination.PagedResult&lt;T&gt; */
export interface PagedResult<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
  hasPreviousPage: boolean
  hasNextPage: boolean
}

/** Common list parameters accepted by every list endpoint. */
export interface PagedQuery {
  page?: number
  pageSize?: number
  search?: string
  sortBy?: string
  sortDirection?: 'asc' | 'desc'
}

/** RFC 9457 ProblemDetails as produced by the API (plus AdminFlow's `code` extension). */
export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  detail?: string
  code?: string
  traceId?: string
  errors?: Record<string, string[]>
}

/** Role names seeded by the backend (AdminFlow.Infrastructure.Identity.RoleNames). */
export type RoleName = 'Admin' | 'Manager' | 'Staff'

/** AdminFlow.Domain.Enums.OrderStatus */
export type OrderStatus = 'Pending' | 'Confirmed' | 'Processing' | 'Shipped' | 'Delivered' | 'Cancelled'

export const orderStatuses: readonly OrderStatus[] = ['Pending', 'Confirmed', 'Processing', 'Shipped', 'Delivered', 'Cancelled']
