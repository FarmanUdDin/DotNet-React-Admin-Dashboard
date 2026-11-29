# AdminFlow — Backend Architecture

This document describes the backend foundation delivered in **Milestone 1**.

## 1. Clean Architecture overview

The backend follows Clean Architecture: dependencies point **inwards**, toward
the domain. Outer layers (API, Infrastructure) depend on inner layers
(Application, Domain), never the reverse.

```
          ┌──────────────────────────────┐
          │         AdminFlow.API        │  HTTP, composition root
          └───────┬──────────────┬───────┘
                  │              │
                  ▼              ▼
 ┌────────────────────────┐   ┌────────────────────────────┐
 │ AdminFlow.Application  │◄──│  AdminFlow.Infrastructure  │  EF Core, SQL Server
 └───────────┬────────────┘   └─────────────┬──────────────┘
             │                              │
             ▼                              ▼
          ┌──────────────────────────────────────┐
          │            AdminFlow.Domain          │  no dependencies
          └──────────────────────────────────────┘
```

## 2. Project responsibilities

| Project | Responsibility | Current contents |
|---|---|---|
| `AdminFlow.Domain` | Entities, value objects, enums, domain exceptions. Pure C#. | `Common/` (BaseEntity, AuditableEntity), `Entities/` (Customer, Category, Product, Order, OrderItem, RefreshToken), `Enums/OrderStatus`, `Exceptions/DomainException`. |
| `AdminFlow.Application` | Use cases, application interfaces/abstractions, DTO contracts. | `Common/` (Result, Error, `PagedQuery`/`PagedResult`, `Money` validation), `Features/{Authentication,Users,Categories,Products,Customers,Orders,Dashboard}` (request/response DTOs with validation, service interfaces, error catalogs, `OrderSettings`). |
| `AdminFlow.Infrastructure` | Persistence (EF Core), Identity, external services, infrastructure DI. | `Authentication/` (AuthService, JwtTokenService, RefreshTokenService, UserSessionValidator, options), `Business/` (Category, Product, Customer, Order and Dashboard services, order numbers), `Identity/` (ApplicationUser, ApplicationRole, RoleNames, UserManagementService), `Persistence/` (ApplicationDbContext, Configurations, Converters, Migrations, Querying, Seed), `DependencyInjection`. |
| `AdminFlow.API` | Controllers, middleware, Swagger, CORS, health checks, composition root. | `Program.cs`, controllers (`Auth`, `Users`/`Roles`, `Categories`, `Products`, `Customers`, `Orders`, `Dashboard`, `Health`), `Authentication/` (JWT bearer setup, refresh cookie, CSRF filter), `Authorization/` (policies), `Configuration/` (CORS, rate limiting), `GlobalExceptionHandler`. |

**Where business logic lives:** invariants and state machines are in the Domain (`Order` transitions,
tax rounding, price snapshots, stock rules). Contracts, validation and error catalogs are in Application.
Use cases that need EF Core or Identity (transactions, atomic stock updates, queries) are implemented in
Infrastructure behind the Application interfaces. Controllers only translate HTTP to service calls.
There is no generic repository: services use `ApplicationDbContext` directly, with projections.

Identity types (`ApplicationUser`, `ApplicationRole`) live in Infrastructure because they
derive from ASP.NET Core Identity classes. `RefreshToken` is a domain entity that refers to its
user only by `UserId`; the relationship to `ApplicationUser` is configured in Infrastructure.

## 3. Dependency rules

| From | May reference | Must not reference |
|---|---|---|
| Domain | — | Any project, EF Core, ASP.NET Core |
| Application | Domain | Infrastructure, API, EF Core implementation details |
| Infrastructure | Domain, Application | API |
| API | Application, Infrastructure | — (but contains no business logic) |

The API references Infrastructure **only** to call `AddInfrastructure()` from
the composition root. Controllers should depend on Application abstractions,
not on `ApplicationDbContext` directly.

Verify with:

```bash
dotnet list src/AdminFlow.API reference
```

## 4. Shared build configuration

`backend/Directory.Build.props` applies to every project:

- `TargetFramework` = `net10.0`, `LangVersion` = `14.0`
- `Nullable` and `ImplicitUsings` enabled; nullable warnings are errors
- `AnalysisLevel` = `latest`, `EnforceCodeStyleInBuild` = `true`

`backend/global.json` pins the .NET 10 SDK (`10.0.404`, `rollForward: latestFeature`)
so a machine that also has a newer SDK installed still builds with .NET 10.

## 5. Database integration

- **Provider:** `Microsoft.EntityFrameworkCore.SqlServer` 10.0.x
- **Database:** `AdminFlowDb` on `.\SQLEXPRESS`, Windows Authentication
- **Context:** `AdminFlow.Infrastructure.Persistence.ApplicationDbContext`
  - Derives from `IdentityDbContext<ApplicationUser, ApplicationRole, Guid>`.
  - Calls `ApplyConfigurationsFromAssembly()` so each entity gets its own
    `IEntityTypeConfiguration<T>` class under `Persistence/Configurations`.
  - Overrides `SaveChanges`/`SaveChangesAsync` to set UTC `CreatedAt`/`UpdatedAt` from an injected `TimeProvider`.
  - Schema details: [database-design.md](database-design.md).
- **Identity:** `AddIdentityCore` + roles + EF Core stores, registered in Infrastructure.
  No Identity cookie authentication is registered; the API uses JWT bearer authentication.
- **Registration:** `AddInfrastructure()` reads `ConnectionStrings:DefaultConnection`,
  throws a clear `InvalidOperationException` if it is missing, and registers the
  context with `UseSqlServer` + `EnableRetryOnFailure` (5 retries, 10 s max delay).
- **No startup connection:** registering a `DbContext` does not open a connection,
  so the API starts even if SQL Server or the database is unavailable.
- **Migrations:** `InitialCreate` in `Infrastructure/Persistence/Migrations`. They are applied explicitly
  with `dotnet ef database update`, never automatically at startup.
- **Seeding:** `dotnet run --project src/AdminFlow.API -- --seed` runs `IdentitySeeder` and exits.

### Connection strings and secrets

| File | Contents |
|---|---|
| `appsettings.json` | Empty connection string; committed; no credentials. |
| `appsettings.Development.json` | Local SQL Express connection string (Windows auth, no password). |

`TrustServerCertificate=True` disables TLS certificate validation and is
acceptable **only for local development** against SQL Express. Production must
use a properly issued certificate and supply the connection string through
environment variables (`ConnectionStrings__DefaultConnection`), user secrets, or a
secret store such as Azure Key Vault. JWT signing keys (Milestone 3) will follow
the same rule and are never committed.

## 6. API startup flow

`Program.cs` stays short; registrations live in extension methods.

**Services**

1. `AddApiServices()` (API layer): controllers, ProblemDetails, `GlobalExceptionHandler`,
   `TimeProvider`, Swagger, `FrontendPolicy` CORS, health checks.
2. `AddInfrastructure()` (Infrastructure layer): `ApplicationDbContext`, Identity, `IdentitySeeder`,
   and the SQL Server readiness health check.

If the process is started with `--seed`, Program.cs runs the seeder and exits before the
pipeline is built.

**Middleware pipeline (in order)**

1. `UseExceptionHandler()` — unhandled exceptions → `500` ProblemDetails
2. `UseStatusCodePages()` — empty error responses → ProblemDetails
3. `UseSwagger()` / `UseSwaggerUI()` — **Development only**; `UseHsts()` otherwise
4. `UseHttpsRedirection()`
5. `UseCors("FrontendPolicy")` — explicit origins from `Cors:AllowedOrigins`, credentials allowed
6. `UseRateLimiter()` — per-IP limits on login, registration and refresh
7. `UseAuthentication()` — JWT bearer, plus a per-request active-user and security-stamp check
8. `UseAuthorization()` — role-based policies; the fallback policy requires authentication
9. `MapControllers()`
10. `MapAdminFlowHealthChecks()`: `/health` and `/health/ready` (anonymous)

Routing is added implicitly by `WebApplication` before step 1, so steps 5–8 see the selected endpoint.
The authentication endpoints are listed in [authentication-and-authorization.md](authentication-and-authorization.md).

### Endpoints

| Method | Route | Purpose |
|---|---|---|
| GET | `/health` | Liveness (plain-text `Healthy`). Excludes database checks, so it stays 200 while SQL Server is down. |
| GET | `/health/ready` | Readiness: all checks including SQL Server connectivity (`503` when unreachable). |
| GET | `/api/v1/health` | JSON: `status`, `application`, `version`, `timestamp` (UTC). |

### CORS

Policy `FrontendPolicy` allows the origins in `Cors:AllowedOrigins`
(`http://localhost:5173` in Development, empty by default), methods
`GET, POST, PUT, PATCH, DELETE, OPTIONS`, and headers
`Content-Type, Authorization, Accept, X-Requested-With`.

## 7. Local development setup

Prerequisites: .NET 10 SDK, SQL Server Express (`.\SQLEXPRESS`), Visual Studio 2026
(or the `dotnet` CLI), and `dotnet-ef` 10.0.x.

```bash
cd backend
dotnet restore
dotnet build
dotnet run --project src/AdminFlow.API --launch-profile https
```

- Swagger: https://localhost:7083/swagger
- HTTPS: https://localhost:7083
- HTTP: http://localhost:5083

If the browser rejects the HTTPS certificate, trust the development certificate:

```bash
dotnet dev-certs https --clean
dotnet dev-certs https --trust
```
