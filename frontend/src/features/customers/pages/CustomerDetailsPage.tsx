import { useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { Pencil, Plus, Power, PowerOff, Trash2 } from 'lucide-react'
import { DataTable, type Column } from '@/components/shared/DataTable'
import { DetailList } from '@/components/shared/DetailList'
import { OrderStatusBadge } from '@/components/shared/OrderStatusBadge'
import { PageHeader } from '@/components/shared/PageHeader'
import { ActiveBadge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import { Card, CardBody, CardHeader } from '@/components/ui/Card'
import { ConfirmDialog } from '@/components/ui/Dialog'
import { ErrorState, Skeleton } from '@/components/ui/Feedback'
import { useToast } from '@/components/ui/toast-context'
import { Can } from '@/features/auth/components/Can'
import { usePermission } from '@/features/auth/hooks/usePermission'
import type { OrderSummary } from '@/features/orders/api'
import { errorMessage, toApiError } from '@/services/api/api-error'
import { formatCurrency, formatDate, formatDateTime, formatNumber } from '@/utils/format'
import { customerQueries, useDeleteCustomer, useSetCustomerStatus } from '../api'
import { CustomerFormDialog } from '../components/CustomerFormDialog'

const orderColumns: Column<OrderSummary>[] = [
  {
    id: 'order',
    header: 'Order',
    cell: (o) => (
      <>
        <Link to={`/orders/${o.id}`} className="font-medium whitespace-nowrap text-ink hover:text-primary-700 hover:underline">
          {o.orderNumber}
        </Link>
        <p className="text-xs text-ink-subtle">{formatDateTime(o.orderDate)}</p>
      </>
    ),
  },
  { id: 'items', header: 'Items', cell: (o) => formatNumber(o.itemCount), className: 'text-right tabular-nums', hideOnMobile: true },
  { id: 'total', header: 'Total', cell: (o) => formatCurrency(o.totalAmount), className: 'text-right tabular-nums whitespace-nowrap' },
  { id: 'status', header: 'Status', cell: (o) => <OrderStatusBadge status={o.status} /> },
]

export function CustomerDetailsPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const toast = useToast()
  const canManage = usePermission('manageCustomers')
  const customer = useQuery(customerQueries.detail(id))
  const [ordersPage, setOrdersPage] = useState(1)
  const orders = useQuery({ ...customerQueries.orders(id, { page: ordersPage, pageSize: 10 }), placeholderData: keepPreviousData })
  const setStatus = useSetCustomerStatus()
  const remove = useDeleteCustomer()
  const [editing, setEditing] = useState(false)
  const [confirm, setConfirm] = useState<'status' | 'delete' | null>(null)

  if (customer.isPending) {
    return (
      <div className="space-y-4">
        <Skeleton className="h-8 w-64" />
        <Skeleton className="h-64 w-full" />
      </div>
    )
  }

  if (customer.isError) {
    const notFound = toApiError(customer.error).kind === 'not-found'
    return (
      <>
        <PageHeader title="Customer" back={{ to: '/customers', label: 'Customers' }} />
        <Card>
          <ErrorState
            title={notFound ? 'Customer not found' : 'Could not load the customer'}
            message={notFound ? 'This customer does not exist or was deleted.' : errorMessage(customer.error)}
            onRetry={notFound ? undefined : () => void customer.refetch()}
            retrying={customer.isFetching}
          />
        </Card>
      </>
    )
  }

  const c = customer.data
  const name = `${c.firstName} ${c.lastName}`

  const runConfirmed = async () => {
    try {
      if (confirm === 'delete') {
        await remove.mutateAsync(c.id)
        toast.success('Customer deleted', name)
        void navigate('/customers', { replace: true })
      } else if (confirm === 'status') {
        await setStatus.mutateAsync({ id: c.id, isActive: !c.isActive })
        toast.success(c.isActive ? 'Customer deactivated' : 'Customer activated', name)
      }
      setConfirm(null)
    } catch (error) {
      toast.error(confirm === 'delete' ? 'Could not delete the customer' : 'Could not change the customer status', errorMessage(error))
      setConfirm(null)
    }
  }

  return (
    <>
      <PageHeader
        title={name}
        back={{ to: '/customers', label: 'Customers' }}
        description={
          <span className="inline-flex flex-wrap items-center gap-2">
            <ActiveBadge isActive={c.isActive} />
            <span>Customer since {formatDate(c.createdAt)}</span>
          </span>
        }
        actions={
          <>
            <Can permission="processOrders">
              {c.isActive && (
                <Button variant="secondary" icon={<Plus className="size-4" aria-hidden />} onClick={() => void navigate(`/orders/new?customerId=${c.id}`)}>
                  New order
                </Button>
              )}
            </Can>
            {canManage && (
              <>
                <Button variant="secondary" icon={<Pencil className="size-4" aria-hidden />} onClick={() => setEditing(true)}>
                  Edit
                </Button>
                <Button
                  variant="secondary"
                  icon={c.isActive ? <PowerOff className="size-4" aria-hidden /> : <Power className="size-4" aria-hidden />}
                  onClick={() => setConfirm('status')}
                >
                  {c.isActive ? 'Deactivate' : 'Activate'}
                </Button>
                {c.orderCount === 0 && (
                  <Button variant="danger" icon={<Trash2 className="size-4" aria-hidden />} onClick={() => setConfirm('delete')}>
                    Delete
                  </Button>
                )}
              </>
            )}
          </>
        }
      />

      <div className="grid grid-cols-1 gap-6 lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
        <Card>
          <CardHeader title="Contact details" />
          <CardBody className="py-2">
            <DetailList
              items={[
                { label: 'Email', value: <a href={`mailto:${c.email}`} className="text-primary-700 hover:underline">{c.email}</a> },
                { label: 'Phone', value: c.phoneNumber },
                { label: 'Address', value: c.address },
                { label: 'City', value: c.city },
                { label: 'Country', value: c.country },
                { label: 'Orders', value: formatNumber(c.orderCount) },
                { label: 'Last updated', value: formatDateTime(c.updatedAt) },
              ]}
            />
          </CardBody>
        </Card>

        <Card>
          <CardHeader title="Order history" description="Newest first" />
          <Can permission="processOrders" fallback={<p className="p-5 text-sm text-ink-subtle">Your role cannot view orders.</p>}>
            <DataTable
              caption={`Orders for ${name}`}
              columns={orderColumns}
              query={orders}
              rowKey={(o) => o.id}
              onPageChange={setOrdersPage}
              empty={{ title: 'No orders yet', description: 'Orders placed for this customer will appear here.' }}
            />
          </Can>
        </Card>
      </div>

      <CustomerFormDialog open={editing} customer={c} onClose={() => setEditing(false)} />
      <ConfirmDialog
        open={confirm !== null}
        onClose={() => setConfirm(null)}
        onConfirm={() => void runConfirmed()}
        pending={remove.isPending || setStatus.isPending}
        tone={confirm === 'status' && !c.isActive ? 'primary' : 'danger'}
        title={confirm === 'delete' ? 'Delete customer?' : c.isActive ? 'Deactivate customer?' : 'Activate customer?'}
        confirmLabel={confirm === 'delete' ? 'Delete permanently' : c.isActive ? 'Deactivate' : 'Activate'}
        message={
          confirm === 'delete' ? (
            <>
              <strong className="text-ink">{name}</strong> has no orders and will be permanently deleted. This cannot be undone.
            </>
          ) : c.isActive ? (
            <>
              <strong className="text-ink">{name}</strong> will not be able to place new orders. Their order history is kept.
            </>
          ) : (
            <>
              <strong className="text-ink">{name}</strong> will be able to place orders again.
            </>
          )
        }
      />
    </>
  )
}

export default CustomerDetailsPage
