import { defineConfig } from '@playwright/test'
import { apiUrl, e2e, webUrl } from './e2e/support/e2e-config'

/**
 * End-to-end suite: a real browser (the installed Microsoft Edge, so no browser download is needed)
 * against the real React app and the real API, which runs on its own port against the dedicated
 * AdminFlowDb_E2E database. Your development API (7083), dev server (5173) and AdminFlowDb are
 * never used. See docs/testing-and-quality-assurance.md.
 */
export default defineConfig({
  testDir: './e2e',
  // Runs after the web servers are up: warms the stack and checks the environment is healthy.
  globalSetup: './e2e/support/global-setup.ts',
  // The workflows share one database and build on each other's accounts; run them in order.
  fullyParallel: false,
  workers: 1,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  // Full-stack round trips (browser → Vite preview → API → SQL Server) on a developer machine.
  timeout: 90_000,
  expect: { timeout: 20_000 },
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'playwright-report' }]],
  outputDir: 'test-results',
  use: {
    baseURL: webUrl,
    channel: process.env.ADMINFLOW_E2E_BROWSER_CHANNEL ?? 'msedge',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  webServer: [
    {
      name: 'AdminFlow API (E2E)',
      command: 'node e2e/support/start-e2e-api.mjs',
      url: `${apiUrl}/health`,
      ignoreHTTPSErrors: true,
      reuseExistingServer: false,
      // Release build + database drop/migrate/seed + start; a cold build can take minutes.
      timeout: 420_000,
      stdout: 'pipe',
      stderr: 'pipe',
      env: {
        ASPNETCORE_URLS: apiUrl,
        ConnectionStrings__DefaultConnection: e2e.connectionString,
        Jwt__SigningKey: e2e.signingKey,
        AdminSeed__Email: e2e.adminEmail,
        AdminSeed__Password: e2e.adminPassword,
        AdminSeed__FirstName: 'E2E',
        AdminSeed__LastName: 'Administrator',
        Cors__AllowedOrigins__0: webUrl,
        RateLimiting__Login__PermitLimit: '500',
        RateLimiting__Refresh__PermitLimit: '500',
        // Keep the console readable: SQL statements are logged at Information level by EF Core.
        'Logging__LogLevel__Microsoft.EntityFrameworkCore': 'Warning',
      },
    },
    {
      // The production bundle, served by `vite preview` (which reuses the dev proxy settings), so the
      // suite tests what ships and never collides with a running `npm run dev`.
      name: 'AdminFlow web (E2E)',
      command: `node node_modules/vite/bin/vite.js build --logLevel warn && node --use-system-ca node_modules/vite/bin/vite.js preview --port ${e2e.webPort} --strictPort`,
      url: webUrl,
      reuseExistingServer: false,
      timeout: 180_000,
      env: { ADMINFLOW_API_PROXY_TARGET: apiUrl },
    },
  ],
})
