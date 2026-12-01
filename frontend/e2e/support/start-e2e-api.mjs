// Starts an isolated AdminFlow API for the Playwright suite (used by playwright.config.ts → webServer).
//
//  1. Refuses to run unless the database name ends with "_E2E" (never AdminFlowDb or anything else).
//  2. Builds the API in Release (the Debug output may be locked by an IDE session).
//  3. Drops and re-creates that dedicated E2E database from the real EF Core migrations, so each run
//     starts from a known state.
//  4. Seeds the roles and an E2E administrator with a password generated for this run.
//  5. Runs the API on its own port with ASPNETCORE_ENVIRONMENT=E2E (no user secrets are loaded).
//
// All configuration arrives through environment variables set by playwright.config.ts.
import { spawn, spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import path from 'node:path'

const backend = path.resolve(fileURLToPath(new URL('.', import.meta.url)), '../../../backend')
const apiProject = path.join(backend, 'src', 'AdminFlow.API')
const infrastructureProject = path.join(backend, 'src', 'AdminFlow.Infrastructure')

const connectionString = process.env.ConnectionStrings__DefaultConnection ?? ''
const database = /(?:^|;)\s*(?:Database|Initial Catalog)\s*=\s*([^;]+)/i.exec(connectionString)?.[1]?.trim()

if (!database || !/_E2E$/i.test(database)) {
  console.error(`[e2e] Refusing to start: the E2E database name must end with "_E2E" (got "${database ?? 'none'}").`)
  process.exit(1)
}

for (const name of ['Jwt__SigningKey', 'AdminSeed__Email', 'AdminSeed__Password', 'ASPNETCORE_URLS']) {
  if (!process.env[name]) {
    console.error(`[e2e] Missing ${name}; start the suite with "npm run test:e2e".`)
    process.exit(1)
  }
}

const env = { ...process.env, ASPNETCORE_ENVIRONMENT: 'E2E', DOTNET_ENVIRONMENT: 'E2E' }

function run(label, command, args) {
  console.log(`[e2e] ${label}`)
  const result = spawnSync(command, args, { cwd: backend, env, stdio: 'inherit', shell: false })
  if (result.status !== 0) {
    console.error(`[e2e] ${label} failed (exit code ${result.status ?? 'none'}).`)
    process.exit(result.status ?? 1)
  }
}

const ef = ['--project', infrastructureProject, '--startup-project', apiProject, '--configuration', 'Release', '--no-build']

run('Building the API (Release)…', 'dotnet', ['build', apiProject, '--configuration', 'Release', '--nologo', '-v', 'q'])
run(`Dropping the dedicated E2E database ${database}…`, 'dotnet', ['ef', 'database', 'drop', '--force', ...ef])
run(`Applying migrations to ${database}…`, 'dotnet', ['ef', 'database', 'update', ...ef])
run('Seeding roles and the E2E administrator…', 'dotnet', ['run', '--project', apiProject, '--configuration', 'Release', '--no-build', '--no-launch-profile', '--', '--seed'])

console.log(`[e2e] Starting the API on ${process.env.ASPNETCORE_URLS}…`)
const api = spawn('dotnet', ['run', '--project', apiProject, '--configuration', 'Release', '--no-build', '--no-launch-profile'], {
  cwd: backend,
  env,
  stdio: 'inherit',
})

const stop = () => api.kill()
process.on('SIGINT', stop)
process.on('SIGTERM', stop)
process.on('exit', stop)
api.on('exit', (code) => process.exit(code ?? 0))
