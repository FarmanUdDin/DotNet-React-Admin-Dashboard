import { randomBytes } from 'node:crypto'

/**
 * Settings for the isolated E2E environment. Nothing here is a real secret: the signing key and the
 * administrator password are generated per run (or taken from the environment) and only ever reach
 * the throwaway E2E API and its dedicated database.
 *
 * Generated values are stored in process.env so that the Playwright runner and its worker processes
 * (which inherit the environment) agree on them.
 */
function generated(name: string, create: () => string): string {
  process.env[name] ??= create()
  return process.env[name]
}

const sqlServer = process.env.ADMINFLOW_E2E_SQLSERVER ?? process.env.ADMINFLOW_TEST_SQLSERVER ?? '.'

export const e2e = {
  apiPort: Number(process.env.ADMINFLOW_E2E_API_PORT ?? 7183),
  webPort: Number(process.env.ADMINFLOW_E2E_WEB_PORT ?? 5174),
  connectionString:
    process.env.ADMINFLOW_E2E_CONNECTION_STRING ??
    `Server=${sqlServer};Database=AdminFlowDb_E2E;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True`,
  adminEmail: process.env.ADMINFLOW_E2E_ADMIN_EMAIL ?? 'e2e-admin@adminflow.test',
  adminPassword: generated('ADMINFLOW_E2E_ADMIN_PASSWORD', () => `E2e-${randomBytes(9).toString('base64url')}-9a!`),
  signingKey: generated('ADMINFLOW_E2E_SIGNING_KEY', () => randomBytes(48).toString('base64')),
  /** Password given to the Manager and Staff accounts the suite invites. */
  invitedPassword: generated('ADMINFLOW_E2E_INVITED_PASSWORD', () => `Inv-${randomBytes(9).toString('base64url')}-7b!`),
}

export const apiUrl = `https://localhost:${e2e.apiPort}`
export const webUrl = `http://localhost:${e2e.webPort}`
