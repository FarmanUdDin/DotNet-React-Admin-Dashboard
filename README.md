# AdminFlow – .NET & React Admin Dashboard

A modern, full-stack business administration dashboard built with **ASP.NET Core Web API (.NET 10), React, TypeScript, and SQL Server**.

AdminFlow is designed to provide businesses with a centralized platform to manage users, products, customers, orders, and business analytics through a clean, responsive interface.

> **Project Status:** 🚧 In Development. Milestones 1–7 (foundation, database and Identity, authentication and authorization, business APIs and dashboard analytics, React frontend foundation, dashboard and management UI, testing and security validation) are complete.

---

## Current Implementation Status

| Area | Status |
|---|---|
| Clean Architecture solution, Swagger, CORS, ProblemDetails, health checks | ✅ Milestone 1 |
| Domain model: customers, categories, products, orders, order items, refresh tokens | ✅ Milestone 2 |
| EF Core 10 + SQL Server schema, `InitialCreate` migration, central UTC auditing | ✅ Milestone 2 |
| ASP.NET Core Identity (Guid keys), password and lockout policy, role/admin seeding | ✅ Milestone 2 |
| JWT access tokens, HttpOnly refresh-token cookie with rotation and reuse detection | ✅ Milestone 3 |
| Register, login, refresh, logout, current user, change password | ✅ Milestone 3 |
| Role-based authorization policies, CSRF protection, rate limiting | ✅ Milestone 3 |
| User and role management with an invitation (password setup) workflow | ✅ Milestone 4 |
| Categories, products and stock, customers | ✅ Milestone 4 |
| Orders: server-side pricing and tax, atomic stock reservation, status workflow, cancellation | ✅ Milestone 4 |
| Dashboard: summary, sales overview, recent orders, top products | ✅ Milestone 4 |
| Backend tests (589): domain, application, infrastructure, API integration, security, and real SQL Server business-flow and concurrency tests; 93.4% line coverage | ✅ Milestones 2–7 |
| React frontend: sign-in, secure session handling, role-based layout, live dashboard, profile and password change | ✅ Milestone 5 |
| Management UI: categories, products and stock, customers with order history, orders (create, status workflow, cancellation), users with roles and invitation links | ✅ Milestone 6 |
| Frontend tests (88, 86% line coverage), lint and strict type checking | ✅ Milestones 5–7 |
| Playwright end-to-end suite (12 tests across 6 workflows) on an isolated API and database | ✅ Milestone 7 |
| Security review: input hardening, privilege escalation, error leakage, log secrecy, dependency audit | ✅ Milestone 7 |

---

## Overview

AdminFlow is a portfolio project demonstrating modern full-stack application development using Clean Architecture, RESTful APIs, secure authentication, and a feature-based React frontend.

The project focuses on:

- Clean and maintainable architecture.
- Secure authentication and role-based authorization.
- Scalable backend API development.
- Responsive and user-friendly frontend design.
- Database design and performance.
- Real-world business management workflows.

## Technology Stack

### Backend
- ASP.NET Core Web API (.NET 10)
- C#
- Clean Architecture
- Entity Framework Core 10
- SQL Server
- ASP.NET Core Identity
- JWT Authentication
- RESTful API

### Frontend
- React 19 + TypeScript 6 (strict)
- Vite 8
- Tailwind CSS v4 (design tokens in `@theme`)
- React Router 7
- Axios (central client with auth/refresh interceptors)
- TanStack Query 5
- React Hook Form + Zod 4
- Recharts 3
- Lucide React
- Vitest + Testing Library + MSW, ESLint (typescript-eslint strict)

### Development Tools
- Visual Studio
- SQL Server Express
- SQL Server Management Studio (SSMS)
- Git & GitHub
- Swagger / OpenAPI

---

## Architecture

The backend follows Clean Architecture principles to maintain separation of concerns and make the application easier to maintain, test, and extend.

```text
DotNet-React-Admin-Dashboard/
│
├── backend/
│   ├── AdminFlow.sln
│   │
│   ├── src/
│   │   ├── AdminFlow.Domain/
│   │   ├── AdminFlow.Application/
│   │   ├── AdminFlow.Infrastructure/
│   │   └── AdminFlow.API/
│   │
│   └── tests/
│
├── frontend/
│
├── docs/
│
├── screenshots/
│
├── .gitignore
├── .editorconfig
└── README.md
```

### Backend Project Responsibilities

| Project | Responsibility |
|---|---|
| Domain | Core entities, business rules, and domain logic |
| Application | Use cases, interfaces, DTOs, and validation |
| Infrastructure | Database access, EF Core, and external services |
| API | HTTP endpoints, middleware, dependency injection, and configuration |

**Dependency direction:**

```text
API → Application → Domain
API → Infrastructure → Application
                         ↓
                       Domain
```

Domain remains independent of external frameworks and infrastructure concerns.

More detail: [docs/architecture.md](docs/architecture.md).

---

## Database Architecture

SQL Server, accessed through EF Core 10 with Fluent API configurations in
`AdminFlow.Infrastructure/Persistence/Configurations`. Highlights:

- `Guid` primary keys (sequential GUIDs generated by EF Core) and UTC `datetime2` timestamps.
- `decimal(18,2)` for all monetary values; check constraints for non-negative prices, stock and totals.
- `CreatedAt` / `UpdatedAt` set centrally in `ApplicationDbContext.SaveChanges`, never by hand.
- Deletes that would destroy history are **restricted**: categories with products, customers with orders,
  and products referenced by order items cannot be deleted.
- `OrderItem.UnitPrice` is a snapshot of the product price at purchase time.

### Entity Relationship Overview

```mermaid
erDiagram
    Categories ||--o{ Products : contains
    Customers ||--o{ Orders : places
    Orders ||--|{ OrderItems : contains
    Products ||--o{ OrderItems : "ordered as"
    Users ||--o{ RefreshTokens : owns
    Users ||--o{ UserRoles : has
    Roles ||--o{ UserRoles : grants
```

Tables, constraints, indexes and the refresh-token storage strategy are described in
[docs/database-design.md](docs/database-design.md).

### Identity

- `ApplicationUser : IdentityUser<Guid>` adds `FirstName`, `LastName`, `IsActive`, `CreatedAt`, `UpdatedAt`.
- `ApplicationRole : IdentityRole<Guid>` adds `Description`, `CreatedAt`.
- Identity tables are named `Users`, `Roles`, `UserRoles`, `UserClaims`, `UserLogins`, `UserTokens`, `RoleClaims`.
- Registered with `AddIdentityCore` (no Identity cookie authentication); the API authenticates with JWT bearer tokens.
- Unique emails (also enforced by a unique index), built-in password hashing.
- Password policy: at least 8 characters with upper case, lower case, digit, symbol and 4 unique characters.
- Lockout: 5 failed attempts lock the account for 15 minutes.
- Seeded roles: `Admin`, `Manager`, `Staff`. One initial administrator is created from configuration only.

---

## Authentication & Authorization

Full details: [docs/authentication-and-authorization.md](docs/authentication-and-authorization.md).

- **Access tokens:** HMAC-SHA256 JWTs (15 minutes) with `sub`, `email`, `role`, `jti`, `iat`/`exp`.
  Signature, issuer, audience and lifetime are validated.
- **Per-request session check:** every authenticated request is rejected if the user has been
  deactivated or their security stamp changed (for example, after a password change).
- **Refresh tokens:** 512-bit random values sent only in an `HttpOnly; Secure; SameSite=Strict` cookie
  scoped to `/api/v1/auth`. Only SHA-256 hashes are stored. Each refresh rotates the token, sessions
  last at most 7 days, and reusing a rotated token revokes the whole session.
- **CSRF:** refresh and logout require `X-Requested-With: XMLHttpRequest`, and a trusted `Origin` when one is sent.
- **Registration:** configurable (`Registration:Enabled`, off by default and on in Development).
  New accounts always get the Staff role.
- **Rate limiting:** per IP on login, registration and refresh (429 with `Retry-After`), on top of the
  Identity lockout (5 failures lock the account for 15 minutes).
- **Policies:** `CanManageUsers`, `CanManageProducts`, `CanManageCustomers`, `CanViewCustomers`,
  `CanManageOrders`, `CanProcessOrders`, `CanViewDashboard`, `CanViewReports`. Every endpoint
  requires authentication unless it is explicitly anonymous.

### Auth API

| Method | Endpoint | Auth | Description |
|---|---|---|---|
| POST | `/api/v1/auth/register` | anonymous | Create a Staff account (when enabled) |
| POST | `/api/v1/auth/login` | anonymous | Returns the access token and sets the refresh cookie |
| POST | `/api/v1/auth/refresh` | refresh cookie + `X-Requested-With` | Rotates the cookie and returns a new access token |
| POST | `/api/v1/auth/logout` | refresh cookie + `X-Requested-With` | Revokes the session and clears the cookie |
| GET | `/api/v1/auth/me` | Bearer | Current user and roles |
| POST | `/api/v1/auth/change-password` | Bearer | Changes the password and ends all sessions |

---

## Planned Features

### Authentication & Authorization
- User login and logout.
- JWT-based authentication.
- Refresh token rotation and revocation.
- Role-based authorization.
- Secure password management.

### Dashboard
- Revenue overview.
- Orders statistics.
- Customer and product statistics.
- Sales analytics and charts.
- Recent orders.
- Top-selling products.

### User Management
- Create and update users.
- Activate and deactivate accounts.
- Assign roles and permissions.
- Search and pagination.

### Product Management
- Product CRUD operations.
- Product categories.
- Stock management.
- Product search and filtering.

### Customer Management
- Customer profiles.
- Customer information management.
- Customer order history.

### Order Management
- Create and manage orders.
- Order items and pricing.
- Order status updates.
- Order history.

### Reports
- Sales reports.
- Product performance.
- Order summaries.
- Business analytics.

---

## User Roles

| Role | Access |
|---|---|
| Admin | Full system access |
| Manager | Manage products, customers, orders, and reports |
| Staff | View dashboard and customers, perform permitted order operations |

Authorization will be enforced at the API level, not just through frontend visibility.

---

## Getting Started

### Prerequisites

Install the following tools:

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js](https://nodejs.org/)
- [SQL Server Express](https://www.microsoft.com/en-us/sql-server/sql-server-downloads)
- [SQL Server Management Studio](https://learn.microsoft.com/en-us/ssms/install/install)
- [Visual Studio](https://visualstudio.microsoft.com/)

### 1. Clone the Repository

```bash
git clone https://github.com/FarmanUdDin/DotNet-React-Admin-Dashboard.git

cd DotNet-React-Admin-Dashboard
```

### 2. Backend Setup

Navigate to the backend directory:

```bash
cd backend
```

Restore dependencies:

```bash
dotnet restore AdminFlow.sln
```

Build the solution:

```bash
dotnet build AdminFlow.sln
```

Run the API:

```bash
dotnet run --project src/AdminFlow.API/AdminFlow.API.csproj
```

Backend development URLs:

| Service | URL |
|---|---|
| HTTPS API | https://localhost:7083 |
| HTTP API | http://localhost:5083 |
| Swagger | https://localhost:7083/swagger |
| Health Check (JSON) | https://localhost:7083/api/v1/health |
| Liveness (no database) | https://localhost:7083/health |
| Readiness (checks SQL Server) | https://localhost:7083/health/ready |

Run the tests:

```bash
dotnet test AdminFlow.sln --configuration Release
```

The SQL Server tests create a throwaway `AdminFlowDb_Tests_*` database per test class from the
migrations and drop it afterwards; `AdminFlowDb` is never touched. They use
`ADMINFLOW_TEST_CONNECTION_STRING` (its database name is ignored), then `ADMINFLOW_TEST_SQLSERVER`,
then `.\SQLEXPRESS`, then `.`, and are reported as **skipped** if no SQL Server is reachable.
Coverage, E2E and the full test guide: [docs/testing-and-quality-assurance.md](docs/testing-and-quality-assurance.md).

### 3. Database Configuration

AdminFlow uses SQL Server Express.

Configure your local connection string in:

`backend/src/AdminFlow.API/appsettings.Development.json`

Example:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=.\\SQLEXPRESS;Database=AdminFlowDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
  }
}
```

> This is a local development configuration. `TrustServerCertificate=True` is for local development only. Production deployments should use securely managed connection strings and trusted certificates.

If your SQL Server Express runs as the default instance (`.`) rather than the named instance
`SQLEXPRESS`, override the connection string for your machine with user secrets instead of
editing the committed file:

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=.;Database=AdminFlowDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True" --project src/AdminFlow.API
```

### 4. Database Migrations

Install the EF Core CLI once:

```bash
dotnet tool update --global dotnet-ef --version 10.0.15
```

Create the database and schema from the `InitialCreate` migration (run from `backend/`):

```bash
dotnet ef database update --project src/AdminFlow.Infrastructure --startup-project src/AdminFlow.API
```

List migrations:

```bash
dotnet ef migrations list --project src/AdminFlow.Infrastructure --startup-project src/AdminFlow.API
```

Add a migration after changing the model:

```bash
dotnet ef migrations add <Name> --project src/AdminFlow.Infrastructure --startup-project src/AdminFlow.API --output-dir Persistence/Migrations
```

### 5. Initial Administrator

The administrator account is never hardcoded. Provide its credentials with user secrets
(or the `AdminSeed__Email` / `AdminSeed__Password` environment variables). The password must
satisfy the Identity password policy above.

```bash
dotnet user-secrets set "AdminSeed:Email" "admin@example.com" --project src/AdminFlow.API
```

```bash
dotnet user-secrets set "AdminSeed:Password" "<a strong password>" --project src/AdminFlow.API
```

Then run the explicit, idempotent seed command after the migration has been applied:

```bash
dotnet run --project src/AdminFlow.API --launch-profile https -- --seed
```

It creates any missing roles and the administrator, then exits. Running it again changes
nothing and never resets an existing password. If the credentials are not configured, the
roles are still created and a warning explains that no administrator was seeded.

### 6. JWT Signing Key

The API will not start without a signing key: a random Base64 value of at least 256 bits.
Generate one and store it in user secrets without displaying it (run from `backend/`):

```powershell
dotnet user-secrets set "Jwt:SigningKey" ([Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))) --project src/AdminFlow.API
```

On Git Bash, use `"$(openssl rand -base64 48)"` as the value. In production, set the
`Jwt__SigningKey` environment variable or use a secret store. Never put the key in `appsettings*.json`.

Then sign in through Swagger: call `POST /api/v1/auth/login`, click **Authorize**, and paste the `accessToken`.

### 7. Frontend Setup

Requires Node.js 22.15 or newer (developed on Node 24) and the API running on `https://localhost:7083`.

```bash
cd frontend
npm install
npm run dev
```

Open http://localhost:5173 and sign in.

New users are created without a password. The **Users** page shows a one-time invitation link
(`/setup-password?…`). The admin shares it, and the new user chooses their own password there.

| URL | Purpose |
|---|---|
| http://localhost:5173 | React app (Vite dev server) |
| http://localhost:5173/api/v1/… | Proxied to `https://localhost:7083/api/v1/…` |
| https://localhost:7083/swagger | API documentation |

Quality checks:

```bash
npm run lint
```

```bash
npm run type-check
```

```bash
npm test
```

```bash
npm run build
```

Coverage and end-to-end tests (the E2E suite starts its own API on port 7183 against a dedicated
`AdminFlowDb_E2E` database and uses the installed Microsoft Edge):

```bash
npm run test:coverage
```

```bash
npm run test:e2e
```

**Authentication flow:**
- The access token is kept **in memory only**. The refresh token lives in the API's **HttpOnly,
  SameSite=Strict cookie**, which JavaScript can't read.
- On a 401 the client refreshes once (a single request shared by all callers and tabs) and retries the
  request. On page load the session is restored from the cookie.
- The browser calls `/api/v1` on its own origin and Vite proxies it to the API, because a Strict cookie
  is not sent from `http://localhost:5173` to `https://localhost:7083` (a different scheme counts as
  cross-site).
- The proxy validates the API's TLS certificate. If it reports a certificate error, run
  `dotnet dev-certs https --trust`.

Details: [docs/frontend-architecture.md](docs/frontend-architecture.md).

---

## API Design

API endpoints use versioning through the `/api/v1` prefix. Full reference with examples:
[docs/business-api-design.md](docs/business-api-design.md). Order rules and concurrency:
[docs/order-management-workflow.md](docs/order-management-workflow.md).

| Module | Endpoints | Admin | Manager | Staff |
|---|---|:-:|:-:|:-:|
| Authentication | `/auth/register`, `login`, `refresh`, `logout`, `me`, `change-password`, `setup-password` | ✅ | ✅ | ✅ |
| Users | `GET/POST /users`, `GET/PUT /users/{id}`, `PATCH /users/{id}/status`, `PUT /users/{id}/roles`, `POST /users/{id}/password-setup` | ✅ | — | — |
| Roles | `GET /roles` | ✅ | — | — |
| Categories | `GET/POST /categories`, `GET/PUT /categories/{id}`, `PATCH /categories/{id}/status` | ✅ | ✅ | read |
| Products | `GET/POST /products`, `GET/PUT /products/{id}`, `PATCH /products/{id}/status`, `PATCH /products/{id}/stock` | ✅ | ✅ | read |
| Customers | `GET/POST /customers`, `GET/PUT/DELETE /customers/{id}`, `PATCH /customers/{id}/status`, `GET /customers/{id}/orders` | ✅ | ✅ | read |
| Orders | `GET/POST /orders`, `GET /orders/{id}`, `GET /orders/{id}/items`, `PATCH /orders/{id}/status` | ✅ | ✅ | view, create, progress (no cancel) |
| Dashboard | `/dashboard/summary`, `sales-overview`, `recent-orders`, `top-products` | ✅ | ✅ | ✅ |

### Business features

- **Lists:** `page`, `pageSize` (default 10, max 100), `search`, whitelisted `sortBy`, and `sortDirection`.
  Filtering and paging run in the database, and results use one paged response format.
- **Users:** admin-created accounts have no password until the user completes a single-use setup link.
  Changing roles takes effect immediately. Admins can't lock themselves out, and the last active admin
  is protected.
- **Products:** SKUs are unique and case-insensitive, and prices are `decimal(18,2)`. Stock changes only
  through atomic relative adjustments and can never go negative. Products are deactivated, not deleted.
- **Orders:**
  - Only product ids and quantities are accepted; the server prices every line, snapshots the unit price,
    and applies a configurable tax (`Orders:TaxRate`, default 10 %, commercial rounding).
  - Stock is reserved atomically in one transaction, so concurrent orders can't oversell.
  - Status follows an explicit transition graph. Cancellation is allowed before shipment and restores
    stock exactly once.
- **Dashboard:** revenue counts Confirmed, Processing, Shipped and Delivered orders, never Pending or
  Cancelled ones. All aggregation runs in SQL Server.

---

## Security

Security is a core consideration in AdminFlow.

Implemented:

- ASP.NET Core Identity password hashing, password policy and account lockout.
- Short-lived JWT access tokens, invalidated immediately on deactivation or password change.
- Rotating, revocable refresh tokens stored only as hashes, with reuse detection.
- Secure HttpOnly, SameSite=Strict refresh-token cookies, plus CSRF header and Origin checks.
- Role-based authorization policies with a secure-by-default fallback policy.
- Input validation and consistent ProblemDetails errors without internal details.
- HTTPS, explicit CORS origins with credentials, and rate limiting on sensitive endpoints.
- Public registration that can never grant elevated roles.
- Secrets in user secrets or environment variables only.

Validated in Milestone 7 (details and findings in [docs/testing-and-quality-assurance.md](docs/testing-and-quality-assurance.md)):
JWT and refresh-token attacks, CSRF/CORS, role escalation, injection and malformed input, error
leakage in Production, secrets in logs, and a NuGet/npm vulnerability audit (no known vulnerabilities).

Not yet implemented: audit logging, refresh-token cleanup, security response headers, dependency
scanning in CI.

---

## Development Roadmap

- [x] Project planning and technology selection.
- [x] Milestone 1 – Solution and project foundation.
- [x] Milestone 2 – Database design and Identity ([implementation notes](docs/milestone-2-implementation.md)).
- [x] Milestone 3 – Authentication and authorization ([details](docs/authentication-and-authorization.md)).
- [x] Milestone 4 – Business APIs and dashboard analytics ([API design](docs/business-api-design.md), [order workflow](docs/order-management-workflow.md)).
- [x] Milestone 5 – React frontend foundation ([frontend architecture](docs/frontend-architecture.md)).
- [x] Milestone 6 – Dashboard and management UI ([frontend architecture, section 9](docs/frontend-architecture.md#9-management-ui-milestone-6)).
- [x] Milestone 7 – Testing and security ([testing and QA](docs/testing-and-quality-assurance.md)).
- [ ] Milestone 8 – Documentation and portfolio release.

---

## Screenshots

Screenshots will be added to [`screenshots/`](screenshots/) and shown here:

| Screen | File |
|---|---|
| Sign-in page | `screenshots/login.png` (to be added) |
| Admin dashboard (desktop) | `screenshots/dashboard.png` (to be added) |
| Orders list | `screenshots/orders.png` (to be added) |
| Mobile navigation | `screenshots/mobile-navigation.png` (to be added) |

The UI was verified in a browser at mobile (375 px), tablet (768 px) and desktop widths. Capture
screenshots against your own fictional demo data.

---

## Future Improvements

Potential future enhancements:

- Export reports to PDF and Excel.
- Advanced analytics and filtering.
- Audit logging.
- Email notifications.
- Docker support.
- CI/CD pipeline.
- Cloud deployment.

---

## Contributing

This repository is primarily a personal portfolio and learning project. Suggestions, feedback, and improvements are welcome.

Feel free to open an issue to report a bug or suggest an enhancement.

---

## License

This project is intended for portfolio and educational purposes.

A formal open-source license will be added before public release.

---

**Built with ASP.NET Core, React, TypeScript, and SQL Server.**
