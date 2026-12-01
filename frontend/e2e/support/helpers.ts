import { expect, request, type APIRequestContext, type Page } from '@playwright/test'
import { apiUrl, e2e } from './e2e-config'

export type Role = 'Admin' | 'Manager' | 'Staff'

export interface Account {
  email: string
  password: string
}

export const admin: Account = { email: e2e.adminEmail, password: e2e.adminPassword }

/** A short unique tag so every run creates distinct, clearly fictional records. */
export const unique = () => `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`.toUpperCase()

/** Signs in through the real login form. */
export async function signIn(page: Page, account: Account) {
  await page.goto('/login')
  await page.getByLabel('Email').fill(account.email)
  await page.getByLabel('Password', { exact: true }).fill(account.password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  // The very first request of a run pays the API's cold start (JIT, EF model, first SQL connection).
  await expect(page).toHaveURL(/\/dashboard$/, { timeout: 30_000 })
}

export async function navEntries(page: Page) {
  const nav = page.getByRole('navigation', { name: 'Main navigation' })
  await expect(nav).toBeVisible()
  return (await nav.getByRole('link').allInnerTexts()).map((text) => text.trim()).filter(Boolean)
}

/** A direct API client (bypasses the UI), authenticated as the given account. */
export async function apiAs(account: Account): Promise<APIRequestContext> {
  const anonymous = await request.newContext({ baseURL: apiUrl, ignoreHTTPSErrors: true })
  const response = await anonymous.post('/api/v1/auth/login', { data: account })
  expect(response.status(), `login for ${account.email}`).toBe(200)
  const { accessToken } = (await response.json()) as { accessToken: string }
  await anonymous.dispose()

  return request.newContext({
    baseURL: apiUrl,
    ignoreHTTPSErrors: true,
    extraHTTPHeaders: { Authorization: `Bearer ${accessToken}` },
  })
}

/** Invites a user through the real admin API and completes the password setup, as a new hire would. */
export async function inviteUser(adminApi: APIRequestContext, role: Role): Promise<Account> {
  const email = `e2e-${role.toLowerCase()}-${unique().toLowerCase()}@adminflow.test`
  const created = await adminApi.post('/api/v1/users', {
    data: { firstName: 'E2E', lastName: role, email, roles: [role] },
  })
  expect(created.status()).toBe(201)
  const { passwordSetup } = (await created.json()) as { passwordSetup: { token: string } }

  const setup = await adminApi.post('/api/v1/auth/setup-password', {
    data: { email, token: passwordSetup.token, newPassword: e2e.invitedPassword, confirmNewPassword: e2e.invitedPassword },
  })
  expect(setup.status()).toBe(204)

  return { email, password: e2e.invitedPassword }
}

export interface Seeded {
  categoryId: string
  categoryName: string
  productId: string
  productName: string
  sku: string
  customerId: string
  customerName: string
}

/** Creates a category, a product with stock and a customer through the API. */
export async function seedCatalog(adminApi: APIRequestContext, price: number, stock: number): Promise<Seeded> {
  const tag = unique()
  const category = await adminApi.post('/api/v1/categories', { data: { name: `E2E Category ${tag}` } })
  expect(category.status()).toBe(201)
  const { id: categoryId, name: categoryName } = (await category.json()) as { id: string; name: string }

  const product = await adminApi.post('/api/v1/products', {
    data: { name: `E2E Product ${tag}`, sku: `E2E-${tag}`, price, categoryId, initialStock: stock },
  })
  expect(product.status()).toBe(201)
  const { id: productId, name: productName, sku } = (await product.json()) as { id: string; name: string; sku: string }

  const customer = await adminApi.post('/api/v1/customers', {
    data: { firstName: 'E2E', lastName: `Customer ${tag}`, email: `e2e-customer-${tag.toLowerCase()}@example.test` },
  })
  expect(customer.status()).toBe(201)
  const { id: customerId } = (await customer.json()) as { id: string }

  return { categoryId, categoryName, productId, productName, sku, customerId, customerName: `E2E Customer ${tag}` }
}

export async function stockOf(api: APIRequestContext, productId: string): Promise<number> {
  const response = await api.get(`/api/v1/products/${productId}`)
  expect(response.status()).toBe(200)
  return ((await response.json()) as { stockQuantity: number }).stockQuantity
}
