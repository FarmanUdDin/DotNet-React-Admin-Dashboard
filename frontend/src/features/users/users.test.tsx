import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { page, signedInAs, userDetails } from '@/test/fixtures'
import { renderApp } from '@/test/render'
import { api, makeUser, problem, server } from '@/test/server'

// The signed-in admin in these tests (makeAuthResponse) has this id.
const me = userDetails({ id: makeUser().id, firstName: 'Ada', lastName: 'Lovelace', email: 'ada@example.test', roles: ['Admin'] })

function usersHandlers() {
  return [signedInAs('Admin'), http.get(api('/users'), () => HttpResponse.json(page([me, userDetails()])))]
}

describe('user management', () => {
  it('lists users with roles and hides self-lockout actions on your own row', async () => {
    const user = userEvent.setup()
    server.use(...usersHandlers())

    renderApp('/users')

    expect(await screen.findByText('sam@example.test')).toBeInTheDocument()
    expect(screen.getByText('(you)')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Actions for Ada Lovelace' }))
    expect(screen.queryByRole('menuitem', { name: 'Deactivate' })).not.toBeInTheDocument()
    expect(screen.getByRole('menuitem', { name: 'Change roles' })).toBeInTheDocument()
  })

  it('creates a user without a password and shows a one-time invitation link', async () => {
    const user = userEvent.setup()
    const bodies: unknown[] = []
    server.use(
      ...usersHandlers(),
      http.post(api('/users'), async ({ request }) => {
        bodies.push(await request.json())
        return HttpResponse.json(
          { user: userDetails({ id: 'user-3', email: 'new@example.test', roles: ['Manager'] }), passwordSetup: { userId: 'user-3', email: 'new@example.test', token: 'CfDJ8+abc/123=', expiresAtUtc: '2026-12-03T10:00:00Z' } },
          { status: 201 },
        )
      }),
    )

    renderApp('/users')
    await user.click(await screen.findByRole('button', { name: /new user/i }))
    const dialog = await screen.findByRole('dialog', { name: /new user/i })
    expect(within(dialog).queryByLabelText(/password/i)).not.toBeInTheDocument()

    await user.type(within(dialog).getByLabelText('First name'), 'New')
    await user.type(within(dialog).getByLabelText('Last name'), 'Manager')
    await user.type(within(dialog).getByLabelText('Email'), 'new@example.test')
    await user.click(within(dialog).getByRole('checkbox', { name: /manager/i }))
    await user.click(within(dialog).getByRole('checkbox', { name: /staff/i }))
    await user.click(within(dialog).getByRole('button', { name: /create user/i }))

    const invitation = await screen.findByRole('dialog', { name: /share the invitation/i })
    const link = within(invitation).getByLabelText('Invitation link')
    expect((link as HTMLInputElement).value).toBe(`${window.location.origin}/setup-password?email=new%40example.test&token=CfDJ8%2Babc%2F123%3D`)
    expect(bodies).toEqual([{ firstName: 'New', lastName: 'Manager', email: 'new@example.test', roles: ['Manager'] }])
  })

  it('keeps your own Admin role locked and shows the API result for role changes', async () => {
    const user = userEvent.setup()
    const bodies: unknown[] = []
    server.use(
      ...usersHandlers(),
      http.put(api(`/users/${me.id}/roles`), async ({ request }) => {
        bodies.push(await request.json())
        return HttpResponse.json({ ...me, roles: ['Admin', 'Manager'] })
      }),
    )

    renderApp('/users')
    await user.click(await screen.findByRole('button', { name: 'Actions for Ada Lovelace' }))
    await user.click(screen.getByRole('menuitem', { name: 'Change roles' }))
    const dialog = await screen.findByRole('dialog', { name: /roles for ada lovelace/i })

    expect(within(dialog).getByRole('checkbox', { name: /admin/i })).toBeDisabled()
    await user.click(within(dialog).getByRole('checkbox', { name: /manager/i }))
    await user.click(within(dialog).getByRole('button', { name: /save roles/i }))

    await waitFor(() => expect(bodies).toEqual([{ roles: ['Manager', 'Admin'] }]))
  })

  it('shows the last-administrator protection message from the API', async () => {
    const user = userEvent.setup()
    const admin2 = userDetails({ id: 'user-9', firstName: 'Other', lastName: 'Admin', email: 'other@example.test', roles: ['Admin'] })
    server.use(
      signedInAs('Admin'),
      http.get(api('/users'), () => HttpResponse.json(page([me, admin2]))),
      http.patch(api('/users/user-9/status'), () =>
        problem(409, 'This change would leave the system without an active administrator.', { code: 'user.last_active_admin' }),
      ),
    )

    renderApp('/users')
    await user.click(await screen.findByRole('button', { name: 'Actions for Other Admin' }))
    await user.click(screen.getByRole('menuitem', { name: 'Deactivate' }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Deactivate' }))

    expect(await screen.findByText('The status was not changed')).toBeInTheDocument()
    expect(screen.getByText(/without an active administrator/i)).toBeInTheDocument()
  })

  it('shows 403 from the API as an error, not as a crash or a login loop', async () => {
    server.use(signedInAs('Admin'), http.get(api('/users'), () => problem(403, 'Forbidden')))

    const { router } = renderApp('/users')

    // The API's ProblemDetails title is shown in the list's error state.
    expect(await screen.findByText('Forbidden')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /try again/i })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/users')
  })
})

describe('invitation setup page', () => {
  it('prefills from the link and redeems the token with the setup-password contract', async () => {
    const user = userEvent.setup()
    const bodies: unknown[] = []
    server.use(
      http.post(api('/auth/setup-password'), async ({ request }) => {
        bodies.push(await request.json())
        return new HttpResponse(null, { status: 204 })
      }),
    )

    const { router } = renderApp('/setup-password?email=new%40example.test&token=CfDJ8%2Babc')

    expect(await screen.findByLabelText('Email')).toHaveValue('new@example.test')
    await user.type(screen.getByLabelText('New password'), 'weak')
    await user.click(screen.getByRole('button', { name: /set password/i }))
    expect(await screen.findByText('Use at least 8 characters.')).toBeInTheDocument()

    await user.clear(screen.getByLabelText('New password'))
    await user.type(screen.getByLabelText('New password'), 'Chosen-Pa55word!')
    await user.type(screen.getByLabelText('Confirm new password'), 'Chosen-Pa55word!')
    await user.click(screen.getByRole('button', { name: /set password/i }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/login'))
    expect(bodies).toEqual([{ email: 'new@example.test', token: 'CfDJ8+abc', newPassword: 'Chosen-Pa55word!', confirmNewPassword: 'Chosen-Pa55word!' }])
  })
})
