import '@testing-library/jest-dom/vitest'
import { cleanup, configure } from '@testing-library/react'
import { afterAll, afterEach, beforeAll } from 'vitest'
import { tokenStore } from '@/services/auth/token-store'
import { server } from './server'

// Lazy pages are transformed on first import in Vitest; allow for that on slow machines.
configure({ asyncUtilTimeout: 5000 })

beforeAll(async () => {
  // Any request without a handler fails the test (MSW 3 option name).
  server.listen({ onUnhandledFrame: 'error' })

  // Warm up the code-split pages (the dashboard pulls in Recharts) once per test file.
  await Promise.all([
    import('@/features/dashboard/pages/DashboardPage'),
    import('@/features/customers/pages/CustomersPage'),
    import('@/features/customers/pages/CustomerDetailsPage'),
    import('@/features/users/pages/UsersPage'),
    import('@/features/products/pages/ProductsPage'),
    import('@/features/categories/pages/CategoriesPage'),
    import('@/features/orders/pages/OrdersPage'),
    import('@/features/orders/pages/OrderDetailsPage'),
    import('@/features/orders/pages/NewOrderPage'),
    import('@/features/auth/pages/SetupPasswordPage'),
  ])
}, 60_000)

afterEach(() => {
  cleanup()
  server.resetHandlers()
  tokenStore.clear()
})

afterAll(() => server.close())

// Recharts' ResponsiveContainer needs ResizeObserver, which jsdom does not implement.
class ResizeObserverStub {
  observe() {
    /* no-op */
  }
  unobserve() {
    /* no-op */
  }
  disconnect() {
    /* no-op */
  }
}
if (!('ResizeObserver' in globalThis)) {
  Object.defineProperty(globalThis, 'ResizeObserver', { value: ResizeObserverStub, writable: true })
}
