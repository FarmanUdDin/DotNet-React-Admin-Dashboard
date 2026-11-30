import { useAuth } from '@/features/auth/hooks/auth-context'
import { RecentOrdersCard } from '../components/RecentOrdersCard'
import { SalesOverviewChart } from '../components/SalesOverviewChart'
import { StatCards } from '../components/StatCards'
import { TopProductsCard } from '../components/TopProductsCard'

export function DashboardPage() {
  const { user } = useAuth()

  return (
    <div className="space-y-6">
      <div>
        <h2 className="text-xl font-semibold tracking-tight text-ink">Welcome back{user ? `, ${user.firstName}` : ''}</h2>
        <p className="mt-1 text-ink-subtle">Here is how the business is doing. All figures come straight from AdminFlow.</p>
      </div>

      <StatCards />
      <SalesOverviewChart />

      <div className="grid grid-cols-1 gap-6 xl:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
        <RecentOrdersCard />
        <TopProductsCard />
      </div>
    </div>
  )
}

export default DashboardPage
