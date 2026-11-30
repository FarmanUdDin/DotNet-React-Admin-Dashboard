import { useMemo, useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Area, AreaChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { Card, CardBody, CardHeader } from '@/components/ui/Card'
import { EmptyState, ErrorState, Skeleton } from '@/components/ui/Feedback'
import { errorMessage } from '@/services/api/api-error'
import { cn } from '@/utils/cn'
import { addUtcDays, formatCompactCurrency, formatCurrency, formatMonth, formatNumber, formatShortDate, toIsoDate, utcToday } from '@/utils/format'
import { dashboardQueries, type SalesGrouping, type SalesOverviewParams } from '../api'

const ranges = [
  { id: '7d', label: '7 days', days: 7, groupBy: 'Day' },
  { id: '30d', label: '30 days', days: 30, groupBy: 'Day' },
  { id: '90d', label: '90 days', days: 90, groupBy: 'Week' },
  { id: '12m', label: '12 months', days: 365, groupBy: 'Month' },
] as const satisfies readonly { id: string; label: string; days: number; groupBy: SalesGrouping }[]

type RangeId = (typeof ranges)[number]['id']

function paramsFor(rangeId: RangeId): SalesOverviewParams {
  const range = ranges.find((r) => r.id === rangeId) ?? ranges[1]
  const to = utcToday()
  return { from: toIsoDate(addUtcDays(to, -(range.days - 1))), to: toIsoDate(to), groupBy: range.groupBy }
}

export function SalesOverviewChart() {
  const [rangeId, setRangeId] = useState<RangeId>('30d')
  const params = useMemo(() => paramsFor(rangeId), [rangeId])
  const query = useQuery({ ...dashboardQueries.sales(params), placeholderData: keepPreviousData })

  const labelFor = (isoDate: string) => (params.groupBy === 'Month' ? formatMonth(isoDate) : formatShortDate(isoDate))

  return (
    <Card>
      <CardHeader
        title="Sales overview"
        description={
          query.data
            ? `${formatCurrency(query.data.totalRevenue)} from ${formatNumber(query.data.totalOrders)} orders`
            : 'Revenue from confirmed, processing, shipped and delivered orders'
        }
        action={
          <div role="group" aria-label="Date range" className="inline-flex rounded-control border border-line bg-surface-muted p-0.5">
            {ranges.map((range) => (
              <button
                key={range.id}
                type="button"
                onClick={() => setRangeId(range.id)}
                aria-pressed={rangeId === range.id}
                className={cn(
                  'rounded-md px-2.5 py-1 text-xs font-medium transition-colors',
                  rangeId === range.id ? 'bg-surface text-ink shadow-sm' : 'text-ink-subtle hover:text-ink',
                )}
              >
                {range.label}
              </button>
            ))}
          </div>
        }
      />
      <CardBody>
        {query.isPending ? (
          <Skeleton className="h-72 w-full" />
        ) : query.isError ? (
          <ErrorState message={errorMessage(query.error)} onRetry={() => void query.refetch()} retrying={query.isFetching} />
        ) : query.data.totalOrders === 0 ? (
          <EmptyState title="No sales in this period" description="Revenue appears here once orders are confirmed." className="h-72" />
        ) : (
          <div className={cn('h-72', query.isPlaceholderData && 'opacity-60')} role="img" aria-label={`Revenue chart, ${ranges.find((r) => r.id === rangeId)?.label ?? ''}`}>
            <ResponsiveContainer width="100%" height="100%">
              <AreaChart data={query.data.periods} margin={{ top: 8, right: 8, bottom: 0, left: 0 }}>
                <defs>
                  <linearGradient id="revenueFill" x1="0" y1="0" x2="0" y2="1">
                    <stop offset="0%" stopColor="var(--color-primary-600)" stopOpacity={0.18} />
                    <stop offset="100%" stopColor="var(--color-primary-600)" stopOpacity={0} />
                  </linearGradient>
                </defs>
                <CartesianGrid stroke="var(--color-line)" strokeDasharray="3 3" vertical={false} />
                <XAxis dataKey="periodStart" tickFormatter={labelFor} tick={{ fontSize: 12, fill: 'var(--color-ink-subtle)' }} tickLine={false} axisLine={false} minTickGap={24} />
                <YAxis tickFormatter={(value: number) => formatCompactCurrency(value)} tick={{ fontSize: 12, fill: 'var(--color-ink-subtle)' }} tickLine={false} axisLine={false} width={64} />
                <Tooltip
                  cursor={{ stroke: 'var(--color-line-strong)' }}
                  content={({ active, payload }) => {
                    const period = active ? (payload[0]?.payload as { periodStart: string; revenue: number; orderCount: number } | undefined) : undefined
                    if (!period) return null
                    return (
                      <div className="rounded-control border border-line bg-surface px-3 py-2 text-xs shadow-popover">
                        <p className="font-medium text-ink">{labelFor(period.periodStart)}</p>
                        <p className="mt-1 text-ink-muted">Revenue: {formatCurrency(period.revenue)}</p>
                        <p className="text-ink-muted">Orders: {formatNumber(period.orderCount)}</p>
                      </div>
                    )
                  }}
                />
                <Area type="monotone" dataKey="revenue" stroke="var(--color-primary-600)" strokeWidth={2} fill="url(#revenueFill)" isAnimationActive={false} />
              </AreaChart>
            </ResponsiveContainer>
          </div>
        )}
      </CardBody>
    </Card>
  )
}
