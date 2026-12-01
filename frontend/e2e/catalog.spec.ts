import { expect, test } from '@playwright/test'
import { admin, signIn, unique } from './support/helpers'

test.describe('Workflow 2: product management', () => {
  test('admin creates a category and a product, then edits the product', async ({ page }) => {
    const tag = unique()
    const categoryName = `E2E Category ${tag}`
    const productName = `E2E Product ${tag}`
    await signIn(page, admin)

    // Category
    await page.getByRole('navigation', { name: 'Main navigation' }).getByRole('link', { name: 'Categories' }).click()
    await page.getByRole('button', { name: 'New category' }).click()
    const categoryDialog = page.getByRole('dialog', { name: 'New category' })
    await categoryDialog.getByLabel('Name').fill(categoryName)
    await categoryDialog.getByRole('button', { name: 'Create category' }).click()
    await expect(page.getByRole('cell', { name: categoryName, exact: true })).toBeVisible()

    // Product
    await page.getByRole('navigation', { name: 'Main navigation' }).getByRole('link', { name: 'Products' }).click()
    await page.getByRole('button', { name: 'New product' }).click()
    const productDialog = page.getByRole('dialog', { name: 'New product' })
    await productDialog.getByLabel('Name').fill(productName)
    await productDialog.getByLabel('SKU').fill(`e2e-${tag}`)
    await productDialog.getByLabel('Category').selectOption({ label: categoryName })
    await productDialog.getByLabel('Price').fill('49.99')
    await productDialog.getByLabel('Opening stock').fill('12')
    await productDialog.getByRole('button', { name: 'Create product' }).click()
    await expect(productDialog).toBeHidden()

    await page.getByRole('searchbox', { name: /search products/i }).fill(tag)
    const row = page.getByRole('row').filter({ hasText: productName })
    await expect(row).toContainText(`E2E-${tag}`) // the server normalises SKUs to upper case
    await expect(row).toContainText('$49.99')
    await expect(row).toContainText('12')

    // Edit
    await page.getByRole('button', { name: `Actions for ${productName}` }).click()
    await page.getByRole('menuitem', { name: 'Edit' }).click()
    const editDialog = page.getByRole('dialog', { name: 'Edit product' })
    await editDialog.getByLabel('Name').fill(`${productName} v2`)
    await editDialog.getByLabel('Price').fill('54.50')
    await editDialog.getByRole('button', { name: 'Save changes' }).click()
    await expect(editDialog).toBeHidden()

    const updated = page.getByRole('row').filter({ hasText: `${productName} v2` })
    await expect(updated).toContainText('$54.50')
    await expect(updated).toContainText('12') // editing never changes stock
  })

  test('a duplicate SKU from the server is shown on the SKU field', async ({ page }) => {
    const tag = unique()
    await signIn(page, admin)
    await page.goto('/products')

    for (const attempt of [1, 2]) {
      await page.getByRole('button', { name: 'New product' }).click()
      const dialog = page.getByRole('dialog', { name: 'New product' })
      await dialog.getByLabel('Name').fill(`E2E Dup ${tag} ${attempt}`)
      await dialog.getByLabel('SKU').fill(`DUP-${tag}`)
      await dialog.getByLabel('Category').selectOption({ index: 1 })
      await dialog.getByLabel('Price').fill('1')
      await dialog.getByLabel('Opening stock').fill('0')
      await dialog.getByRole('button', { name: 'Create product' }).click()

      if (attempt === 1) {
        await expect(dialog).toBeHidden()
      } else {
        await expect(dialog.getByText('A product with this SKU already exists.')).toBeVisible()
        await expect(dialog.getByLabel('SKU')).toHaveAttribute('aria-invalid', 'true')
      }
    }
  })
})

test.describe('Workflow 3: customer management', () => {
  test('admin creates a customer and sees the saved details', async ({ page }) => {
    const tag = unique()
    await signIn(page, admin)
    await page.goto('/customers')

    await page.getByRole('button', { name: 'New customer' }).click()
    const dialog = page.getByRole('dialog', { name: 'New customer' })
    await dialog.getByLabel('First name').fill('E2E')
    await dialog.getByLabel('Last name').fill(`Customer ${tag}`)
    await dialog.getByLabel('Email').fill(`e2e-${tag.toLowerCase()}@example.test`)
    await dialog.getByLabel('Phone').fill('+1 555 0199')
    await dialog.getByLabel('City').fill('Springfield')
    await dialog.getByRole('button', { name: 'Create customer' }).click()

    // Creating a customer opens their details page.
    await expect(page).toHaveURL(/\/customers\/[0-9a-f-]{36}$/)
    await expect(page.getByRole('heading', { name: `E2E Customer ${tag}` })).toBeVisible()
    await expect(page.getByText(`e2e-${tag.toLowerCase()}@example.test`)).toBeVisible()
    await expect(page.getByText('+1 555 0199')).toBeVisible()
    await expect(page.getByText('Springfield')).toBeVisible()
    await expect(page.getByText('No orders yet')).toBeVisible()

    // And it is listed.
    await page.goto(`/customers?search=${tag}`)
    await expect(page.getByRole('link', { name: `E2E Customer ${tag}` })).toBeVisible()
  })
})
