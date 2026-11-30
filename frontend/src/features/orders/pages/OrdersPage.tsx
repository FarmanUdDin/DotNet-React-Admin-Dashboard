import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { Plus } from 'lucide-react'
import { DataTable, type Column } from '@/components/shared/DataTable'
import { OrderStatusBadge } from '@/components/shared/OrderStatusBadge'
import { PageHeader } from '@/components/shared/PageHeader'
import { Card } from '@/components/ui/Card'
import { Input, Select } from '@/components/ui/Field'
import { SearchInput } from '@/components/ui/SearchInput'
import { useListParams } from '@/hooks/useListParams'
import { orderStatuses } from '@/types/api'
import { formatCurrency, formatDateTime, formatNumber } from '@/utils/format'
import { orderQueries, type OrderSummary } from '../api'

const filterKeys = ['status', 'from', 'to'] as const

const columns: Column<OrderSummary>[] = [
  {
    id: 'order',
    header: 'Order',
    sortKey: 'orderNumber',
    cell: (o) => (
      <Link to={`/orders/${o.id}`} className="font-medium whitespace-nowrap text-ink hover:text-primary-700 hover:underline">
        {o.orderNumber}
      </Link>
    ),
  },
  { id: 'date', header: 'Date', sortKey: 'orderDate', cell: (o) => <span className="whitespace-nowrap text-ink-muted">{formatDateTime(o.orderDate)}</span>, hideOnMobile: true },
  {
    id: 'customer',
    header: 'Customer',
    cell: (o) => (
      <Link to={`/customers/${o.customerId}`} className="text-ink-muted hover:text-primary-700 hover:underline">
        {o.customerName}
      </Link>
    ),
    hideOnMobile: true,
  },
  { id: 'items', header: 'Items', cell: (o) => formatNumber(o.itemCount), className: 'text-right tabular-nums', hideOnMobile: true },
  { id: 'total', header: 'Total', sortKey: 'totalAmount', cell: (o) => formatCurrency(o.totalAmount), className: 'text-right tabular-nums whitespace-nowrap' },
  { id: 'status', header: 'Status', sortKey: 'status', cell: (o) => <OrderStatusBadge status={o.status} /> },
]

export function OrdersPage() {
  const list = useListParams(filterKeys)
  const query = useQuery(orderQueries.list(list.apiParams))
  const invalidRange = Boolean(list.filters.from && list.filters.to && list.filters.from > list.filters.to)
  const filtered = Boolean(list.search || list.filters.status || list.filters.from || list.filters.to)

  return (
    <>
      <PageHeader
        title="Orders"
        description="Newest first. Prices, tax and totals are calculated by the server from product prices at the time of purchase."
        actions={
          <Link
            to="/orders/new"
            className="inline-flex h-9 items-center gap-2 rounded-control bg-primary-600 px-4 text-sm font-medium text-white shadow-sm hover:bg-primary-700"
          >
            <Plus className="size-4" aria-hidden />
            New order
          </Link>
        }
      />

      <Card>
        <div className="flex flex-col gap-3 border-b border-line p-4 xl:flex-row xl:items-end">
          <SearchInput value={list.search} onChange={list.setSearch} placeholder="Search order number or customer" label="Search orders" className="xl:max-w-xs" />
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-3 xl:flex">
            <Select
              aria-label="Status"
              value={list.filters.status}
              onChange={(e) => list.setFilter('status', e.target.value)}
              options={[{ value: '', label: 'All statuses' }, ...orderStatuses.map((s) => ({ value: s, label: s }))]}
              containerClassName="xl:w-44"
            />
            <Input label="From (UTC)" type="date" value={list.filters.from} onChange={(e) => list.setFilter('from', e.target.value)} containerClassName="xl:w-44" />
            <Input
              label="To (UTC)"
              type="date"
              value={list.filters.to}
              onChange={(e) => list.setFilter('to', e.target.value)}
              error={invalidRange ? '“To” must be on or after “From”.' : undefined}
              containerClassName="xl:w-44"
            />
          </div>
        </div>
        <DataTable
          caption="Orders"
          columns={columns}
          query={query}
          rowKey={(o) => o.id}
          sort={{ sortBy: list.sortBy, sortDirection: list.sortDirection, onToggle: list.toggleSort }}
          onPageChange={list.setPage}
          empty={filtered ? { title: 'No matching orders', description: 'Try a different search or clear the filters.' } : { title: 'No orders yet', description: 'Create the first order for a customer.' }}
        />
      </Card>
    </>
  )
}

export default OrdersPage
