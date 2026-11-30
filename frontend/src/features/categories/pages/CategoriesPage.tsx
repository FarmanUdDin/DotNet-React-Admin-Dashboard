import { ActiveBadge } from '@/components/ui/Badge'
import { activeFilter } from '@/components/shared/list-filters'
import { ResourceListPage, type Column } from '@/components/shared/ResourceListPage'
import { formatDate, formatNumber } from '@/utils/format'

/** CategoryResponse */
export interface Category {
  id: string
  name: string
  description: string | null
  isActive: boolean
  productCount: number
  createdAt: string
  updatedAt: string
}

const columns: Column<Category>[] = [
  {
    header: 'Category',
    cell: (c) => (
      <>
        <p className="font-medium">{c.name}</p>
        {c.description && <p className="line-clamp-1 text-xs text-ink-subtle">{c.description}</p>}
      </>
    ),
  },
  { header: 'Products', cell: (c) => formatNumber(c.productCount), className: 'text-right tabular-nums' },
  { header: 'Status', cell: (c) => <ActiveBadge isActive={c.isActive} /> },
  { header: 'Created', cell: (c) => <span className="text-ink-muted">{formatDate(c.createdAt)}</span>, hideOnMobile: true },
]

export function CategoriesPage() {
  return (
    <ResourceListPage<Category>
      resource="categories"
      endpoint="/categories"
      description="Product categories. Categories are deactivated rather than deleted, so order history stays intact."
      columns={columns}
      rowKey={(c) => c.id}
      searchPlaceholder="Search categories"
      filters={[activeFilter]}
      emptyTitle="No categories yet"
    />
  )
}

export default CategoriesPage
