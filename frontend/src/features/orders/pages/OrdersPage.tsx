import { OrderStatusBadge } from '@/components/shared/OrderStatusBadge'
import { ResourceListPage, type Column } from '@/components/shared/ResourceListPage'
import { orderStatuses, type OrderStatus } from '@/types/api'
import { formatCurrency, formatDateTime, formatNumber } from '@/utils/format'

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

const columns: Column<OrderSummary>[] = [
  {
    header: 'Order',
    cell: (o) => (
      <>
        <p className="font-medium whitespace-nowrap">{o.orderNumber}</p>
        <p className="text-xs text-ink-subtle">{formatDateTime(o.orderDate)}</p>
      </>
    ),
  },
  { header: 'Customer', cell: (o) => <span className="text-ink-muted">{o.customerName}</span>, hideOnMobile: true },
  { header: 'Items', cell: (o) => formatNumber(o.itemCount), className: 'text-right tabular-nums', hideOnMobile: true },
  { header: 'Total', cell: (o) => formatCurrency(o.totalAmount), className: 'text-right tabular-nums whitespace-nowrap' },
  { header: 'Status', cell: (o) => <OrderStatusBadge status={o.status} /> },
]

export function OrdersPage() {
  return (
    <ResourceListPage<OrderSummary>
      resource="orders"
      endpoint="/orders"
      description="All orders, newest first. Totals are calculated by the server from product prices at the time of purchase."
      columns={columns}
      rowKey={(o) => o.id}
      searchPlaceholder="Search order number or customer"
      filters={[{ param: 'status', label: 'Statuses', options: orderStatuses.map((s) => ({ value: s, label: s })) }]}
      emptyTitle="No orders yet"
    />
  )
}

export default OrdersPage
