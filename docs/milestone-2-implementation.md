# Milestone 2 — Implementation Notes

**Scope:** database design, EF Core 10 persistence, ASP.NET Core Identity and seeding.
Login, registration, JWT and business endpoints are intentionally **not** part of this milestone.

## Files created

**Domain** (`backend/src/AdminFlow.Domain`)

| File | Purpose |
|---|---|
| `Common/BaseEntity.cs` | `Guid Id` with protected setter |
| `Common/AuditableEntity.cs` | `CreatedAt`, `UpdatedAt` (set by persistence only) |
| `Entities/Customer.cs`, `Category.cs`, `Product.cs`, `Order.cs`, `OrderItem.cs`, `RefreshToken.cs` | Business entities with private setters and validating methods |
| `Enums/OrderStatus.cs` | Pending, Confirmed, Processing, Shipped, Delivered, Cancelled |
| `Exceptions/DomainException.cs` | Business-rule violations |

**Infrastructure** (`backend/src/AdminFlow.Infrastructure`)

| File | Purpose |
|---|---|
| `Identity/ApplicationUser.cs`, `ApplicationRole.cs`, `RoleNames.cs` | Identity types with Guid keys and role-name constants |
| `Persistence/Configurations/*Configuration.cs` (8 files) | Fluent API mappings for all business and Identity entities |
| `Persistence/Converters/UtcDateTimeConverter.cs` | Stores and reads every `DateTime` as UTC |
| `Persistence/Seed/AdminSeedOptions.cs`, `IdentitySeeder.cs` | Configuration-driven, idempotent role and admin seeding |
| `Persistence/Migrations/20261128103440_InitialCreate*.cs`, `ApplicationDbContextModelSnapshot.cs` | Initial migration (generated) |

**API** (`backend/src/AdminFlow.API`)

| File | Purpose |
|---|---|
| `Extensions/WebApplicationExtensions.cs` | `/health` and `/health/ready` mapping; `--seed` command |

**Tests** (`backend/tests`)

| File | Purpose |
|---|---|
| `AdminFlow.Domain.Tests/` (5 test classes) | Entity invariants, price snapshot, order totals and status rules, refresh-token behaviour, `OrderStatus` |
| `AdminFlow.Infrastructure.Tests/Support/SqliteTestDatabase.cs` | SQLite in-memory database and a controllable `TimeProvider` |
| `AdminFlow.Infrastructure.Tests/Persistence/ModelConfigurationTests.cs` | SQL Server model checks: tables, Guid keys, precision, unique indexes, delete behaviour, migration in sync |
| `AdminFlow.Infrastructure.Tests/Persistence/RelationalConstraintTests.cs` | Enforced UNIQUE, NOT NULL, CHECK and FOREIGN KEY constraints; price snapshot survives a round trip |
| `AdminFlow.Infrastructure.Tests/Persistence/AuditingTests.cs` | `CreatedAt` / `UpdatedAt` population and protection |
| `AdminFlow.Infrastructure.Tests/Seed/IdentitySeederTests.cs` | Idempotency, password policy, missing configuration, role-only repair of an existing admin |

**Docs:** `docs/database-design.md`, `docs/milestone-2-implementation.md`.

## Files modified

| File | Change |
|---|---|
| `Infrastructure/Persistence/ApplicationDbContext.cs` | Now `IdentityDbContext<ApplicationUser, ApplicationRole, Guid>`; DbSets, Identity table names, UTC conventions, audit timestamps in `SaveChanges[Async]` |
| `Infrastructure/DependencyInjection.cs` | Adds `TimeProvider`, Identity (`AddIdentityCore` + roles + EF stores), seeding options and seeder, SQL Server health check |
| `Infrastructure/AdminFlow.Infrastructure.csproj` | Health-check package; `InternalsVisibleTo` for the test project |
| `API/Program.cs` | `--seed` command; `MapAdminFlowHealthChecks()` replaces `MapHealthChecks("/health")` |
| `API/Extensions/ServiceCollectionExtensions.cs` | `TimeProvider` registered with `TryAddSingleton` (shared with Infrastructure) |
| `API/appsettings.json` | Empty `AdminSeed` section (no credentials) |
| `backend/AdminFlow.sln` | Two test projects |
| `.editorconfig` | Migrations marked `generated_code` so style analysis ignores them |
| `README.md`, `docs/architecture.md` | Milestone 2 documentation |

**Removed placeholders:** `Domain/.gitkeep`, `Infrastructure/Configurations/.gitkeep` (configurations now live under `Persistence/Configurations`), `tests/.gitkeep`.

## NuGet packages

| Project | Package | Version | Status |
|---|---|---|---|
| Infrastructure | Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore | 10.0.15 | **added** |
| Infrastructure.Tests | Microsoft.EntityFrameworkCore.Sqlite | 10.0.15 | **added** |
| Both test projects | xunit 2.9.3, xunit.runner.visualstudio 3.1.4, Microsoft.NET.Test.Sdk 17.14.1, coverlet.collector 6.0.4 | — | **added** |
| Infrastructure | EF Core SqlServer / Design, Identity.EntityFrameworkCore | 10.0.15 | unchanged |
| API | JwtBearer 10.0.15, Swashbuckle.AspNetCore 11.0.1, EF Core Design 10.0.15 | — | unchanged |

`dotnet list package --vulnerable --include-transitive` reports no vulnerable packages.
All EF Core packages and the `dotnet-ef` tool are aligned on **10.0.15**.

## Database configuration

- Committed development connection string (`appsettings.Development.json`):
  `Server=.\SQLEXPRESS;Database=AdminFlowDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True`
- On the development machine used for this milestone, SQL Server 2022 Express is installed as the
  **default instance**, not as a named `SQLEXPRESS` instance. The connection string was therefore overridden
  **locally with user secrets** (`Server=.`). Nothing in the repository was changed for this machine.
- The admin seed credentials are also stored in user secrets only.

## Migration details

| Item | Value |
|---|---|
| Name | `20261128103440_InitialCreate` |
| Location | `AdminFlow.Infrastructure/Persistence/Migrations` |
| Tables | Categories, Customers, Products, Orders, OrderItems, RefreshTokens, Users, Roles, UserRoles, UserClaims, UserLogins, UserTokens, RoleClaims |
| Applied | Yes, to a new `AdminFlowDb` (no existing database was modified or dropped) |
| History | `__EFMigrationsHistory` = `20261128103440_InitialCreate`, product version 10.0.15 |

Verified directly in SQL Server (`sys.*` catalog views):

- 6 `decimal(18,2)` columns
- 8 check constraints
- Unique indexes: `IX_Products_SKU`, `IX_Categories_Name`, `IX_Orders_OrderNumber`, `IX_RefreshTokens_TokenHash`, `EmailIndex`, `UserNameIndex`, `RoleNameIndex`
- Foreign keys: `NO_ACTION` (restrict) for Products→Categories, Orders→Customers and OrderItems→Products; `CASCADE` for OrderItems→Orders, RefreshTokens→Users and the Identity link tables

## Seeding

`dotnet run --project src/AdminFlow.API --launch-profile https -- --seed`, run twice against SQL Server:

| Run | Result |
|---|---|
| 1 | Created roles Admin, Manager, Staff; created the administrator; exit code 0 |
| 2 | `Roles created: 0. Administrator: AlreadyExists.`; exit code 0 |

The administrator has exactly one role (`Admin`) and an Identity v3 password hash. The password is never logged.

## Test results

| Command | Result |
|---|---|
| `dotnet restore AdminFlow.sln` | ✅ succeeded |
| `dotnet build AdminFlow.sln` | ✅ 0 warnings, 0 errors |
| `dotnet test AdminFlow.sln` | ✅ **73 passed**, 0 failed (Domain 27, Infrastructure 46) |
| `dotnet ef migrations list` | ✅ `20261128103440_InitialCreate` |

Relational tests use **SQLite in-memory**, which enforces UNIQUE, NOT NULL, CHECK and FOREIGN KEY
constraints, unlike the EF Core InMemory provider. SQL Server-specific mapping (column types, precision,
filtered indexes, delete behaviour) is verified against the SQL Server model in `ModelConfigurationTests`,
including `HasPendingModelChanges()` to catch a forgotten migration. There is no automated test suite
against a live SQL Server; the live database was verified manually as described above.

## API verification

With the API running on the `https` profile against SQL Server:

| URL | Result |
|---|---|
| `https://localhost:7083/swagger` | 200 (only `/api/v1/health` documented) |
| `https://localhost:7083/api/v1/health` | 200, JSON |
| `https://localhost:7083/health` | 200 `Healthy` |
| `https://localhost:7083/health/ready` | 200 `Healthy` |
| CORS preflight from `http://localhost:5173` | 204 with `Access-Control-Allow-Origin` |

With an unreachable SQL Server instance, `/health` still returned **200** and `/health/ready` returned **503**.

## Design decisions

- **Sequential GUIDs from EF Core** rather than domain-assigned `Guid.NewGuid()`. SQL Server orders
  `uniqueidentifier` values by their last bytes, so random (and even v7) GUIDs fragment clustered indexes.
  The trade-off is that `Id` is `Guid.Empty` until an entity is added to a context.
- **No database defaults on `IsActive`/`Status`.** A database default on a `bool` with a `false` CLR sentinel
  would silently turn an explicit `false` into `true`. The domain constructors set these values instead.
- **`AddIdentityCore` instead of `AddIdentity`**, which avoids registering cookie authentication in a JWT API.
  `SignInManager` and token providers are deferred to Milestone 3, where they are actually needed.
- **Explicit `--seed` command** instead of seeding at startup. This keeps the Milestone 1 guarantee that the API
  starts without a database, and avoids accidental seeding in other environments.
- **Customer email is not unique** (see `database-design.md`). User email **is** unique.

## Remaining manual setup

1. Use SSMS to browse `AdminFlowDb` on `.` (Windows Authentication). On a machine with a named
   `SQLEXPRESS` instance, the committed connection string works as is.
2. On any new machine, set `AdminSeed:Email` and `AdminSeed:Password` with user secrets, then run
   `dotnet ef database update` followed by the `--seed` command.
3. To sign in as the seeded administrator (from Milestone 3), use the password stored in user secrets:
   `dotnet user-secrets list --project src/AdminFlow.API`. You can replace it before seeding.
