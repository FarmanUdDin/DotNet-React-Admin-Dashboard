import { describe, expect, it } from 'vitest'
import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { delay, http, HttpResponse } from 'msw'
import { api, makeAuthResponse, problem, server } from '@/test/server'
import { renderApp } from '@/test/render'

const summary = {
  totalRevenue: 12345.67,
  totalOrders: 42,
  pendingOrders: 5,
  completedOrders: 30,
  cancelledOrders: 2,
  totalCustomers: 18,
  activeCustomers: 17,
  totalProducts: 9,
  activeProducts: 8,
}

function signedInAs() {
  server.use(http.post(api('/auth/refresh'), () => HttpResponse.json(makeAuthResponse(['Manager']))))
}

function healthyHandlers() {
  return [
    http.get(api('/dashboard/summary'), async () => {
      await delay(30)
      return HttpResponse.json(summary)
    }),
    http.get(api('/dashboard/sales-overview'), ({ request }) => {
      const url = new URL(request.url)
      return HttpResponse.json({
        from: url.searchParams.get('from'),
        to: url.searchParams.get('to'),
        groupBy: 'Day',
        totalRevenue: 500,
        totalOrders: 3,
        periods: [
          { periodStart: '2026-11-28', periodEnd: '2026-11-28', revenue: 200, orderCount: 1 },
          { periodStart: '2026-11-29', periodEnd: '2026-11-29', revenue: 300, orderCount: 2 },
        ],
      })
    }),
    http.get(api('/dashboard/recent-orders'), () =>
      HttpResponse.json([
        { orderId: 'o1', orderNumber: 'ORD-20261129-6YEJBYKJ', customerName: 'Jane Doe', totalAmount: 166.07, status: 'Delivered', orderDate: '2026-11-29T16:52:03Z' },
      ]),
    ),
    http.get(api('/dashboard/top-products'), () =>
      HttpResponse.json([{ productId: 'p1', productName: 'Wireless Mouse', sku: 'WM-100', quantitySold: 12, revenue: 239.88 }]),
    ),
  ]
}

describe('dashboard page', () => {
  it('shows skeletons while loading, then the real figures formatted', async () => {
    signedInAs()
    server.use(...healthyHandlers())

    renderApp('/dashboard')

    await screen.findByRole('heading', { name: /welcome back/i })
    expect(document.querySelector('[aria-busy="true"]')).not.toBeNull()

    expect(await screen.findByText('$12,345.67')).toBeInTheDocument()
    expect(screen.getByText('42')).toBeInTheDocument()
    expect(screen.getByText('17 active')).toBeInTheDocument()
    expect(screen.getByText('ORD-20261129-6YEJBYKJ')).toBeInTheDocument()
    expect(screen.getByText('$166.07')).toBeInTheDocument()
    expect(screen.getByText('Wireless Mouse')).toBeInTheDocument()
    expect(screen.getByText(/\$500\.00 from 3 orders/)).toBeInTheDocument()
  })

  it('requests the sales overview as an inclusive UTC date range', async () => {
    signedInAs()
    const requests: URL[] = []
    server.use(
      http.get(api('/dashboard/sales-overview'), ({ request }) => {
        requests.push(new URL(request.url))
        return HttpResponse.json({ from: '', to: '', groupBy: 'Month', totalRevenue: 0, totalOrders: 0, periods: [] })
      }),
      ...healthyHandlers(),
    )
    const user = userEvent.setup()

    renderApp('/dashboard')
    await user.click(await screen.findByRole('button', { name: '12 months' }))

    await screen.findAllByText(/no sales in this period/i)
    const last = requests.at(-1)!
    expect(last.searchParams.get('groupBy')).toBe('month')
    expect(last.searchParams.get('from')).toMatch(/^\d{4}-\d{2}-\d{2}$/)
    expect(last.searchParams.get('to')).toBe(new Date().toISOString().slice(0, 10))
  })

  it('shows an honest error state (no fake numbers) and recovers on retry', async () => {
    signedInAs()
    let fail = true
    server.use(
      http.get(api('/dashboard/summary'), () => (fail ? problem(500, 'Internal Server Error') : HttpResponse.json(summary))),
      ...healthyHandlers(),
    )
    const user = userEvent.setup()

    renderApp('/dashboard')

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent(/could not load data/i)
    expect(alert).toHaveTextContent(/something went wrong on the server/i)
    expect(screen.queryByText('$12,345.67')).not.toBeInTheDocument()

    fail = false
    await user.click(within(alert).getByRole('button', { name: /try again/i }))
    expect(await screen.findByText('$12,345.67')).toBeInTheDocument()
  })

  it('shows empty states when there is no data yet', async () => {
    signedInAs()
    server.use(
      http.get(api('/dashboard/recent-orders'), () => HttpResponse.json([])),
      http.get(api('/dashboard/top-products'), () => HttpResponse.json([])),
      ...healthyHandlers(),
    )

    renderApp('/dashboard')

    expect(await screen.findByText(/no orders yet/i)).toBeInTheDocument()
    expect(screen.getByText(/no product sales yet/i)).toBeInTheDocument()
  })
})
