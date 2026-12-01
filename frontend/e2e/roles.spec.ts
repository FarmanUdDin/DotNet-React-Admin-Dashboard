import { expect, test } from '@playwright/test'
import { admin, apiAs, inviteUser, navEntries, seedCatalog, signIn, type Account } from './support/helpers'

test.describe('Workflow 5: role restrictions', () => {
  let manager: Account
  let staff: Account

  test.beforeAll(async () => {
    const adminApi = await apiAs(admin)
    manager = await inviteUser(adminApi, 'Manager')
    staff = await inviteUser(adminApi, 'Staff')
    await adminApi.dispose()
  })

  test('a manager has no admin navigation and the API refuses admin actions with 403', async ({ page }) => {
    await signIn(page, manager)

    expect(await navEntries(page)).toEqual(['Dashboard', 'Products', 'Categories', 'Customers', 'Orders', 'Profile'])

    await page.goto('/users')
    await expect(page.getByRole('heading', { name: /access denied/i })).toBeVisible()

    // Directly against the API, bypassing the UI.
    const managerApi = await apiAs(manager)
    expect((await managerApi.get('/api/v1/users')).status()).toBe(403)
    const escalate = await managerApi.post('/api/v1/users', {
      data: { firstName: 'Sneaky', lastName: 'Admin', email: 'sneaky@adminflow.test', roles: ['Admin'] },
    })
    expect(escalate.status()).toBe(403)
    await managerApi.dispose()
  })

  test('staff see only their screens, cannot cancel orders and cannot manage the catalog', async ({ page }) => {
    const adminApi = await apiAs(admin)
    const seeded = await seedCatalog(adminApi, 10, 5)
    const order = await adminApi.post('/api/v1/orders', {
      data: { customerId: seeded.customerId, items: [{ productId: seeded.productId, quantity: 1 }] },
    })
    const { id: orderId } = (await order.json()) as { id: string }
    await adminApi.dispose()

    await signIn(page, staff)
    expect(await navEntries(page)).toEqual(['Dashboard', 'Customers', 'Orders', 'Profile'])

    await page.goto('/products')
    await expect(page.getByRole('heading', { name: /access denied/i })).toBeVisible()

    await page.goto(`/orders/${orderId}`)
    await expect(page.getByRole('button', { name: 'Confirm order' })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Cancel order' })).toHaveCount(0)

    const staffApi = await apiAs(staff)
    expect((await staffApi.patch(`/api/v1/orders/${orderId}/status`, { data: { status: 'Cancelled' } })).status()).toBe(403)
    expect((await staffApi.post('/api/v1/categories', { data: { name: 'Staff cannot' } })).status()).toBe(403)
    expect((await staffApi.get('/api/v1/products')).status()).toBe(200) // read access for the order form
    await staffApi.dispose()
  })
})
