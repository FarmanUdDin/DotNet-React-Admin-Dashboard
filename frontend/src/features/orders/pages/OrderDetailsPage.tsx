import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link, useParams } from 'react-router-dom'
import { DetailList } from '@/components/shared/DetailList'
import { OrderStatusBadge } from '@/components/shared/OrderStatusBadge'
import { PageHeader } from '@/components/shared/PageHeader'
import { Button } from '@/components/ui/Button'
import { Card, CardBody, CardHeader } from '@/components/ui/Card'
import { ConfirmDialog } from '@/components/ui/Dialog'
import { ErrorState, Skeleton } from '@/components/ui/Feedback'
import { Table, TBody, Td, Th, THead } from '@/components/ui/Table'
import { useToast } from '@/components/ui/toast-context'
import { usePermission } from '@/features/auth/hooks/usePermission'
import { errorMessage, toApiError } from '@/services/api/api-error'
import type { OrderStatus } from '@/types/api'
import { formatCurrency, formatDateTime, formatNumber } from '@/utils/format'
import { orderQueries, useChangeOrderStatus } from '../api'
import { statusActions } from '../status-actions'

export function OrderDetailsPage() {
  const { id = '' } = useParams()
  const toast = useToast()
  const query = useQuery(orderQueries.detail(id))
  const changeStatus = useChangeOrderStatus()
  const canCancel = usePermission('manageOrders')
  const [pending, setPending] = useState<OrderStatus | null>(null)

  if (query.isPending) {
    return (
      <div className="space-y-4">
        <Skeleton className="h-8 w-72" />
        <Skeleton className="h-72 w-full" />
      </div>
    )
  }

  if (query.isError) {
    const notFound = toApiError(query.error).kind === 'not-found'
    return (
      <>
        <PageHeader title="Order" back={{ to: '/orders', label: 'Orders' }} />
        <Card>
          <ErrorState
            title={notFound ? 'Order not found' : 'Could not load the order'}
            message={notFound ? 'This order does not exist.' : errorMessage(query.error)}
            onRetry={notFound ? undefined : () => void query.refetch()}
            retrying={query.isFetching}
          />
        </Card>
      </>
    )
  }

  const order = query.data
  // Only the transitions the server reported; cancelling additionally needs Admin or Manager.
  const transitions = order.allowedTransitions.filter((status) => status !== 'Cancelled' || canCancel)

  const apply = async () => {
    if (!pending) return
    try {
      const updated = await changeStatus.mutateAsync({ id: order.id, status: pending })
      toast.success(`Order ${updated.status.toLowerCase()}`, updated.orderNumber)
    } catch (error) {
      toast.error('The status was not changed', errorMessage(error))
    } finally {
      setPending(null)
    }
  }

  const action = pending ? statusActions[pending] : null

  return (
    <>
      <PageHeader
        title={order.orderNumber}
        back={{ to: '/orders', label: 'Orders' }}
        description={
          <span className="inline-flex flex-wrap items-center gap-2">
            <OrderStatusBadge status={order.status} />
            <span>Placed {formatDateTime(order.orderDate)}</span>
          </span>
        }
        actions={transitions.map((status) => (
          <Button key={status} variant={statusActions[status].tone === 'danger' ? 'danger' : status === transitions[0] ? 'primary' : 'secondary'} onClick={() => setPending(status)}>
            {statusActions[status].label}
          </Button>
        ))}
      />

      {order.allowedTransitions.length === 0 && (
        <p className="-mt-3 mb-6 text-sm text-ink-subtle">This order is {order.status.toLowerCase()} and its status can no longer change.</p>
      )}
      {order.allowedTransitions.includes('Cancelled') && !canCancel && (
        <p className="-mt-3 mb-6 text-sm text-ink-subtle">Only managers and administrators can cancel orders.</p>
      )}

      <div className="grid grid-cols-1 gap-6 xl:grid-cols-[minmax(0,2fr)_minmax(0,1fr)]">
        <Card>
          <CardHeader title="Items" description={`${formatNumber(order.items.length)} ${order.items.length === 1 ? 'product' : 'products'}`} />
          <Table>
            <caption className="sr-only">Order items</caption>
            <THead>
              <tr>
                <Th>Product</Th>
                <Th className="text-right">Quantity</Th>
                <Th className="hidden text-right sm:table-cell">Unit price</Th>
                <Th className="text-right">Line total</Th>
              </tr>
            </THead>
            <TBody>
              {order.items.map((item) => (
                <tr key={item.id}>
                  <Td>
                    <p className="font-medium">{item.productName}</p>
                    <p className="text-xs text-ink-subtle">
                      {item.sku}
                      <span className="sm:hidden"> · {formatCurrency(item.unitPrice)} each</span>
                    </p>
                  </Td>
                  <Td className="text-right tabular-nums">{formatNumber(item.quantity)}</Td>
                  <Td className="hidden text-right tabular-nums sm:table-cell">{formatCurrency(item.unitPrice)}</Td>
                  <Td className="text-right font-medium tabular-nums">{formatCurrency(item.lineTotal)}</Td>
                </tr>
              ))}
            </TBody>
          </Table>
          {/* Totals exactly as calculated and stored by the server. */}
          <dl className="space-y-1.5 border-t border-line px-4 py-4 text-sm">
            <div className="flex justify-between">
              <dt className="text-ink-subtle">Subtotal</dt>
              <dd className="tabular-nums">{formatCurrency(order.subtotal)}</dd>
            </div>
            <div className="flex justify-between">
              <dt className="text-ink-subtle">Tax</dt>
              <dd className="tabular-nums">{formatCurrency(order.tax)}</dd>
            </div>
            <div className="flex justify-between border-t border-line pt-2 text-base font-semibold">
              <dt>Total</dt>
              <dd className="tabular-nums">{formatCurrency(order.totalAmount)}</dd>
            </div>
          </dl>
        </Card>

        <div className="space-y-6">
          <Card>
            <CardHeader title="Customer" />
            <CardBody className="py-2">
              <DetailList
                items={[
                  {
                    label: 'Name',
                    value: (
                      <Link to={`/customers/${order.customer.id}`} className="text-primary-700 hover:underline">
                        {order.customer.firstName} {order.customer.lastName}
                      </Link>
                    ),
                  },
                  { label: 'Email', value: order.customer.email },
                ]}
              />
            </CardBody>
          </Card>
          <Card>
            <CardHeader title="Details" />
            <CardBody className="py-2">
              <DetailList
                items={[
                  { label: 'Status', value: <OrderStatusBadge status={order.status} /> },
                  { label: 'Order date', value: formatDateTime(order.orderDate) },
                  { label: 'Last updated', value: formatDateTime(order.updatedAt) },
                  { label: 'Notes', value: order.notes },
                ]}
              />
            </CardBody>
          </Card>
        </div>
      </div>

      <ConfirmDialog
        open={pending !== null}
        onClose={() => setPending(null)}
        onConfirm={() => void apply()}
        pending={changeStatus.isPending}
        tone={action?.tone ?? 'primary'}
        title={action?.title ?? ''}
        confirmLabel={action?.label ?? 'Confirm'}
        message={
          <>
            <strong className="text-ink">{order.orderNumber}</strong>: {action?.message}
          </>
        }
      />
    </>
  )
}

export default OrderDetailsPage
