import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate } from 'react-router-dom'
import { Eye, Pencil, Plus } from 'lucide-react'
import { DataTable, type Column } from '@/components/shared/DataTable'
import { PageHeader } from '@/components/shared/PageHeader'
import { RowActions } from '@/components/shared/RowActions'
import { ActiveBadge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { Select } from '@/components/ui/Field'
import { SearchInput } from '@/components/ui/SearchInput'
import { Can } from '@/features/auth/components/Can'
import { usePermission } from '@/features/auth/hooks/usePermission'
import { useListParams } from '@/hooks/useListParams'
import { formatDate, formatNumber } from '@/utils/format'
import { customerQueries, type Customer } from '../api'
import { CustomerFormDialog } from '../components/CustomerFormDialog'

const filterKeys = ['isActive'] as const

const columns: Column<Customer>[] = [
  {
    id: 'name',
    header: 'Customer',
    sortKey: 'lastName',
    cell: (c) => (
      <>
        <Link to={`/customers/${c.id}`} className="font-medium text-ink hover:text-primary-700 hover:underline">
          {c.firstName} {c.lastName}
        </Link>
        <p className="text-xs text-ink-subtle">{c.email}</p>
      </>
    ),
  },
  { id: 'phone', header: 'Phone', cell: (c) => <span className="text-ink-muted">{c.phoneNumber ?? '—'}</span>, hideOnMobile: true },
  {
    id: 'location',
    header: 'Location',
    cell: (c) => <span className="text-ink-muted">{[c.city, c.country].filter(Boolean).join(', ') || '—'}</span>,
    hideOnMobile: true,
  },
  { id: 'orders', header: 'Orders', cell: (c) => formatNumber(c.orderCount), className: 'text-right tabular-nums' },
  { id: 'status', header: 'Status', cell: (c) => <ActiveBadge isActive={c.isActive} />, hideOnMobile: true },
  { id: 'created', header: 'Created', sortKey: 'createdAt', cell: (c) => <span className="text-ink-muted">{formatDate(c.createdAt)}</span>, hideOnMobile: true },
]

export function CustomersPage() {
  const list = useListParams(filterKeys)
  const query = useQuery(customerQueries.list(list.apiParams))
  const navigate = useNavigate()
  const canManage = usePermission('manageCustomers')
  const [editing, setEditing] = useState<Customer | null | undefined>(undefined)

  return (
    <>
      <PageHeader
        title="Customers"
        description="Everyone who has ordered or may order from you."
        actions={
          <Can permission="manageCustomers">
            <Button icon={<Plus className="size-4" aria-hidden />} onClick={() => setEditing(null)}>
              New customer
            </Button>
          </Can>
        }
      />

      <Card>
        <div className="flex flex-col gap-3 border-b border-line p-4 sm:flex-row sm:items-center">
          <SearchInput value={list.search} onChange={list.setSearch} placeholder="Search name, email or phone" label="Search customers" />
          <Select
            aria-label="Status"
            value={list.filters.isActive}
            onChange={(e) => list.setFilter('isActive', e.target.value)}
            options={[
              { value: '', label: 'All statuses' },
              { value: 'true', label: 'Active' },
              { value: 'false', label: 'Inactive' },
            ]}
            containerClassName="sm:w-44"
          />
        </div>
        <DataTable
          caption="Customers"
          columns={columns}
          query={query}
          rowKey={(c) => c.id}
          sort={{ sortBy: list.sortBy, sortDirection: list.sortDirection, onToggle: list.toggleSort }}
          onPageChange={list.setPage}
          empty={
            list.search || list.filters.isActive
              ? { title: 'No matching customers', description: 'Try a different search or clear the filter.' }
              : { title: 'No customers yet', description: canManage ? 'Add your first customer to start taking orders.' : undefined }
          }
          rowActions={(c) => (
            <RowActions
              label={`${c.firstName} ${c.lastName}`}
              actions={[
                { label: 'View details', icon: <Eye className="size-4 text-ink-subtle" aria-hidden />, onSelect: () => void navigate(`/customers/${c.id}`) },
                { label: 'Edit', icon: <Pencil className="size-4 text-ink-subtle" aria-hidden />, onSelect: () => setEditing(c), visible: canManage },
              ]}
            />
          )}
        />
      </Card>

      <CustomerFormDialog
        open={editing !== undefined}
        customer={editing}
        onClose={() => setEditing(undefined)}
        onSaved={(saved) => {
          if (editing === null) void navigate(`/customers/${saved.id}`)
        }}
      />
    </>
  )
}

export default CustomersPage
