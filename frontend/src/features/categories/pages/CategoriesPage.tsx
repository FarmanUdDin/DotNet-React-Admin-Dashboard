import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Pencil, Plus, Power, PowerOff } from 'lucide-react'
import { DataTable, type Column } from '@/components/shared/DataTable'
import { PageHeader } from '@/components/shared/PageHeader'
import { RowActions } from '@/components/shared/RowActions'
import { ActiveBadge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { ConfirmDialog } from '@/components/ui/Dialog'
import { Select } from '@/components/ui/Field'
import { SearchInput } from '@/components/ui/SearchInput'
import { useToast } from '@/components/ui/toast-context'
import { useListParams } from '@/hooks/useListParams'
import { errorMessage } from '@/services/api/api-error'
import { formatDate, formatNumber } from '@/utils/format'
import { categoryQueries, useSetCategoryStatus, type Category } from '../api'
import { CategoryFormDialog } from '../components/CategoryFormDialog'

const filterKeys = ['isActive'] as const

const columns: Column<Category>[] = [
  {
    id: 'name',
    header: 'Category',
    sortKey: 'name',
    cell: (c) => (
      <>
        <p className="font-medium">{c.name}</p>
        {c.description && <p className="line-clamp-1 max-w-md text-xs text-ink-subtle">{c.description}</p>}
      </>
    ),
  },
  { id: 'products', header: 'Products', sortKey: 'productCount', cell: (c) => formatNumber(c.productCount), className: 'text-right tabular-nums' },
  { id: 'status', header: 'Status', cell: (c) => <ActiveBadge isActive={c.isActive} /> },
  { id: 'created', header: 'Created', sortKey: 'createdAt', cell: (c) => <span className="text-ink-muted">{formatDate(c.createdAt)}</span>, hideOnMobile: true },
]

export function CategoriesPage() {
  const list = useListParams(filterKeys)
  const query = useQuery(categoryQueries.list(list.apiParams))
  const toast = useToast()
  const setStatus = useSetCategoryStatus()
  const [editing, setEditing] = useState<Category | null | undefined>(undefined)
  const [toggling, setToggling] = useState<Category | null>(null)

  const confirmToggle = async () => {
    if (!toggling) return
    try {
      await setStatus.mutateAsync({ id: toggling.id, isActive: !toggling.isActive })
      toast.success(toggling.isActive ? 'Category deactivated' : 'Category activated', toggling.name)
      setToggling(null)
    } catch (error) {
      toast.error('Could not change the category status', errorMessage(error))
    }
  }

  return (
    <>
      <PageHeader
        title="Categories"
        description="Group products for browsing and reporting. Categories are deactivated rather than deleted, so order history stays intact."
        actions={
          <Button icon={<Plus className="size-4" aria-hidden />} onClick={() => setEditing(null)}>
            New category
          </Button>
        }
      />

      <Card>
        <div className="flex flex-col gap-3 border-b border-line p-4 sm:flex-row sm:items-center">
          <SearchInput value={list.search} onChange={list.setSearch} placeholder="Search categories" label="Search categories" />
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
          caption="Categories"
          columns={columns}
          query={query}
          rowKey={(c) => c.id}
          sort={{ sortBy: list.sortBy, sortDirection: list.sortDirection, onToggle: list.toggleSort }}
          onPageChange={list.setPage}
          empty={
            list.search || list.filters.isActive
              ? { title: 'No matching categories', description: 'Try a different search or clear the filter.' }
              : { title: 'No categories yet', description: 'Create your first category to organise products.' }
          }
          rowActions={(c) => (
            <RowActions
              label={c.name}
              actions={[
                { label: 'Edit', icon: <Pencil className="size-4 text-ink-subtle" aria-hidden />, onSelect: () => setEditing(c) },
                {
                  label: c.isActive ? 'Deactivate' : 'Activate',
                  icon: c.isActive ? <PowerOff className="size-4 text-ink-subtle" aria-hidden /> : <Power className="size-4 text-ink-subtle" aria-hidden />,
                  onSelect: () => setToggling(c),
                },
              ]}
            />
          )}
        />
      </Card>

      <CategoryFormDialog open={editing !== undefined} category={editing} onClose={() => setEditing(undefined)} />

      <ConfirmDialog
        open={toggling !== null}
        onClose={() => setToggling(null)}
        onConfirm={() => void confirmToggle()}
        pending={setStatus.isPending}
        tone={toggling?.isActive ? 'danger' : 'primary'}
        title={toggling?.isActive ? 'Deactivate category?' : 'Activate category?'}
        confirmLabel={toggling?.isActive ? 'Deactivate' : 'Activate'}
        message={
          toggling?.isActive ? (
            <>
              <strong className="text-ink">{toggling.name}</strong> will no longer be available for new or moved products. Its{' '}
              {formatNumber(toggling.productCount)} existing products keep this category, and order history is unaffected.
            </>
          ) : (
            <>
              <strong className="text-ink">{toggling?.name}</strong> will be available again for products.
            </>
          )
        }
      />
    </>
  )
}

export default CategoriesPage
