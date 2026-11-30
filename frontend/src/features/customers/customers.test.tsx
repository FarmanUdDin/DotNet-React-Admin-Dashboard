import { describe, expect, it, vi } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { customer, orderSummary, page, signedInAs } from '@/test/fixtures'
import { renderApp } from '@/test/render'
import { api, problem, server } from '@/test/server'

describe('customers', () => {
  it('validates the customer form (email and phone formats)', async () => {
    const user = userEvent.setup()
    const creates = vi.fn()
    server.use(
      signedInAs('Manager'),
      http.get(api('/customers'), () => HttpResponse.json(page([customer()]))),
      http.post(api('/customers'), () => (creates(), HttpResponse.json(customer()))),
    )

    renderApp('/customers')
    await user.click(await screen.findByRole('button', { name: /new customer/i }))
    const dialog = await screen.findByRole('dialog', { name: /new customer/i })

    await user.type(within(dialog).getByLabelText('Email'), 'not-an-email')
    await user.type(within(dialog).getByLabelText('Phone'), 'call me')
    await user.click(within(dialog).getByRole('button', { name: /create customer/i }))

    expect(await within(dialog).findByText('Enter a first name.')).toBeInTheDocument()
    expect(within(dialog).getByText('Enter a valid email address.')).toBeInTheDocument()
    expect(within(dialog).getByText(/use digits, spaces/i)).toBeInTheDocument()
    expect(creates).not.toHaveBeenCalled()
  })

  it('lets staff view customers but hides management actions', async () => {
    const user = userEvent.setup()
    server.use(signedInAs('Staff'), http.get(api('/customers'), () => HttpResponse.json(page([customer()]))))

    renderApp('/customers')

    expect(await screen.findByText('Jordan Rivera')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /new customer/i })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Actions for Jordan Rivera' }))
    expect(screen.getByRole('menuitem', { name: /view details/i })).toBeInTheDocument()
    expect(screen.queryByRole('menuitem', { name: 'Edit' })).not.toBeInTheDocument()
  })

  it('shows details and order history, and deletes a customer without orders after confirmation', async () => {
    const user = userEvent.setup()
    const deletes = vi.fn()
    server.use(
      signedInAs('Admin'),
      http.get(api('/customers/cust-1'), () => HttpResponse.json(customer())),
      http.get(api('/customers/cust-1/orders'), () => HttpResponse.json(page([]))),
      http.delete(api('/customers/cust-1'), () => (deletes(), new HttpResponse(null, { status: 204 }))),
      http.get(api('/customers'), () => HttpResponse.json(page([]))),
    )

    const { router } = renderApp('/customers/cust-1')

    expect(await screen.findByRole('heading', { name: 'Jordan Rivera' })).toBeInTheDocument()
    expect(screen.getByText('+1 555 0101')).toBeInTheDocument()
    expect(await screen.findByText('No orders yet')).toBeInTheDocument()
    expect(screen.getByRole('navigation', { name: 'Breadcrumb' })).toHaveTextContent(/dashboard.*customers.*customer details/i)

    await user.click(screen.getByRole('button', { name: 'Delete' }))
    const dialog = await screen.findByRole('dialog', { name: /delete customer/i })
    expect(dialog).toHaveTextContent(/cannot be undone/i)
    await user.click(within(dialog).getByRole('button', { name: /delete permanently/i }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/customers'))
    expect(deletes).toHaveBeenCalledTimes(1)
  })

  it('does not offer deletion for customers with orders and lists their orders', async () => {
    server.use(
      signedInAs('Admin'),
      http.get(api('/customers/cust-1'), () => HttpResponse.json(customer({ orderCount: 2 }))),
      http.get(api('/customers/cust-1/orders'), () => HttpResponse.json(page([orderSummary(), orderSummary({ id: 'ord-2', orderNumber: 'ORD-20261130-BBBB2222', status: 'Delivered' })]))),
    )

    renderApp('/customers/cust-1')

    expect(await screen.findByText('ORD-20261130-BBBB2222')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Delete' })).not.toBeInTheDocument()
  })

  it('shows a not-found state for unknown customers', async () => {
    server.use(signedInAs('Admin'), http.get(api('/customers/missing'), () => problem(404, 'The customer was not found.')), http.get(api('/customers/missing/orders'), () => problem(404, 'Not found')))

    renderApp('/customers/missing')

    expect(await screen.findByText('Customer not found')).toBeInTheDocument()
  })
})
