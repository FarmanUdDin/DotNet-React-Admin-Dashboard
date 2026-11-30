import { describe, expect, it, vi } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { tokenStore } from '@/services/auth/token-store'
import { api, makeAuthResponse, problem, server } from '@/test/server'
import { renderApp } from '@/test/render'

/** Minimal dashboard data so the protected landing page renders. */
function dashboardHandlers() {
  return [
    http.get(api('/dashboard/summary'), () =>
      HttpResponse.json({ totalRevenue: 0, totalOrders: 0, pendingOrders: 0, completedOrders: 0, cancelledOrders: 0, totalCustomers: 0, activeCustomers: 0, totalProducts: 0, activeProducts: 0 }),
    ),
    http.get(api('/dashboard/sales-overview'), () => HttpResponse.json({ from: '2026-01-01', to: '2026-01-30', groupBy: 'Day', totalRevenue: 0, totalOrders: 0, periods: [] })),
    http.get(api('/dashboard/recent-orders'), () => HttpResponse.json([])),
    http.get(api('/dashboard/top-products'), () => HttpResponse.json([])),
  ]
}

describe('session restore and route protection', () => {
  it('restores the session from the refresh cookie before rendering protected pages', async () => {
    const refreshCalls = vi.fn()
    server.use(
      ...dashboardHandlers(),
      http.post(api('/auth/refresh'), () => {
        refreshCalls()
        return HttpResponse.json(makeAuthResponse(['Manager'], 'restored'))
      }),
    )

    renderApp('/dashboard')

    expect(screen.getByText(/restoring your session/i)).toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: /welcome back, ada/i })).toBeInTheDocument()
    expect(tokenStore.get()).toBe('restored')
    expect(refreshCalls).toHaveBeenCalledTimes(1)
  })

  it('redirects anonymous users to /login and returns them to the requested page after signing in', async () => {
    const user = userEvent.setup()
    server.use(
      http.post(api('/auth/login'), async ({ request }) => {
        const body = (await request.json()) as Record<string, unknown>
        // Exactly the LoginRequest contract: email and password, nothing else.
        expect(Object.keys(body).sort()).toEqual(['email', 'password'])
        return HttpResponse.json(makeAuthResponse(['Admin']))
      }),
      http.get(api('/customers'), () => HttpResponse.json({ items: [], page: 1, pageSize: 10, totalCount: 0, totalPages: 0, hasPreviousPage: false, hasNextPage: false })),
    )

    const { router } = renderApp('/customers?search=acme')

    expect(await screen.findByRole('heading', { name: /sign in/i })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/login')

    await user.type(screen.getByLabelText(/email/i), 'ada@example.test')
    await user.type(screen.getByLabelText(/^password$/i), 'Correct-Pa55!')
    await user.click(screen.getByRole('button', { name: /sign in/i }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/customers'))
    expect(router.state.location.search).toBe('?search=acme')
  })

  it('sends signed-in users away from /login', async () => {
    server.use(...dashboardHandlers(), http.post(api('/auth/refresh'), () => HttpResponse.json(makeAuthResponse(['Staff']))))

    const { router } = renderApp('/login')

    await waitFor(() => expect(router.state.location.pathname).toBe('/dashboard'))
  })

  it('shows an access-denied page when the role lacks permission', async () => {
    server.use(http.post(api('/auth/refresh'), () => HttpResponse.json(makeAuthResponse(['Staff']))))

    renderApp('/users')

    expect(await screen.findByRole('heading', { name: /access denied/i })).toBeInTheDocument()
  })

  it('shows a not-found page for unknown routes', async () => {
    server.use(http.post(api('/auth/refresh'), () => HttpResponse.json(makeAuthResponse(['Staff']))))

    renderApp('/no-such-page')

    expect(await screen.findByRole('heading', { name: /page not found/i })).toBeInTheDocument()
  })
})

describe('role-based navigation', () => {
  const navLinks = async () => {
    const nav = await screen.findByRole('navigation', { name: /main navigation/i })
    return within(nav)
      .getAllByRole('link')
      .map((link) => link.textContent)
  }

  it.each([
    ['Admin', ['Dashboard', 'Users', 'Products', 'Categories', 'Customers', 'Orders', 'Profile']],
    ['Manager', ['Dashboard', 'Products', 'Categories', 'Customers', 'Orders', 'Profile']],
    ['Staff', ['Dashboard', 'Customers', 'Orders', 'Profile']],
  ] as const)('%s sees only the permitted sections', async (role, expected) => {
    server.use(...dashboardHandlers(), http.post(api('/auth/refresh'), () => HttpResponse.json(makeAuthResponse([role]))))

    renderApp('/dashboard')

    expect(await navLinks()).toEqual(expected)
  })

  it('shows Reports as a disabled, upcoming entry for admins only', async () => {
    server.use(...dashboardHandlers(), http.post(api('/auth/refresh'), () => HttpResponse.json(makeAuthResponse(['Admin']))))

    renderApp('/dashboard')

    const nav = await screen.findByRole('navigation', { name: /main navigation/i })
    expect(within(nav).getByText('Reports').closest('[aria-disabled="true"]')).not.toBeNull()
  })
})

describe('logout', () => {
  it('calls the API, clears the token and cached data, and returns to /login', async () => {
    const user = userEvent.setup()
    const logoutCalls = vi.fn()
    server.use(
      ...dashboardHandlers(),
      http.post(api('/auth/refresh'), () => HttpResponse.json(makeAuthResponse(['Admin']))),
      http.post(api('/auth/logout'), ({ request }) => {
        logoutCalls(request.headers.get('X-Requested-With'))
        return new HttpResponse(null, { status: 204 })
      }),
    )

    const { router, queryClient } = renderApp('/dashboard')
    await screen.findByRole('heading', { name: /welcome back/i })
    expect(queryClient.getQueryCache().getAll().length).toBeGreaterThan(0)

    await user.click(within(screen.getByRole('navigation', { name: /main navigation/i }).parentElement!).getByRole('button', { name: /sign out/i }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/login'))
    expect(logoutCalls).toHaveBeenCalledWith('XMLHttpRequest')
    expect(tokenStore.get()).toBeNull()
    expect(queryClient.getQueryCache().getAll()).toHaveLength(0)
    expect(await screen.findByText(/signed out/i)).toBeInTheDocument()
  })

  it('still signs out locally but warns when the server cannot be reached', async () => {
    const user = userEvent.setup()
    server.use(
      ...dashboardHandlers(),
      http.post(api('/auth/refresh'), () => HttpResponse.json(makeAuthResponse(['Admin']))),
      http.post(api('/auth/logout'), () => HttpResponse.error()),
    )

    const { router } = renderApp('/dashboard')
    await screen.findByRole('heading', { name: /welcome back/i })

    await user.click(within(screen.getByRole('navigation', { name: /main navigation/i }).parentElement!).getByRole('button', { name: /sign out/i }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/login'))
    expect(tokenStore.get()).toBeNull()
    expect(await screen.findByText(/signed out on this device only/i)).toBeInTheDocument()
  })
})

describe('change password', () => {
  async function fillAndSubmit(user: ReturnType<typeof userEvent.setup>, current: string) {
    await user.type(await screen.findByLabelText('Current password'), current)
    await user.type(screen.getByLabelText('New password'), 'Brand-New-Pa55!')
    await user.type(screen.getByLabelText('Confirm new password'), 'Brand-New-Pa55!')
    await user.click(screen.getByRole('button', { name: /change password/i }))
  }

  function profileHandlers() {
    return [
      http.post(api('/auth/refresh'), () => HttpResponse.json(makeAuthResponse(['Staff']))),
      http.get(api('/auth/me'), () => HttpResponse.json(makeAuthResponse(['Staff']).user)),
    ]
  }

  it('maps the server field error to the current-password field', async () => {
    const user = userEvent.setup()
    server.use(
      http.post(api('/auth/change-password'), () =>
        problem(400, 'The current password is incorrect.', {
          code: 'auth.incorrect_password',
          errors: { CurrentPassword: ['The current password is incorrect.'] },
        }),
      ),
      ...profileHandlers(),
    )

    renderApp('/profile')
    await fillAndSubmit(user, 'Wrong-Pa55!')

    expect(await screen.findByLabelText('Current password')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('The current password is incorrect.')).toBeInTheDocument()
  })

  it('ends the local session after success and explains why on the login page', async () => {
    const user = userEvent.setup()
    const body = vi.fn()
    server.use(
      http.post(api('/auth/change-password'), async ({ request }) => {
        body(await request.json())
        return new HttpResponse(null, { status: 204 })
      }),
      ...profileHandlers(),
    )

    const { router } = renderApp('/profile')
    await fillAndSubmit(user, 'Old-Pa55word!')

    expect(await screen.findByText(/your password was changed/i)).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/login')
    expect((router.state.location.state as { from?: string } | null)?.from).toBe('/profile')
    expect(tokenStore.get()).toBeNull()
    expect(body).toHaveBeenCalledWith({ currentPassword: 'Old-Pa55word!', newPassword: 'Brand-New-Pa55!', confirmNewPassword: 'Brand-New-Pa55!' })
  })
})

describe('login form', () => {
  it('validates input on the client before calling the API', async () => {
    const user = userEvent.setup()
    const loginCalls = vi.fn()
    server.use(
      http.post(api('/auth/login'), () => {
        loginCalls()
        return HttpResponse.json(makeAuthResponse())
      }),
    )

    renderApp('/login')
    await user.click(await screen.findByRole('button', { name: /sign in/i }))

    expect(await screen.findByText('Enter your email address.')).toBeInTheDocument()
    expect(screen.getByText('Enter your password.')).toBeInTheDocument()

    await user.type(screen.getByLabelText(/email/i), 'not-an-email')
    await user.click(screen.getByRole('button', { name: /sign in/i }))
    expect(await screen.findByText('Enter a valid email address.')).toBeInTheDocument()
    expect(loginCalls).not.toHaveBeenCalled()
  })

  it('shows the server message for rejected credentials and allows another attempt', async () => {
    const user = userEvent.setup()
    server.use(
      http.post(api('/auth/login'), () =>
        problem(401, 'The email or password is incorrect, or the account is temporarily locked.', { code: 'auth.invalid_credentials' }),
      ),
    )

    renderApp('/login')
    await user.type(await screen.findByLabelText(/email/i), 'ada@example.test')
    await user.type(screen.getByLabelText(/^password$/i), 'Wrong-Pa55!')
    await user.click(screen.getByRole('button', { name: /sign in/i }))

    expect(await screen.findByRole('alert')).toHaveTextContent(/email or password is incorrect/i)
    expect(screen.getByRole('button', { name: /sign in/i })).toBeEnabled()
    expect(tokenStore.get()).toBeNull()
  })

  it('disables the button while signing in to prevent duplicate submissions', async () => {
    const user = userEvent.setup()
    let release: () => void = () => undefined
    server.use(
      http.post(api('/auth/login'), async () => {
        await new Promise<void>((resolve) => {
          release = resolve
        })
        return problem(401, 'Invalid')
      }),
    )

    renderApp('/login')
    await user.type(await screen.findByLabelText(/email/i), 'ada@example.test')
    await user.type(screen.getByLabelText(/^password$/i), 'Whatever-1!')
    await user.click(screen.getByRole('button', { name: /sign in/i }))

    expect(await screen.findByRole('button', { name: /signing in/i })).toBeDisabled()
    release()
    await waitFor(() => expect(screen.getByRole('button', { name: /sign in/i })).toBeEnabled())
  })

  it('toggles password visibility accessibly', async () => {
    const user = userEvent.setup()
    renderApp('/login')

    const password = await screen.findByLabelText(/^password$/i)
    expect(password).toHaveAttribute('type', 'password')
    await user.click(screen.getByRole('button', { name: /show password/i }))
    expect(password).toHaveAttribute('type', 'text')
    expect(screen.getByRole('button', { name: /hide password/i })).toHaveAttribute('aria-pressed', 'true')
  })
})
