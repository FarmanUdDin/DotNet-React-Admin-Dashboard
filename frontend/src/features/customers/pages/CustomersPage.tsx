import { ActiveBadge } from '@/components/ui/Badge'
import { activeFilter } from '@/components/shared/list-filters'
import { ResourceListPage, type Column } from '@/components/shared/ResourceListPage'
import { formatNumber } from '@/utils/format'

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

const columns: Column<Customer>[] = [
  {
    header: 'Customer',
    cell: (c) => (
      <>
        <p className="font-medium">
          {c.firstName} {c.lastName}
        </p>
        <p className="text-xs text-ink-subtle">{c.email}</p>
      </>
    ),
  },
  { header: 'Phone', cell: (c) => <span className="text-ink-muted">{c.phoneNumber ?? '—'}</span>, hideOnMobile: true },
  {
    header: 'Location',
    cell: (c) => <span className="text-ink-muted">{[c.city, c.country].filter(Boolean).join(', ') || '—'}</span>,
    hideOnMobile: true,
  },
  { header: 'Orders', cell: (c) => formatNumber(c.orderCount), className: 'text-right tabular-nums' },
  { header: 'Status', cell: (c) => <ActiveBadge isActive={c.isActive} />, hideOnMobile: true },
]

export function CustomersPage() {
  return (
    <ResourceListPage<Customer>
      resource="customers"
      endpoint="/customers"
      description="Everyone who has ordered or may order from you."
      columns={columns}
      rowKey={(c) => c.id}
      searchPlaceholder="Search name, email or phone"
      filters={[activeFilter]}
      emptyTitle="No customers yet"
    />
  )
}

export default CustomersPage
