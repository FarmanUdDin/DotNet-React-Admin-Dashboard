import type { ReactNode } from 'react'
import { QueryClientProvider, type QueryClient } from '@tanstack/react-query'
import { render } from '@testing-library/react'
import { createMemoryRouter, RouterProvider, type RouteObject } from 'react-router-dom'
import { createQueryClient } from '@/app/query-client'
import { routes as appRoutes } from '@/app/router'
import { ToastProvider } from '@/components/ui/Toast'
import { AuthProvider } from '@/features/auth/components/AuthProvider'

export function testQueryClient(): QueryClient {
  const client = createQueryClient()
  client.setDefaultOptions({ queries: { ...client.getDefaultOptions().queries, retry: false } })
  return client
}

/** Renders the real application routes (guards, layout, pages) at a given URL. */
export function renderApp(initialPath: string, options: { routes?: RouteObject[]; queryClient?: QueryClient } = {}) {
  const queryClient = options.queryClient ?? testQueryClient()
  const router = createMemoryRouter(options.routes ?? appRoutes, { initialEntries: [initialPath] })

  const result = render(
    <QueryClientProvider client={queryClient}>
      <ToastProvider>
        <AuthProvider>
          <RouterProvider router={router} />
        </AuthProvider>
      </ToastProvider>
    </QueryClientProvider>,
  )

  return { ...result, router, queryClient }
}

/** Renders a component inside the providers without routes. */
export function renderWithProviders(ui: ReactNode, queryClient = testQueryClient()) {
  return {
    queryClient,
    ...render(
      <QueryClientProvider client={queryClient}>
        <ToastProvider>{ui}</ToastProvider>
      </QueryClientProvider>,
    ),
  }
}
