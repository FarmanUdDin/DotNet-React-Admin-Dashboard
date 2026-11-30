import { ActiveBadge } from '@/components/ui/Badge'
import { activeFilter } from '@/components/shared/list-filters'
import { ResourceListPage, type Column } from '@/components/shared/ResourceListPage'
import { cn } from '@/utils/cn'
import { formatCurrency, formatNumber } from '@/utils/format'

/** ProductResponse */
export interface Product {
  id: string
  name: string
  sku: string
  description: string | null
  price: number
  stockQuantity: number
  isActive: boolean
  categoryId: string
  categoryName: string
  createdAt: string
  updatedAt: string
}

const LOW_STOCK = 5

const columns: Column<Product>[] = [
  {
    header: 'Product',
    cell: (p) => (
      <>
        <p className="font-medium">{p.name}</p>
        <p className="text-xs text-ink-subtle">{p.sku}</p>
      </>
    ),
  },
  { header: 'Category', cell: (p) => <span className="text-ink-muted">{p.categoryName}</span>, hideOnMobile: true },
  { header: 'Price', cell: (p) => formatCurrency(p.price), className: 'text-right tabular-nums whitespace-nowrap' },
  {
    header: 'Stock',
    cell: (p) => (
      <span className={cn('tabular-nums', p.stockQuantity <= LOW_STOCK && 'font-medium text-warning-700')}>
        {formatNumber(p.stockQuantity)}
      </span>
    ),
    className: 'text-right',
  },
  { header: 'Status', cell: (p) => <ActiveBadge isActive={p.isActive} />, hideOnMobile: true },
]

export function ProductsPage() {
  return (
    <ResourceListPage<Product>
      resource="products"
      endpoint="/products"
      description="Your catalog with live prices and stock. Low stock is highlighted."
      columns={columns}
      rowKey={(p) => p.id}
      searchPlaceholder="Search name or SKU"
      filters={[activeFilter]}
      emptyTitle="No products yet"
    />
  )
}

export default ProductsPage
