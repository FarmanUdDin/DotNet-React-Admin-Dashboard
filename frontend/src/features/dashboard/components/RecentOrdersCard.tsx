import { useQuery } from '@tanstack/react-query'
import { Card, CardHeader } from '@/components/ui/Card'
import { EmptyState, ErrorState, Skeleton } from '@/components/ui/Feedback'
import { OrderStatusBadge } from '@/components/shared/OrderStatusBadge'
import { Table, TBody, Td, Th, THead } from '@/components/ui/Table'
import { errorMessage } from '@/services/api/api-error'
import { formatCurrency, formatDateTime } from '@/utils/format'
import { dashboardQueries } from '../api'

export function RecentOrdersCard() {
  const query = useQuery(dashboardQueries.recentOrders(5))

  return (
    <Card>
      <CardHeader title="Recent orders" description="The latest orders across all statuses" />
      {query.isPending ? (
        <div className="space-y-3 p-5">
          {Array.from({ length: 5 }, (_, i) => (
            <Skeleton key={i} className="h-9 w-full" />
          ))}
        </div>
      ) : query.isError ? (
        <ErrorState message={errorMessage(query.error)} onRetry={() => void query.refetch()} retrying={query.isFetching} />
      ) : query.data.length === 0 ? (
        <EmptyState title="No orders yet" description="New orders will show up here." />
      ) : (
        <Table>
          <THead>
            <tr>
              <Th>Order</Th>
              <Th className="hidden sm:table-cell">Customer</Th>
              <Th>Status</Th>
              <Th className="text-right">Total</Th>
            </tr>
          </THead>
          <TBody>
            {query.data.map((order) => (
              <tr key={order.orderId}>
                <Td>
                  <p className="font-medium whitespace-nowrap">{order.orderNumber}</p>
                  <p className="text-xs text-ink-subtle">{formatDateTime(order.orderDate)}</p>
                  <p className="text-xs text-ink-subtle sm:hidden">{order.customerName}</p>
                </Td>
                <Td className="hidden text-ink-muted sm:table-cell">{order.customerName}</Td>
                <Td>
                  <OrderStatusBadge status={order.status} />
                </Td>
                <Td className="text-right font-medium whitespace-nowrap tabular-nums">{formatCurrency(order.totalAmount)}</Td>
              </tr>
            ))}
          </TBody>
        </Table>
      )}
    </Card>
  )
}
