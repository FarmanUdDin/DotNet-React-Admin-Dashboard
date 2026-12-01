# AdminFlow — Testing and Quality Assurance (Milestone 7)

This document describes how AdminFlow is tested, how to run every suite, how the test databases are
isolated, and what the security review found. All numbers below come from actual runs on
2026-11-30/12-01. Re-run the commands to refresh them.

## 1. Test pyramid at a glance

| Suite | Tooling | Tests | What it runs against |
|---|---|---|---|
| `AdminFlow.Domain.Tests` | xUnit | 101 | Entities in memory: business rules, money calculations |
| `AdminFlow.Application.Tests` | xUnit | 109 | Request DTO validation, paging and sort whitelists, money validation, result types |
| `AdminFlow.Infrastructure.Tests` | xUnit + SQLite | 64 | EF Core model, constraints, auditing, refresh-token service, identity seeding |
| `AdminFlow.API.Tests` | xUnit + `WebApplicationFactory` | 315 | The real HTTP pipeline. Most tests use SQLite in memory; 15 tests use **real SQL Server** |
| Frontend unit and component | Vitest + Testing Library + MSW | 88 | React components, pages, hooks and the API client with mocked HTTP |
| End-to-end | Playwright (installed Microsoft Edge) | 12 | Real browser → production frontend build → real API → dedicated SQL Server database |

**Backend total: 589 tests.** No test is skipped when SQL Server is reachable.

## 2. Project structure

```
backend/
├── coverage.runsettings                 # coverage settings (Microsoft Code Coverage, Cobertura)
├── dotnet-tools.json                    # local tool: ReportGenerator
└── tests/
    ├── AdminFlow.Domain.Tests/          # Entities/, Enums/ (incl. FinancialCalculationTests)
    ├── AdminFlow.Application.Tests/     # Common/ (paging, money, results), Features/ (request validation)
    ├── AdminFlow.Infrastructure.Tests/  # Authentication/, Persistence/, Seed/
    └── AdminFlow.API.Tests/
        ├── Authentication/  Authorization/  Business/  Platform/
        ├── Security/        # input hardening, privilege escalation, error leakage, log secrecy, aborted requests
        ├── SqlServer/       # real SQL Server: business flows and concurrency
        └── Support/         # factories, API helpers, test-only probe controllers
frontend/
├── src/**/*.test.tsx                    # Vitest suites next to the features they test
├── src/test/                            # MSW server, render helpers, test-only fixtures
├── e2e/                                 # Playwright specs
│   └── support/                         # E2E config, helpers, API start script, warm-up
├── playwright.config.ts
└── .env.test.example                    # every test variable, placeholders only
```

## 3. Tools

| Area | Tool | Notes |
|---|---|---|
| Backend tests | xUnit 2.9, `Microsoft.AspNetCore.Mvc.Testing` 10.0.15 | Standard xUnit assertions. No mocking library is needed: services run against a real (SQLite or SQL Server) database, and only time is substituted (`TestClock`) |
| Databases | SQLite in memory (fast tests), SQL Server (real-provider tests) | EF Core InMemory is **not** used |
| Backend coverage | Microsoft Code Coverage (ships with `Microsoft.NET.Test.Sdk`) + ReportGenerator 5.6.1 | Coverlet cannot instrument `AdminFlow.Infrastructure` (it references the ASP.NET Core shared framework), so it is not used for reports |
| Frontend tests | Vitest 5.1, Testing Library, user-event, MSW 3 | Unhandled requests fail the test |
| Frontend coverage | `@vitest/coverage-v8` 5.1.2 | |
| E2E | `@playwright/test` 1.65.1 | Uses the installed Microsoft Edge (`channel: 'msedge'`); no browser download |

## 4. Configuring SQL Server for tests

The backend integration tests and the E2E suite never touch `AdminFlowDb`.

### Backend integration tests (`dotnet test`)

Each SQL Server test class creates its own database named `AdminFlowDb_Tests_<random>`, applies the
real EF Core migrations, and drops it afterwards. Only databases with that prefix are ever dropped, and
the test code refuses to connect to any other database name.

The server is found in this order:

1. `ADMINFLOW_TEST_CONNECTION_STRING`: a full connection string (server, authentication, encryption).
   **Its database name is ignored**; the per-class test database is always used instead.
2. `ADMINFLOW_TEST_SQLSERVER`: a server name, with Windows authentication.
3. `.\SQLEXPRESS`, then the default instance `.`.

If none is reachable, the 15 SQL Server tests are reported as **skipped**, never as passed:

```powershell
$env:ADMINFLOW_TEST_SQLSERVER = '.\SQLEXPRESS'
```

The SQL login needs permission to create and drop databases (`dbcreator`), which a local
administrator has on SQL Server Express by default.

### E2E database

The E2E suite uses one dedicated database, `AdminFlowDb_E2E` by default. The start script **refuses to
run unless the database name ends with `_E2E`**. On every run it drops and re-creates that database from
the migrations, so runs are repeatable and start from a known state. Override the server or the
connection string with `ADMINFLOW_E2E_SQLSERVER` or `ADMINFLOW_E2E_CONNECTION_STRING` (see
`frontend/.env.test.example`).

## 5. Running the backend tests

From `backend/`:

```powershell
dotnet restore AdminFlow.sln
```

```powershell
dotnet build AdminFlow.sln --configuration Release
```

```powershell
dotnet test AdminFlow.sln --configuration Release
```

Run only one area:

```powershell
dotnet test AdminFlow.sln -c Release --filter "FullyQualifiedName~AdminFlow.API.Tests.Security"
```

```powershell
dotnet test AdminFlow.sln -c Release --filter "FullyQualifiedName~AdminFlow.API.Tests.SqlServer"
```

Release is used because a Debug build can be locked by a running Visual Studio debugging session.

## 6. Running the frontend tests

From `frontend/`:

```powershell
npm install
```

```powershell
npm run lint
```

```powershell
npm run type-check
```

```powershell
npm test
```

```powershell
npm run build
```

## 7. Running the E2E tests

Requirements:
- SQL Server with Windows authentication (or a connection string, see above).
- The ASP.NET Core development certificate trusted (`dotnet dev-certs https --trust`).
- Microsoft Edge installed, or set `ADMINFLOW_E2E_BROWSER_CHANNEL=chrome`.
- The EF Core CLI (`dotnet tool update --global dotnet-ef --version 10.0.15`).

From `frontend/`:

```powershell
npm run test:e2e
```

```powershell
npm run test:e2e:report
```

What `npm run test:e2e` does:

1. **Starts an isolated API** (`e2e/support/start-e2e-api.mjs`):
   - builds the API in Release;
   - drops and migrates `AdminFlowDb_E2E`;
   - seeds roles and an E2E administrator;
   - runs on `https://localhost:7183` with `ASPNETCORE_ENVIRONMENT=E2E`, so no user secrets are
     loaded.
2. **Builds the production frontend** and serves it with `vite preview` on `http://localhost:5174`.
   It uses the same same-origin `/api` proxy as development, pointed at the E2E API.
3. **Warms up the stack** (`e2e/support/global-setup.ts`): one real sign-in and one data request, so the
   first test does not pay the cold start.
4. **Runs the specs in order** with one worker, then stops both servers.

Your development API (7083), dev server (5173) and `AdminFlowDb` are never used, so the suite can run
while you develop.

### Test accounts

No account or password is stored anywhere:
- The **E2E administrator's** email defaults to `e2e-admin@adminflow.test`. A random password and a
  random JWT signing key are generated for each run and passed to the E2E API through environment
  variables.
- **Manager and Staff accounts** are created by the tests themselves through the real invitation flow
  (`POST /users`, then `POST /auth/setup-password`).
- All business data uses fictional names, `example.test` emails and unique tags.

| Workflow | Spec | Covers |
|---|---|---|
| 1. Admin login | `auth.spec.ts` | Sign-in, dashboard, full admin navigation, generic error for wrong credentials, HttpOnly/SameSite=Strict cookie, no token in web storage |
| 2. Product management | `catalog.spec.ts` | Create a category and a product, list, edit (stock unchanged), duplicate SKU shown on the field |
| 3. Customer management | `catalog.spec.ts` | Create a customer, details page, listing |
| 4. Order workflow | `orders.spec.ts` | UI order, server totals (59.97 + 6.00 = 65.97), stock 10 → 7, Pending → Confirmed → Processing, cancel restores stock, insufficient stock rejected |
| 5. Role restrictions | `roles.spec.ts` | Manager and Staff navigation, 403 pages, direct API calls rejected with 403 (user admin, cancelling, catalog writes) |
| 6. Logout | `auth.spec.ts` | Sign-out, protected route redirects to login, reload cannot restore the session; reload keeps a live session |

## 8. Coverage

### Backend

From `backend/`:

```powershell
dotnet test AdminFlow.sln -c Release --settings coverage.runsettings --results-directory TestResults/coverage
```

```powershell
dotnet tool restore
```

```powershell
dotnet reportgenerator -reports:"TestResults/coverage/**/*.cobertura.xml" -targetdir:TestResults/coverage-report -reporttypes:"Html;TextSummary"
```

Open `backend/TestResults/coverage-report/index.html`. Generated EF Core migrations and the test
projects are excluded.

Measured on the final run (all 589 tests):

| Assembly | Line coverage |
|---|---|
| AdminFlow.Domain | 98.4% |
| AdminFlow.Infrastructure (services, auth, persistence) | 95.3% |
| AdminFlow.Application | 93.7% |
| AdminFlow.API | 83.9% |
| **Total** | **93.4% lines (2,489 / 2,663), 82.1% branches (544 / 662)** |

Core services:

| Service | Coverage |
|---|---|
| OrderService | 96.2% |
| DashboardService | 100% |
| ProductService | 91.5% |
| CustomerService | 91.3% |
| CategoryService | 94.7% |
| UserManagementService | 91.8% |
| AuthService | 95% |
| RefreshTokenService | 97.6% |
| JwtTokenService | 100% |

Most of the lowest per-class numbers are DTO auto-property getters, which carry no logic. The real
gaps are listed in section 11.

### Frontend

From `frontend/`:

```powershell
npm run test:coverage
```

Open `frontend/coverage/index.html`. Measured (88 tests):

| Measure | Coverage |
|---|---|
| Lines | 86.15% (1,045 / 1,213) |
| Statements | 85.38% |
| Branches | 77.61% |
| Functions | 82.64% |

`services/api` (client, errors, refresh interceptor) is at 93.8% of lines. The lowest areas are the
`Topbar` account menu, the invitation dialog's copy button, and parts of the users and categories
pages.

## 9. Security test scenarios

All of these run against the real pipeline. Some were in place before Milestone 7: JWT validation,
refresh rotation and reuse detection, cookie flags, CORS/CSRF, rate limiting and the role matrix.

| Area | Scenarios |
|---|---|
| JWT | Valid token accepted; wrong signature, unsigned (`alg: none`), wrong issuer, wrong audience, expired, garbage and missing tokens rejected; claims and 15-minute lifetime checked; signing keys shorter than 256 bits, or missing, fail at start-up |
| Refresh tokens | 64 random bytes from `RandomNumberGenerator`; only a SHA-256 hash is stored; rotation keeps the family and absolute expiry; reuse of a rotated token revokes the whole family; revoked and expired tokens rejected; concurrent rotation of one token lets only one succeed (SQL Server); never in a response body |
| Cookies | `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/api/v1/auth`, host-only; checked in API tests and in the browser (E2E) |
| CSRF / CORS | Refresh and logout need `X-Requested-With` and a trusted `Origin`; preflight allows credentials only for the configured origin; bearer-token endpoints are not cookie-authenticated, so they cannot be driven cross-site |
| Authorization | Every role against every endpoint (403 vs 2xx); anonymous 401; Manager/Staff cannot grant themselves Admin, create admins, issue setup tokens or read users; last-admin protection; identity comes only from the token (query, header and body user ids are ignored); deactivated users lose access immediately |
| Input | SQL-injection payloads in every list search (SQLite and SQL Server); LIKE metacharacters `% _ [ ]` treated literally on SQL Server; XSS payloads stored verbatim and returned as JSON data; invalid GUIDs; malformed and mistyped JSON; non-JSON content types (415); integer and unknown enum values; oversized fields; over-posting (`id`, `stockQuantity`, `isActive`, `createdAt` ignored); invalid paging and sorting on every list |
| Error handling | In **Production** an exception returns a generic 500 ProblemDetails with a `traceId` and no message, type or stack trace; domain errors are 409 with a code; Swagger is not exposed; unknown routes look identical to protected ones (401) for anonymous callers |
| Logging | With logging at **Trace**, a full run of login, failed login, refresh, token reuse, invitation, password setup and password change writes no password, access token, refresh token or setup token to any log entry |
| Money | `decimal` end to end; `decimal(18,2)` round-trips its maximum value exactly on SQL Server; order totals that would overflow the column are rejected with 400 |

## 10. Security review findings

Automated tests passing does not make an application "secure" or OWASP-certified. This is a focused
review of the implemented code.

| # | Finding | Severity | Status |
|---|---|---|---|
| 1 | An order whose total exceeded `decimal(18,2)` (for example 1 unit at the maximum price plus tax) made SQL Server throw an arithmetic overflow, which the client saw as a 500 | Medium (input-validation gap; a 500 for client input) | **Fixed**: `OrderService` returns 400 `order.total_out_of_range` and rolls back the stock reservation |
| 2 | When a client aborted a request (navigation, closed tab), SQL Server reported `SqlException: Operation cancelled by user`. It was logged as an **unhandled error** with a 500, and the JWT session check logged `TaskCanceledException` at Error level. Every page change in the browser produced false alarms | Low (operational: floods error monitoring) | **Fixed**: when the client has disconnected, one Information line is logged and the response is 499. Genuine failures are still logged as errors (both covered by tests) |
| 3 | Stock is `int`; repeated +1,000,000 adjustments could eventually exceed `int.MaxValue` and fail with a 500 | Low (needs about 2,000 maximal adjustments) | Open; documented |
| 4 | No security response headers on API responses (`X-Content-Type-Options`, `Referrer-Policy`, CSP for the SPA) | Low for a JSON API | Open; recommended for the deployment milestone (reverse proxy or middleware) |
| 5 | `Registration:Enabled=true` in `appsettings.Development.json` lets anyone who can reach a development API create a Staff account | Informational (Development only; off by default elsewhere) | By design; keep it off outside development |
| 6 | Connection strings use `MultipleActiveResultSets=True`, so EF Core logs "Savepoints are disabled" on every transaction | Informational | Open; consider removing MARS (no code depends on it) |

**Verified OK:**
- No secrets in tracked files: the development connection string uses Windows authentication, and keys
  and passwords live in user secrets or environment variables.
- `.env*` files are git-ignored except `*.example` templates.
- EF Core sensitive-data logging is off (SQL parameters are logged as `?`).
- No raw SQL: searches use parameterised `EF.Functions.Like` with escaping, and stock changes use
  parameterised `ExecuteUpdate`.

### Dependency audit (2026-11-30)

| Check | Result |
|---|---|
| `dotnet list package --vulnerable --include-transitive` | No vulnerable packages in any project |
| `npm audit` | 0 vulnerabilities |
| `dotnet list package --deprecated` | `xunit` 2.9.3 is marked *legacy* (successor: xunit v3) |
| `dotnet list package --outdated` | .NET 11 packages exist (major upgrade, not applied); `Microsoft.IdentityModel.JsonWebTokens` 8.19.2 → 8.23.0 (minor, not applied); test SDK and runner updates |
| `npm outdated` | Only TypeScript 7, deliberately held at 6.0 because typescript-eslint supports < 6.1 |

No dependency was upgraded automatically.

## 11. Known limitations and untested areas

- **Two coverage tools in the repository.** The test projects still reference `coverlet.collector` from
  earlier milestones. It is harmless but no longer used for reports, because it cannot instrument
  Infrastructure.
- **SQLite for most API tests.** SQLite differs from SQL Server in decimal handling (stored as REAL in
  tests), LIKE semantics and locking. Everything provider-sensitive is therefore also covered by the 15
  SQL Server tests: money storage, unique-index races, foreign keys, LIKE escaping, concurrency and
  dashboard sums.
- **Not covered by automated tests:**
  - Swagger's CSRF header filter (development only).
  - The `--seed` command path in `WebApplicationExtensions`. It is exercised by every E2E run, but not
    measured.
  - Rate-limit windows longer than the test run.
  - Charts' visual output: Recharts does not render in jsdom; the dashboard figures themselves are
    asserted.
- **E2E timing.** On a busy developer machine the first request after the API starts can take 10–30
  seconds (cold JIT, EF model, first SQL connection, first proxied TLS handshake). The global warm-up
  absorbs this.
  - Before the warm-up existed, two runs each had one test time out on a slow first request. Those
    were timeouts, not wrong results.
  - One run was invalidated because the machine went to sleep mid-run. Another never started tests
    because the Release build exceeded the old 4-minute server start limit, which is now 7 minutes.
  - The final run passed 12/12 in 4.1 minutes, with no error-level entries in the API log.
- **xunit v2.** The test projects use xunit 2.9.3, which is marked legacy; migrating to xunit v3 is a
  separate change.
- **Formatting.** `dotnet format --verify-no-changes` reports end-of-line differences on every file,
  because `.editorconfig` requests CRLF while the repository stores LF. It also reports a few
  pre-existing whitespace and import-order issues in older files. New Milestone 7 files follow the
  repository's LF convention and pass the whitespace rules.
