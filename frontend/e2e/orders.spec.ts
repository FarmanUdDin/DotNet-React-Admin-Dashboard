import { expect, test } from '@playwright/test'
import { admin, apiAs, seedCatalog, signIn, stockOf } from './support/helpers'

test.describe('Workflow 4: order workflow', () => {
  test('an order is priced by the server, reserves stock and moves through permitted statuses', async ({ page }) => {
    const adminApi = await apiAs(admin)
    const seeded = await seedCatalog(adminApi, 19.99, 10)
    await signIn(page, admin)

    // Create the order through the UI.
    await page.goto(`/orders/new?customerId=${seeded.customerId}`)
    await expect(page.getByText(seeded.customerName)).toBeVisible()
    await page.getByRole('searchbox', { name: /search products/i }).fill(seeded.sku)
    await page.getByRole('button', { name: new RegExp(seeded.productName) }).click()
    await page.getByLabel(`Quantity of ${seeded.productName}`).fill('3')
    await page.getByRole('button', { name: 'Place order' }).click()

    // 3 x 19.99 = 59.97; tax 10 % = 6.00 (5.997 rounded); total 65.97 — all from the server.
    await expect(page).toHaveURL(/\/orders\/[0-9a-f-]{36}$/)
    const totals = page.locator('dl').filter({ hasText: 'Subtotal' })
    await expect(totals).toContainText('$59.97')
    await expect(totals).toContainText('$6.00')
    await expect(totals).toContainText('$65.97')
    await expect(page.getByText('Pending', { exact: true }).first()).toBeVisible()
    expect(await stockOf(adminApi, seeded.productId)).toBe(7)

    // Pending → Confirmed (with confirmation) → Processing.
    await page.getByRole('button', { name: 'Confirm order' }).click()
    await page.getByRole('dialog').getByRole('button', { name: 'Confirm order' }).click()
    await expect(page.getByRole('button', { name: 'Start processing' })).toBeVisible()
    await page.getByRole('button', { name: 'Start processing' }).click()
    await page.getByRole('dialog').getByRole('button', { name: 'Start processing' }).click()
    await expect(page.getByRole('button', { name: 'Mark shipped' })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Confirm order' })).toHaveCount(0)

    // Cancelling returns the stock.
    await page.getByRole('button', { name: 'Cancel order' }).click()
    await page.getByRole('dialog').getByRole('button', { name: 'Cancel order' }).click()
    await expect(page.getByText(/can no longer change/i)).toBeVisible()
    expect(await stockOf(adminApi, seeded.productId)).toBe(10)

    await adminApi.dispose()
  })

  test('the server rejects an order larger than the available stock', async ({ page }) => {
    const adminApi = await apiAs(admin)
    const seeded = await seedCatalog(adminApi, 5, 2)
    await signIn(page, admin)

    await page.goto(`/orders/new?customerId=${seeded.customerId}`)
    await page.getByRole('searchbox', { name: /search products/i }).fill(seeded.sku)
    await page.getByRole('button', { name: new RegExp(seeded.productName) }).click()
    await page.getByLabel(`Quantity of ${seeded.productName}`).fill('5')
    await page.getByRole('button', { name: 'Place order' }).click()

    await expect(page.getByText(/insufficient stock/i)).toBeVisible()
    await expect(page).toHaveURL(/\/orders\/new/)
    expect(await stockOf(adminApi, seeded.productId)).toBe(2)

    await adminApi.dispose()
  })
})
