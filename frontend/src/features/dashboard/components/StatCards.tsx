import { useQuery } from '@tanstack/react-query'
import type { LucideIcon } from 'lucide-react'
import { CheckCircle2, Clock3, DollarSign, Package, ShoppingCart, UsersRound } from 'lucide-react'
import { Card } from '@/components/ui/Card'
import { ErrorState, Skeleton } from '@/components/ui/Feedback'
import { errorMessage } from '@/services/api/api-error'
import { formatCurrency, formatNumber } from '@/utils/format'
import { dashboardQueries, type DashboardSummary } from '../api'

interface StatDefinition {
  label: string
  icon: LucideIcon
  value: (s: DashboardSummary) => string
  detail?: (s: DashboardSummary) => string
  accent: string
}

const stats: StatDefinition[] = [
  {
    label: 'Total revenue',
    icon: DollarSign,
    value: (s) => formatCurrency(s.totalRevenue),
    detail: () => 'Confirmed to delivered orders',
    accent: 'bg-primary-50 text-primary-700',
  },
  {
    label: 'Total orders',
    icon: ShoppingCart,
    value: (s) => formatNumber(s.totalOrders),
    detail: (s) => `${formatNumber(s.cancelledOrders)} cancelled`,
    accent: 'bg-info-50 text-info-700',
  },
  {
    label: 'Customers',
    icon: UsersRound,
    value: (s) => formatNumber(s.totalCustomers),
    detail: (s) => `${formatNumber(s.activeCustomers)} active`,
    accent: 'bg-success-50 text-success-700',
  },
  {
    label: 'Products',
    icon: Package,
    value: (s) => formatNumber(s.totalProducts),
    detail: (s) => `${formatNumber(s.activeProducts)} active`,
    accent: 'bg-surface-muted text-ink-muted',
  },
  {
    label: 'Pending orders',
    icon: Clock3,
    value: (s) => formatNumber(s.pendingOrders),
    detail: () => 'Awaiting confirmation',
    accent: 'bg-warning-50 text-warning-700',
  },
  {
    label: 'Completed orders',
    icon: CheckCircle2,
    value: (s) => formatNumber(s.completedOrders),
    detail: () => 'Delivered',
    accent: 'bg-success-50 text-success-700',
  },
]

export function StatCards() {
  const query = useQuery(dashboardQueries.summary())

  if (query.isError) {
    return (
      <Card>
        <ErrorState message={errorMessage(query.error)} onRetry={() => void query.refetch()} retrying={query.isFetching} />
      </Card>
    )
  }

  return (
    <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-3 2xl:grid-cols-6" aria-busy={query.isPending}>
      {stats.map(({ label, icon: Icon, value, detail, accent }) => (
        <Card key={label} className="p-5">
          <div className="flex items-start justify-between gap-3">
            <p className="text-sm font-medium text-ink-subtle">{label}</p>
            <span className={`flex size-8 items-center justify-center rounded-lg ${accent}`}>
              <Icon className="size-4" aria-hidden />
            </span>
          </div>
          {query.isPending ? (
            <>
              <Skeleton className="mt-3 h-7 w-28" />
              <Skeleton className="mt-2 h-3.5 w-24" />
            </>
          ) : (
            <>
              <p className="mt-2 text-2xl font-semibold tracking-tight text-ink tabular-nums">{value(query.data)}</p>
              {detail && <p className="mt-1 text-xs text-ink-subtle">{detail(query.data)}</p>}
            </>
          )}
        </Card>
      ))}
    </div>
  )
}
