import { queryOptions } from '@tanstack/react-query'
import { apiClient } from '@/services/api/api-client'
import type { OrderStatus } from '@/types/api'

/** AdminFlow.Application.Features.Dashboard DTOs. Revenue counts Confirmed → Delivered orders only. */
export interface DashboardSummary {
  totalRevenue: number
  totalOrders: number
  pendingOrders: number
  completedOrders: number
  cancelledOrders: number
  totalCustomers: number
  activeCustomers: number
  totalProducts: number
  activeProducts: number
}

export type SalesGrouping = 'Day' | 'Week' | 'Month'

export interface SalesPeriod {
  periodStart: string
  periodEnd: string
  revenue: number
  orderCount: number
}

export interface SalesOverview {
  from: string
  to: string
  groupBy: SalesGrouping
  totalRevenue: number
  totalOrders: number
  periods: SalesPeriod[]
}

export interface RecentOrder {
  orderId: string
  orderNumber: string
  customerName: string
  totalAmount: number
  status: OrderStatus
  orderDate: string
}

export interface TopProduct {
  productId: string
  productName: string
  sku: string
  quantitySold: number
  revenue: number
}

export interface SalesOverviewParams {
  from: string
  to: string
  groupBy: SalesGrouping
}

export const dashboardKeys = {
  all: ['dashboard'] as const,
  summary: () => [...dashboardKeys.all, 'summary'] as const,
  sales: (params: SalesOverviewParams) => [...dashboardKeys.all, 'sales', params] as const,
  recentOrders: (limit: number) => [...dashboardKeys.all, 'recent-orders', limit] as const,
  topProducts: (limit: number) => [...dashboardKeys.all, 'top-products', limit] as const,
}

export const dashboardQueries = {
  summary: () =>
    queryOptions({
      queryKey: dashboardKeys.summary(),
      queryFn: async ({ signal }) => (await apiClient.get<DashboardSummary>('/dashboard/summary', { signal })).data,
    }),

  sales: (params: SalesOverviewParams) =>
    queryOptions({
      queryKey: dashboardKeys.sales(params),
      queryFn: async ({ signal }) =>
        (await apiClient.get<SalesOverview>('/dashboard/sales-overview', { params: { ...params, groupBy: params.groupBy.toLowerCase() }, signal })).data,
    }),

  recentOrders: (limit = 5) =>
    queryOptions({
      queryKey: dashboardKeys.recentOrders(limit),
      queryFn: async ({ signal }) => (await apiClient.get<RecentOrder[]>('/dashboard/recent-orders', { params: { limit }, signal })).data,
    }),

  topProducts: (limit = 5) =>
    queryOptions({
      queryKey: dashboardKeys.topProducts(limit),
      queryFn: async ({ signal }) => (await apiClient.get<TopProduct[]>('/dashboard/top-products', { params: { limit }, signal })).data,
    }),
}
