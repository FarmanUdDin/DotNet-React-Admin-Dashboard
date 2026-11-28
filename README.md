# AdminFlow – .NET & React Admin Dashboard

A modern, full-stack business administration dashboard built with **ASP.NET Core Web API (.NET 10), React, TypeScript, and SQL Server**.

AdminFlow is designed to provide businesses with a centralized platform to manage users, products, customers, orders, and business analytics through a clean, responsive interface.

> **Project Status:** 🚧 In Development. Milestone 1 (backend foundation) is complete.

---

## Current Implementation Status

Implemented in Milestone 1:

- [x] Clean Architecture solution (Domain, Application, Infrastructure, API) with enforced project references
- [x] Shared build settings (`Directory.Build.props`) and a pinned .NET 10 SDK (`global.json`)
- [x] `ApplicationDbContext` registered with SQL Server and retry-on-failure
- [x] Configuration-based connection string (local SQL Server Express in Development)
- [x] Swagger UI (Development only), ProblemDetails, and global exception handling
- [x] CORS policy `FrontendPolicy` for `http://localhost:5173`
- [x] Health endpoints: `GET /health` and `GET /api/v1/health`

Not implemented yet: domain entities, database schema and migrations, Identity, JWT authentication, business endpoints, tests, and the frontend.

See [docs/architecture.md](docs/architecture.md) for layer responsibilities, dependency rules, and the API startup flow.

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
- React
- TypeScript
- Vite
- Tailwind CSS
- React Router
- Axios
- TanStack Query
- React Hook Form
- Zod
- Recharts
- Lucide React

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
| Health Check | https://localhost:7083/health |
| API Health (JSON) | https://localhost:7083/api/v1/health |

In Visual Studio, open `backend/AdminFlow.sln`, set **AdminFlow.API** as the startup project, and run the **https** profile.

If the browser warns about the HTTPS certificate, trust the ASP.NET Core development certificate:

```bash
dotnet dev-certs https --trust
```

Install the EF Core CLI (used from Milestone 2 for migrations):

```bash
dotnet tool update --global dotnet-ef --version 10.0.15
```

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

The database does not need to exist for the API to start; it is created by the first migration in Milestone 2.

### 4. Frontend Setup

Frontend setup instructions will be added when the React application is implemented.

---

## API Design

API endpoints use versioning through the `/api/v1` prefix.

Planned endpoint groups:

| Module | Endpoint |
|---|---|
| Authentication | `/api/v1/auth` |
| Dashboard | `/api/v1/dashboard` |
| Users | `/api/v1/users` |
| Roles | `/api/v1/roles` |
| Products | `/api/v1/products` |
| Categories | `/api/v1/categories` |
| Customers | `/api/v1/customers` |
| Orders | `/api/v1/orders` |

---

## Security

Security is a core consideration in AdminFlow.

Planned security practices include:

- ASP.NET Core Identity password hashing.
- Short-lived JWT access tokens.
- Rotating and revocable refresh tokens.
- Role-based authorization.
- Secure HTTP-only refresh-token cookies.
- Input validation.
- HTTPS and configured CORS policies.
- Protection against unauthorized privilege escalation.
- Secure storage of application secrets.

---

## Development Roadmap

- [x] Project planning and technology selection.
- [x] Milestone 1 – Solution and project foundation.
- [ ] Milestone 2 – Database design and Identity.
- [ ] Milestone 3 – Authentication and authorization.
- [ ] Milestone 4 – Business APIs.
- [ ] Milestone 5 – React frontend foundation.
- [ ] Milestone 6 – Dashboard and management UI.
- [ ] Milestone 7 – Testing and security.
- [ ] Milestone 8 – Documentation and portfolio release.

---

## Screenshots

Screenshots and application previews will be added as the frontend development progresses.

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
#   D o t N e t - R e a c t - A d m i n - D a s h b o a r d  
 