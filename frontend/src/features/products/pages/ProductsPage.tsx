import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { PackagePlus, Pencil, Plus, Power, PowerOff } from 'lucide-react'
import { DataTable, type Column } from '@/components/shared/DataTable'
import { PageHeader } from '@/components/shared/PageHeader'
import { RowActions } from '@/components/shared/RowActions'
import { ActiveBadge, Badge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { ConfirmDialog } from '@/components/ui/Dialog'
import { Select } from '@/components/ui/Field'
import { SearchInput } from '@/components/ui/SearchInput'
import { useToast } from '@/components/ui/toast-context'
import { categoryQueries } from '@/features/categories/api'
import { useListParams } from '@/hooks/useListParams'
import { errorMessage } from '@/services/api/api-error'
import { formatCurrency, formatDate, formatNumber } from '@/utils/format'
import { productQueries, useSetProductStatus, type Product } from '../api'
import { ProductFormDialog } from '../components/ProductFormDialog'
import { StockAdjustmentDialog } from '../components/StockAdjustmentDialog'

const LOW_STOCK = 5
const filterKeys = ['categoryId', 'isActive'] as const

const columns: Column<Product>[] = [
  {
    id: 'product',
    header: 'Product',
    sortKey: 'name',
    cell: (p) => (
      <>
        <p className="font-medium">{p.name}</p>
        <p className="text-xs text-ink-subtle">{p.sku}</p>
      </>
    ),
  },
  { id: 'category', header: 'Category', cell: (p) => <span className="text-ink-muted">{p.categoryName}</span>, hideOnMobile: true },
  { id: 'price', header: 'Price', sortKey: 'price', cell: (p) => formatCurrency(p.price), className: 'text-right tabular-nums whitespace-nowrap' },
  {
    id: 'stock',
    header: 'Stock',
    sortKey: 'stock',
    className: 'text-right',
    cell: (p) =>
      p.stockQuantity <= LOW_STOCK ? (
        <Badge tone={p.stockQuantity === 0 ? 'danger' : 'warning'}>
          {formatNumber(p.stockQuantity)} {p.stockQuantity === 0 ? 'out of stock' : 'low'}
        </Badge>
      ) : (
        <span className="tabular-nums">{formatNumber(p.stockQuantity)}</span>
      ),
  },
  { id: 'status', header: 'Status', cell: (p) => <ActiveBadge isActive={p.isActive} />, hideOnMobile: true },
  { id: 'created', header: 'Created', sortKey: 'createdAt', cell: (p) => <span className="text-ink-muted">{formatDate(p.createdAt)}</span>, hideOnMobile: true },
]

export function ProductsPage() {
  const list = useListParams(filterKeys)
  const query = useQuery(productQueries.list(list.apiParams))
  const categories = useQuery(categoryQueries.options())
  const toast = useToast()
  const setStatus = useSetProductStatus()
  const [editing, setEditing] = useState<Product | null | undefined>(undefined)
  const [adjusting, setAdjusting] = useState<Product | null>(null)
  const [toggling, setToggling] = useState<Product | null>(null)

  const confirmToggle = async () => {
    if (!toggling) return
    try {
      await setStatus.mutateAsync({ id: toggling.id, isActive: !toggling.isActive })
      toast.success(toggling.isActive ? 'Product deactivated' : 'Product activated', toggling.name)
      setToggling(null)
    } catch (error) {
      toast.error('Could not change the product status', errorMessage(error))
    }
  }

  const filtered = Boolean(list.search || list.filters.categoryId || list.filters.isActive)

  return (
    <>
      <PageHeader
        title="Products"
        description="Your catalog with live prices and stock. Products are deactivated rather than deleted because past orders refer to them."
        actions={
          <Button icon={<Plus className="size-4" aria-hidden />} onClick={() => setEditing(null)}>
            New product
          </Button>
        }
      />

      <Card>
        <div className="flex flex-col gap-3 border-b border-line p-4 lg:flex-row lg:items-center">
          <SearchInput value={list.search} onChange={list.setSearch} placeholder="Search name or SKU" label="Search products" />
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:flex">
            <Select
              aria-label="Category"
              value={list.filters.categoryId}
              onChange={(e) => list.setFilter('categoryId', e.target.value)}
              options={[{ value: '', label: 'All categories' }, ...(categories.data ?? []).map((c) => ({ value: c.id, label: c.name }))]}
              containerClassName="lg:w-52"
            />
            <Select
              aria-label="Status"
              value={list.filters.isActive}
              onChange={(e) => list.setFilter('isActive', e.target.value)}
              options={[
                { value: '', label: 'All statuses' },
                { value: 'true', label: 'Active' },
                { value: 'false', label: 'Inactive' },
              ]}
              containerClassName="lg:w-40"
            />
          </div>
        </div>
        <DataTable
          caption="Products"
          columns={columns}
          query={query}
          rowKey={(p) => p.id}
          sort={{ sortBy: list.sortBy, sortDirection: list.sortDirection, onToggle: list.toggleSort }}
          onPageChange={list.setPage}
          empty={
            filtered
              ? { title: 'No matching products', description: 'Try a different search or clear the filters.' }
              : { title: 'No products yet', description: 'Create a category first, then add products.' }
          }
          rowActions={(p) => (
            <RowActions
              label={p.name}
              actions={[
                { label: 'Edit', icon: <Pencil className="size-4 text-ink-subtle" aria-hidden />, onSelect: () => setEditing(p) },
                { label: 'Adjust stock', icon: <PackagePlus className="size-4 text-ink-subtle" aria-hidden />, onSelect: () => setAdjusting(p) },
                {
                  label: p.isActive ? 'Deactivate' : 'Activate',
                  icon: p.isActive ? <PowerOff className="size-4 text-ink-subtle" aria-hidden /> : <Power className="size-4 text-ink-subtle" aria-hidden />,
                  onSelect: () => setToggling(p),
                },
              ]}
            />
          )}
        />
      </Card>

      <ProductFormDialog open={editing !== undefined} product={editing} onClose={() => setEditing(undefined)} />
      <StockAdjustmentDialog product={adjusting} onClose={() => setAdjusting(null)} />
      <ConfirmDialog
        open={toggling !== null}
        onClose={() => setToggling(null)}
        onConfirm={() => void confirmToggle()}
        pending={setStatus.isPending}
        tone={toggling?.isActive ? 'danger' : 'primary'}
        title={toggling?.isActive ? 'Deactivate product?' : 'Activate product?'}
        confirmLabel={toggling?.isActive ? 'Deactivate' : 'Activate'}
        message={
          toggling?.isActive ? (
            <>
              <strong className="text-ink">{toggling.name}</strong> can no longer be added to new orders. Existing orders and their prices are not affected.
            </>
          ) : (
            <>
              <strong className="text-ink">{toggling?.name}</strong> can be ordered again.
            </>
          )
        }
      />
    </>
  )
}

export default ProductsPage
