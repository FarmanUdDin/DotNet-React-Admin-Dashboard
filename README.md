# AdminFlow — DotNet-React-Admin-Dashboard

AdminFlow is a full-stack admin dashboard built with an **ASP.NET Core Web API**
backend in Clean Architecture and a **React + TypeScript + Tailwind CSS** frontend.

> **Status:** Milestone 1 (backend foundation) is complete. There is no
> authentication, database schema or frontend yet; see the roadmap below.

## Technology stack

| Area | Technology |
|---|---|
| Runtime | .NET 10 LTS, C# 14 |
| API | ASP.NET Core Web API (controllers), Swagger / OpenAPI (Swashbuckle) |
| Architecture | Clean Architecture (Domain, Application, Infrastructure, API) |
| Data | Entity Framework Core 10, SQL Server Express |
| Identity | ASP.NET Core Identity (Milestone 2), JWT bearer (Milestone 3) |
| Frontend | React, TypeScript, Tailwind CSS (planned) |
| Tooling | Visual Studio 2026, `dotnet` CLI, `dotnet-ef` |

## Repository layout

```
DotNet-React-Admin-Dashboard/
├── backend/        ASP.NET Core solution (AdminFlow.sln)
│   ├── src/        Domain, Application, Infrastructure, API
│   └── tests/      Test projects (planned)
├── frontend/       React app (planned)
├── docs/           Technical documentation
└── screenshots/    Portfolio screenshots
```

See [docs/architecture.md](docs/architecture.md) for layer responsibilities,
dependency rules and the API startup flow.

## Current implementation status

Implemented:

- [x] Clean Architecture solution with four projects and enforced references
- [x] Shared build settings (`Directory.Build.props`) and pinned .NET 10 SDK (`global.json`)
- [x] `ApplicationDbContext` registered with SQL Server and retry-on-failure
- [x] Configuration-based connection string (local SQL Express in Development)
- [x] Swagger UI (Development only), ProblemDetails, global exception handling
- [x] CORS policy `FrontendPolicy` for `http://localhost:5173`
- [x] Health endpoints: `GET /health`, `GET /api/v1/health`

Not implemented yet:

- [ ] Domain entities, database schema and migrations
- [ ] ASP.NET Core Identity, users and roles
- [ ] JWT authentication and authorization
- [ ] Business endpoints
- [ ] Automated tests
- [ ] Frontend

## Backend setup

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- SQL Server Express with instance name `SQLEXPRESS` (Windows Authentication)
- Visual Studio 2026 (optional) with the *ASP.NET and web development* workload
- EF Core CLI:

```bash
dotnet tool update --global dotnet-ef --version 10.0.15
```

### Build and run

```bash
cd backend
dotnet restore
dotnet build
dotnet run --project src/AdminFlow.API --launch-profile https
```

In Visual Studio, open `backend/AdminFlow.sln`, set **AdminFlow.API** as the
startup project and run the **https** profile.

### Local API URLs

| URL | Description |
|---|---|
| https://localhost:7083/swagger | Swagger UI |
| https://localhost:7083/health | Health check |
| https://localhost:7083/api/v1/health | API health (JSON) |
| http://localhost:5083 | HTTP (redirects to HTTPS) |

If the browser warns about the certificate, trust the ASP.NET Core development certificate:

```bash
dotnet dev-certs https --trust
```

### Database

The development connection string lives in
`backend/src/AdminFlow.API/appsettings.Development.json`:

```
Server=.\SQLEXPRESS;Database=AdminFlowDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True
```

`TrustServerCertificate=True` is for local development only. The database does
not need to exist for the API to start; it is created by the first migration in
Milestone 2.

## Roadmap

| Milestone | Scope | Status |
|---|---|---|
| 1 | Project foundation: solution, Clean Architecture, EF Core wiring, Swagger, CORS, health | ✅ Done |
| 2 | Database and ASP.NET Core Identity: user/role model, `IdentityDbContext`, first migration, seed roles | Planned |
| 3 | JWT authentication, refresh tokens, role-based authorization | Planned |
| 4 | Admin features: user management, CRUD endpoints, pagination, validation | Planned |
| 5 | React + TypeScript + Tailwind frontend | Planned |
| 6 | Tests, CI, deployment and portfolio screenshots | Planned |
