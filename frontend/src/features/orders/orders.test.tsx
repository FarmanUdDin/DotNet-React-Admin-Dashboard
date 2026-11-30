import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { customer, orderDetails, orderSummary, page, product, signedInAs } from '@/test/fixtures'
import { renderApp } from '@/test/render'
import { api, problem, server } from '@/test/server'

describe('order details and status', () => {
  it('shows server totals and only the transitions the server allows', async () => {
    server.use(signedInAs('Manager'), http.get(api('/orders/ord-1'), () => HttpResponse.json(orderDetails())))

    renderApp('/orders/ord-1')

    expect(await screen.findByRole('heading', { name: 'ORD-20261130-AAAA1111' })).toBeInTheDocument()
    expect(screen.getByText('$74.97', { selector: 'dd' })).toBeInTheDocument()
    expect(screen.getByText('$7.50')).toBeInTheDocument()
    expect(screen.getByText('$82.47')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Confirm order' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Cancel order' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Mark shipped' })).not.toBeInTheDocument()
  })

  it('does not offer cancellation to staff', async () => {
    server.use(signedInAs('Staff'), http.get(api('/orders/ord-1'), () => HttpResponse.json(orderDetails())))

    renderApp('/orders/ord-1')

    expect(await screen.findByRole('button', { name: 'Confirm order' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Cancel order' })).not.toBeInTheDocument()
    expect(screen.getByText(/only managers and administrators can cancel/i)).toBeInTheDocument()
  })

  it('confirms, sends the status change and shows the server state', async () => {
    const user = userEvent.setup()
    const bodies: unknown[] = []
    // The server state changes with the PATCH, so refetches after invalidation see it too.
    let current = orderDetails()
    server.use(
      signedInAs('Manager'),
      http.get(api('/orders/ord-1'), () => HttpResponse.json(current)),
      http.patch(api('/orders/ord-1/status'), async ({ request }) => {
        bodies.push(await request.json())
        current = orderDetails({ status: 'Cancelled', allowedTransitions: [] })
        return HttpResponse.json(current)
      }),
    )

    renderApp('/orders/ord-1')
    await user.click(await screen.findByRole('button', { name: 'Cancel order' }))
    const dialog = await screen.findByRole('dialog', { name: /cancel this order/i })
    expect(dialog).toHaveTextContent(/returned to stock/i)
    await user.click(within(dialog).getByRole('button', { name: 'Cancel order' }))

    await waitFor(() => expect(bodies).toEqual([{ status: 'Cancelled' }]))
    expect(await screen.findByText(/can no longer change/i)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Confirm order' })).not.toBeInTheDocument()
  })

  it('reports a rejected transition from the API', async () => {
    const user = userEvent.setup()
    server.use(
      signedInAs('Admin'),
      http.get(api('/orders/ord-1'), () => HttpResponse.json(orderDetails())),
      http.patch(api('/orders/ord-1/status'), () =>
        problem(409, 'The order status was changed by another request. Reload the order and try again.', { code: 'order.concurrent_status_change' }),
      ),
    )

    renderApp('/orders/ord-1')
    await user.click(await screen.findByRole('button', { name: 'Confirm order' }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Confirm order' }))

    expect(await screen.findByText('The status was not changed')).toBeInTheDocument()
    expect(screen.getByText(/changed by another request/i)).toBeInTheDocument()
  })
})

describe('orders list', () => {
  it('filters by status and date range through the API', async () => {
    const user = userEvent.setup()
    const requests: URL[] = []
    server.use(
      signedInAs('Staff'),
      http.get(api('/orders'), ({ request }) => {
        requests.push(new URL(request.url))
        return HttpResponse.json(page([orderSummary()]))
      }),
    )

    renderApp('/orders')
    expect(await screen.findByText('ORD-20261130-AAAA1111')).toBeInTheDocument()

    await user.selectOptions(screen.getByRole('combobox', { name: 'Status' }), 'Pending')
    await waitFor(() => expect(requests.at(-1)?.searchParams.get('status')).toBe('Pending'))

    await user.type(screen.getByLabelText('From (UTC)'), '2026-11-01')
    await waitFor(() => expect(requests.at(-1)?.searchParams.get('from')).toBe('2026-11-01'))
  })
})

describe('new order', () => {
  it('requires a customer and products, then sends only ids, quantities and notes', async () => {
    const user = userEvent.setup()
    const bodies: unknown[] = []
    server.use(
      signedInAs('Staff'),
      http.get(api('/customers'), () => HttpResponse.json(page([customer()]))),
      http.get(api('/products'), () => HttpResponse.json(page([product()]))),
      http.post(api('/orders'), async ({ request }) => {
        bodies.push(await request.json())
        return HttpResponse.json(orderDetails(), { status: 201 })
      }),
      http.get(api('/orders/ord-1'), () => HttpResponse.json(orderDetails())),
    )

    const { router } = renderApp('/orders/new')

    await user.click(await screen.findByRole('button', { name: /place order/i }))
    expect(await screen.findByText('Choose a customer.')).toBeInTheDocument()
    expect(screen.getByText('Add at least one product.')).toBeInTheDocument()

    await user.click(await screen.findByRole('button', { name: /jordan rivera/i }))
    await user.click(await screen.findByRole('button', { name: /wireless mouse/i }))
    const quantity = screen.getByLabelText('Quantity of Wireless Mouse')
    await user.clear(quantity)
    await user.type(quantity, '3')
    await user.type(screen.getByLabelText('Notes'), 'Leave at reception')
    await user.click(screen.getByRole('button', { name: /place order/i }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/orders/ord-1'))
    expect(bodies).toEqual([{ customerId: 'cust-1', notes: 'Leave at reception', items: [{ productId: 'prod-1', quantity: 3 }] }])
  })

  it('shows insufficient stock from the API without leaving the form', async () => {
    const user = userEvent.setup()
    server.use(
      signedInAs('Manager'),
      http.get(api('/customers'), () => HttpResponse.json(page([customer()]))),
      http.get(api('/products'), () => HttpResponse.json(page([product({ stockQuantity: 2 })]))),
      http.post(api('/orders'), () => problem(409, "Insufficient stock for 'WM-100': requested 5, available 2.", { code: 'order.insufficient_stock' })),
    )

    const { router } = renderApp('/orders/new')
    await user.click(await screen.findByRole('button', { name: /jordan rivera/i }))
    await user.click(await screen.findByRole('button', { name: /wireless mouse/i }))
    const quantity = screen.getByLabelText('Quantity of Wireless Mouse')
    await user.clear(quantity)
    await user.type(quantity, '5')

    expect(screen.getByText(/more than the current stock/i)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /place order/i }))

    expect(await screen.findByText(/insufficient stock for 'WM-100'/i)).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/orders/new')
  })
})
