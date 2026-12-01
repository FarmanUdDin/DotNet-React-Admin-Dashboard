import { request } from '@playwright/test'
import { apiUrl, e2e, webUrl } from './e2e-config'

/**
 * Runs once after both web servers are up and before the first test. It pays the stack's cold
 * start (first JIT, EF Core model, first SQL connection, first proxied TLS handshake) outside the
 * tests, and fails fast with a clear message if the E2E environment is not healthy.
 */
export default async function globalSetup() {
  const deadline = Date.now() + 180_000

  // Through the same path the browser uses (Vite preview proxy → API), then straight to the API.
  for (const baseURL of [webUrl, apiUrl]) {
    const context = await request.newContext({ baseURL, ignoreHTTPSErrors: true, timeout: 120_000 })
    try {
      for (;;) {
        try {
          const login = await context.post('/api/v1/auth/login', { data: { email: e2e.adminEmail, password: e2e.adminPassword } })
          if (login.status() !== 200) {
            throw new Error(`login returned ${login.status()}: ${await login.text()}`)
          }

          const { accessToken } = (await login.json()) as { accessToken: string }
          const summary = await context.get('/api/v1/dashboard/summary', { headers: { Authorization: `Bearer ${accessToken}` } })
          if (summary.status() !== 200) {
            throw new Error(`dashboard summary returned ${summary.status()}`)
          }
          break
        } catch (error) {
          if (Date.now() > deadline) {
            const reason = error instanceof Error ? error.message : String(error)
            throw new Error(`The E2E environment did not become ready via ${baseURL}: ${reason}`, { cause: error })
          }
          await new Promise((resolve) => setTimeout(resolve, 2_000))
        }
      }
    } finally {
      await context.dispose()
    }
  }
}
