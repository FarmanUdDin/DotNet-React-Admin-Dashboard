import { expect, test } from '@playwright/test'
import { admin, navEntries, signIn } from './support/helpers'

test.describe('Workflow 1: admin sign-in', () => {
  test('admin signs in, reaches the dashboard and sees the full navigation', async ({ page }) => {
    await signIn(page, admin)

    await expect(page.getByRole('heading', { name: /welcome back/i })).toBeVisible()
    await expect(page.getByText('Total revenue')).toBeVisible()
    expect(await navEntries(page)).toEqual(['Dashboard', 'Users', 'Products', 'Categories', 'Customers', 'Orders', 'Profile'])
    // Reports has no API yet: it is listed for admins as a disabled "Soon" entry, not a link.
    await expect(page.getByRole('navigation', { name: 'Main navigation' }).getByText('Reports')).toBeVisible()
  })

  test('wrong credentials are rejected without signing in', async ({ page }) => {
    await page.goto('/login')
    await page.getByLabel('Email').fill(admin.email)
    await page.getByLabel('Password', { exact: true }).fill('Not-The-Password-1!')
    await page.getByRole('button', { name: 'Sign in' }).click()

    // One generic message: it never reveals whether the email exists.
    await expect(page.getByRole('alert')).toContainText(/email or password is incorrect/i, { timeout: 30_000 })
    await expect(page).toHaveURL(/\/login$/)
  })

  test('the refresh token is an HttpOnly cookie, invisible to page scripts', async ({ page, context }) => {
    await signIn(page, admin)

    const cookies = await context.cookies()
    const refresh = cookies.find((cookie) => cookie.name === '__Secure-AdminFlow-RefreshToken')
    expect(refresh?.httpOnly).toBe(true)
    expect(refresh?.sameSite).toBe('Strict')
    expect(await page.evaluate(() => document.cookie)).not.toContain('RefreshToken')

    // The access token is kept in memory only.
    const stored = await page.evaluate(() =>
      [localStorage, sessionStorage].flatMap((storage) => Object.keys(storage).map((key) => `${key}=${storage.getItem(key) ?? ''}`)).join('\n'),
    )
    expect(stored).not.toMatch(/eyJ[\w-]+\.[\w-]+\./)
  })
})

test.describe('Workflow 6: logout', () => {
  test('signing out clears the session and protected routes redirect to login', async ({ page }) => {
    await signIn(page, admin)

    await page.getByRole('button', { name: 'Sign out' }).click()
    await expect(page).toHaveURL(/\/login/)

    await page.goto('/orders')
    await expect(page).toHaveURL(/\/login/)
    await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible()

    // A reload cannot restore the session: the refresh cookie was revoked and cleared.
    await page.reload()
    await expect(page).toHaveURL(/\/login/)
  })

  test('a session survives a full page reload until sign-out', async ({ page }) => {
    await signIn(page, admin)
    await page.goto('/customers')
    await page.reload()

    await expect(page.getByRole('heading', { name: 'Customers', level: 1 })).toBeVisible()
  })
})
