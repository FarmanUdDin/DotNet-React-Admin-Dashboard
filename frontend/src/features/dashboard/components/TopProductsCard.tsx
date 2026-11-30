import { useQuery } from '@tanstack/react-query'
import { Card, CardBody, CardHeader } from '@/components/ui/Card'
import { EmptyState, ErrorState, Skeleton } from '@/components/ui/Feedback'
import { errorMessage } from '@/services/api/api-error'
import { formatCurrency, formatNumber } from '@/utils/format'
import { dashboardQueries } from '../api'

export function TopProductsCard() {
  const query = useQuery(dashboardQueries.topProducts(5))
  const maxRevenue = Math.max(1, ...(query.data ?? []).map((p) => p.revenue))

  return (
    <Card>
      <CardHeader title="Top products" description="By revenue, excluding pending and cancelled orders" />
      <CardBody>
        {query.isPending ? (
          <div className="space-y-4">
            {Array.from({ length: 5 }, (_, i) => (
              <Skeleton key={i} className="h-10 w-full" />
            ))}
          </div>
        ) : query.isError ? (
          <ErrorState message={errorMessage(query.error)} onRetry={() => void query.refetch()} retrying={query.isFetching} />
        ) : query.data.length === 0 ? (
          <EmptyState title="No product sales yet" description="Best sellers appear once orders are confirmed." />
        ) : (
          <ol className="space-y-4">
            {query.data.map((product, index) => (
              <li key={product.productId}>
                <div className="flex items-baseline justify-between gap-3">
                  <p className="min-w-0 truncate font-medium text-ink">
                    <span className="mr-2 text-ink-subtle tabular-nums">{index + 1}.</span>
                    {product.productName}
                  </p>
                  <p className="shrink-0 font-medium text-ink tabular-nums">{formatCurrency(product.revenue)}</p>
                </div>
                <div className="mt-1.5 flex items-center gap-3">
                  <div className="h-1.5 flex-1 overflow-hidden rounded-full bg-surface-muted" aria-hidden>
                    <div className="h-full rounded-full bg-primary-500" style={{ width: `${Math.max(4, (product.revenue / maxRevenue) * 100)}%` }} />
                  </div>
                  <p className="shrink-0 text-xs text-ink-subtle">
                    {product.sku} · {formatNumber(product.quantitySold)} sold
                  </p>
                </div>
              </li>
            ))}
          </ol>
        )}
      </CardBody>
    </Card>
  )
}
