# AdminFlow — Business API Design (Milestone 4)

All endpoints live under `/api/v1`, require a JWT access token (`Authorization: Bearer …`), and
return JSON. Enums are sent and returned as names (`"Pending"`), and numeric enum values are rejected.
Errors are RFC 9457 ProblemDetails (`application/problem+json`) with a stable `code` and a `traceId`.

## 1. Authorization

Endpoints reference policies (`AdminFlow.API.Authorization.AuthorizationPolicies`), never role lists.

| Module | Admin | Manager | Staff | Policies |
|---|:-:|:-:|:-:|---|
| Users and roles | Full | — | — | `CanManageUsers` |
| Categories | Full | Manage | Read | read `CanViewProducts`, write `CanManageProducts` |
| Products and stock | Full | Manage | Read | read `CanViewProducts`, write `CanManageProducts` |
| Customers | Full | Manage | Read | read `CanViewCustomers`, write `CanManageCustomers` |
| Orders | Full | Manage | View, create, progress | `CanProcessOrders`; cancellation also needs `CanManageOrders` |
| Dashboard | Full | Full | View | `CanViewDashboard` |
| Reports (no endpoints yet) | Full | Full | — | `CanViewReports` |

- Unauthenticated requests get **401**, and authenticated requests without permission get **403**.
- The fallback policy requires authentication on every endpoint that isn't explicitly anonymous.
- A test enumerates every endpoint through the API explorer and fails if any business endpoint
  accepts an anonymous request.
- Staff can confirm, process, ship and deliver orders. Only Admin and Manager can cancel, because
  cancelling restores stock and removes revenue.

## 2. Lists: pagination, search, filtering and sorting

Every list endpoint accepts:

| Parameter | Default | Rules |
|---|---|---|
| `page` | 1 | ≥ 1 |
| `pageSize` | 10 | 1–100 |
| `search` | — | ≤ 100 characters; case-insensitive "contains" |
| `sortBy` | per endpoint | must be one of the endpoint's whitelisted fields (case-insensitive) |
| `sortDirection` | `asc` (orders: `desc`) | `asc` or `desc` |

List responses use one paged format:

```json
{
  "items": [ ... ],
  "page": 2,
  "pageSize": 5,
  "totalCount": 12,
  "totalPages": 3,
  "hasPreviousPage": true,
  "hasNextPage": true
}
```

**Safety and efficiency:**
- `sortBy` is validated against a fixed whitelist and mapped to a compiled expression, so client text
  never becomes SQL.
- Search terms are passed as a parameter to `LIKE`, with `%`, `_`, `[` and `\` escaped, so they match literally.
- Filtering, sorting, `COUNT` and `OFFSET/FETCH` all run in SQL Server. An `Id` tiebreaker keeps pages stable.
- Read queries use `AsNoTracking` and project straight into DTOs, so no entities are materialized.
- Invalid parameters return **400** with field-level errors.

| Endpoint | Search fields | Filters | `sortBy` |
|---|---|---|---|
| `GET /users` | first name, last name, email | `role`, `isActive` | `email`*, `firstName`, `lastName`, `createdAt` |
| `GET /categories` | name | `isActive` | `name`*, `createdAt`, `productCount` |
| `GET /products` | name, SKU | `categoryId`, `isActive` | `name`*, `sku`, `price`, `stock`, `createdAt` |
| `GET /customers` | first/last name, email, phone | `isActive` | `lastName`*, `firstName`, `email`, `createdAt` |
| `GET /orders` | order number, customer name/email | `status`, `customerId`, `from`, `to` | `orderDate`*, `orderNumber`, `totalAmount`, `status` |

\* default

## 3. Endpoints

### Users (Admin)

| Method | Route | Description | Success |
|---|---|---|---|
| GET | `/users` | Paged list | 200 |
| GET | `/users/{id}` | Details | 200 |
| POST | `/users` | Create an account and return a password setup token | 201 |
| PUT | `/users/{id}` | Update name and email | 200 |
| PATCH | `/users/{id}/status` | `{ "isActive": false }` | 200 |
| PUT | `/users/{id}/roles` | `{ "roles": ["Manager"] }` (replaces the set) | 200 |
| POST | `/users/{id}/password-setup` | Issue a new setup token | 200 |
| GET | `/roles` | Roles with member counts | 200 |

**Invitation workflow (no passwords are ever generated or returned):**

1. The admin calls `POST /users` with `{ firstName, lastName, email, roles? }`. Roles default to `Staff`.
   The account is created **without a password**, so it cannot sign in yet.
2. The response contains `passwordSetup.token`, valid for 72 hours (`Users:PasswordSetupTokenLifetimeHours`).
   The admin passes it to the user out of band, for example as an invitation link. Email delivery is a
   later milestone. URL-encode the token if you put it in a link.
3. The user calls `POST /auth/setup-password` with `{ email, token, newPassword, confirmNewPassword }`
   (anonymous and rate-limited). The token is a Data Protection token bound to the user's security stamp,
   so it is **single-use**: setting the password rotates the stamp.

```json
// POST /api/v1/users → 201
{
  "user": { "id": "…", "firstName": "Sam", "lastName": "Lee", "email": "sam@example.test",
            "isActive": true, "isLockedOut": false, "roles": ["Staff"],
            "createdAt": "2026-11-29T16:50:12Z", "updatedAt": "2026-11-29T16:50:12Z" },
  "passwordSetup": { "userId": "…", "email": "sam@example.test", "token": "CfDJ8…", "expiresAtUtc": "2026-12-02T16:50:12Z" }
}
```

**Protections:**
- Only Admin can call these endpoints, so no user can grant themselves or others a role.
- Role names are validated against the database. Unknown roles return 400, and stored names are canonical.
- An admin cannot deactivate themselves or remove their own Admin role (409 `user.self_lockout`).
- The last active administrator cannot be deactivated or demoted (409 `user.last_active_admin`). These
  changes run in a **serializable** transaction, so two admins demoting each other at the same moment
  cannot both succeed. This was verified on SQL Server.
- **Role changes** rotate the security stamp. The user's current access tokens stop working immediately,
  and the next refresh carries the new roles.
- **Deactivation** also revokes every refresh token.
- Duplicate emails return 409. Responses never contain password hashes, security stamps or tokens other
  than the setup token.

### Categories

| Method | Route | Description | Success |
|---|---|---|---|
| GET | `/categories` | Paged list with `productCount` | 200 |
| GET | `/categories/{id}` | Details | 200 |
| POST | `/categories` | `{ "name": "Peripherals", "description": "…" }` | 201 + `Location` |
| PUT | `/categories/{id}` | Same body | 200 |
| PATCH | `/categories/{id}/status` | `{ "isActive": false }` | 200 |

Names are required (max 100 characters) and unique (409 `category.duplicate_name`). Categories are never
deleted. Deactivating one stops it from being used by new or moved products; existing products keep it.

### Products

| Method | Route | Description | Success |
|---|---|---|---|
| GET | `/products` | Paged list | 200 |
| GET | `/products/{id}` | Details including `categoryName` | 200 |
| POST | `/products` | Create (see body below) | 201 |
| PUT | `/products/{id}` | Update name, SKU, description, price and category (**not stock**) | 200 |
| PATCH | `/products/{id}/status` | `{ "isActive": false }` | 200 |
| PATCH | `/products/{id}/stock` | `{ "quantityChange": -2 }` | 200 |

```json
// POST /api/v1/products
{ "name": "Wireless Mouse", "sku": "WM-100", "description": "…", "price": 19.99,
  "categoryId": "…", "initialStock": 25 }
```

**Validation:**
- SKUs are trimmed, upper-cased and unique (409 `product.duplicate_sku`, including `wm-100` vs `WM-100`).
- SKUs may contain letters, digits, `.`, `_` and `-`.
- The category must exist and be active (400).
- `price` is non-negative with at most 2 decimals (`decimal(18,2)`).

**Stock:**
- Stock changes only through `PATCH …/stock` with a relative `quantityChange` (non-zero, ±1,000,000).
  It runs as one statement: `UPDATE … SET StockQuantity = StockQuantity + @change WHERE Id = @id AND StockQuantity + @change >= 0`.
  It can't lose concurrent updates or go negative; if it would, the response is 409 `product.insufficient_stock`.
- `PUT` cannot change stock; extra fields such as `stockQuantity` are ignored.
- Changing the price never affects existing order items.

Products are never deleted (`DELETE` returns 405), only deactivated. Order history refers to them.

### Customers

| Method | Route | Description | Success |
|---|---|---|---|
| GET | `/customers` | Paged list with `orderCount` | 200 |
| GET | `/customers/{id}` | Details | 200 |
| POST | `/customers` | `{ firstName, lastName, email, phoneNumber?, address?, city?, country? }` | 201 |
| PUT | `/customers/{id}` | Same body | 200 |
| PATCH | `/customers/{id}/status` | `{ "isActive": false }` | 200 |
| DELETE | `/customers/{id}` | Only if the customer has **no** orders | 204 |
| GET | `/customers/{id}/orders` | The customer's orders (same parameters as `/orders`) | 200 |

- Email format is validated but **not unique**: shared mailboxes and duplicate CRM records are legitimate.
- Customers with orders cannot be deleted (409 `customer.has_orders`); deactivate them instead. The
  database's RESTRICT foreign key enforces the same rule.
- Inactive customers cannot place new orders.

### Orders

| Method | Route | Description | Success |
|---|---|---|---|
| GET | `/orders` | Paged list (newest first) | 200 |
| GET | `/orders/{id}` | Details with items and `allowedTransitions` | 200 |
| GET | `/orders/{id}/items` | Items only | 200 |
| POST | `/orders` | Create | 201 |
| PATCH | `/orders/{id}/status` | `{ "status": "Confirmed" }` | 200 |

```json
// POST /api/v1/orders: only ids and quantities are accepted
{ "customerId": "…", "notes": "Leave at reception",
  "items": [ { "productId": "…", "quantity": 3 }, { "productId": "…", "quantity": 2 } ] }

// 201 Created
{ "id": "…", "orderNumber": "ORD-20261129-6YEJBYKJ",
  "customer": { "id": "…", "firstName": "Jane", "lastName": "Doe", "email": "jane@example.test" },
  "orderDate": "2026-11-29T16:52:03Z", "status": "Pending", "allowedTransitions": ["Confirmed", "Cancelled"],
  "subtotal": 150.97, "tax": 15.10, "totalAmount": 166.07, "notes": "Leave at reception",
  "items": [ { "productId": "…", "productName": "Keyboard", "sku": "KB-200", "quantity": 2, "unitPrice": 45.50, "lineTotal": 91.00 },
             { "productId": "…", "productName": "Mouse",    "sku": "WM-100", "quantity": 3, "unitPrice": 19.99, "lineTotal": 59.97 } ] }
```

The workflow, stock handling and concurrency strategy are described in
[order-management-workflow.md](order-management-workflow.md).

### Dashboard

| Method | Route | Parameters |
|---|---|---|
| GET | `/dashboard/summary` | — |
| GET | `/dashboard/sales-overview` | `from`, `to` (required, `yyyy-MM-dd`, inclusive, at most 731 days), `groupBy` = `day` \| `week` \| `month` |
| GET | `/dashboard/recent-orders` | `limit` 1–50 (default 5) |
| GET | `/dashboard/top-products` | `limit` 1–50 (default 5), `rankBy` = `revenue` \| `quantity`, optional `from` and `to` |

See section 5 for the calculation rules.

## 4. Tax and money

- All amounts are `decimal` in C# and `decimal(18,2)` in SQL Server. `float` and `double` are never used.
- Input prices must have at most 2 decimals; the API rejects anything else instead of rounding silently.
- `LineTotal = UnitPrice × Quantity`. This is exact, because both factors have at most 2 decimals and an integer quantity.
- `Subtotal = Σ LineTotal`.
- `Tax = round(Subtotal × TaxRate, 2)`, with **midpoint values rounded away from zero** (commercial rounding).
  Tax is computed once per order, not per line, so it can't drift from the subtotal.
- `TotalAmount = Subtotal + Tax`.
- The tax rate is a single flat rate set by `Orders:TaxRate` (fraction from 0 to 1, default **0.10**), and is
  validated at startup. There are no per-product rates, jurisdictions or currencies.
- Clients never send amounts. Extra fields such as `unitPrice` or `totalAmount` are ignored, and the server
  computes everything from current product prices.

## 5. Dashboard calculations

| Figure | Rule |
|---|---|
| **Revenue** | Sum of `TotalAmount` for orders that are **Confirmed, Processing, Shipped or Delivered**. Pending orders aren't committed yet, and Cancelled orders never count. |
| Total orders | All orders, every status |
| Pending orders | Status `Pending` |
| Completed orders | Status `Delivered` |
| Cancelled orders | Status `Cancelled` |
| Customers and products | Total and active counts |
| Sales overview | Revenue and order count of revenue orders per UTC day, ISO week (Monday start) or calendar month. Periods with no sales are included as zeros, and the first and last periods are clipped to the requested range. |
| Top products | `SUM(Quantity)` and `SUM(LineTotal)` of order items in revenue orders, grouped by product, optionally within a date range |
| Recent orders | Newest orders of any status, including the customer's name |

All of this is aggregated in SQL Server (`COUNT`, `SUM`, `GROUP BY CAST(OrderDate AS date)`, `TOP`); no
orders are loaded into memory. The sales overview fetches at most one aggregated row per day (731 rows at
most), and rolls those up into weeks or months. The `IX_Orders_Status_OrderDate` index includes
`TotalAmount`, so revenue queries are answered from the index alone.

**Dates:** all timestamps are UTC. A date filter `from=2026-03-01&to=2026-03-31` means
`2026-03-01T00:00Z ≤ OrderDate < 2026-04-01T00:00Z`.

## 6. Error reference

| Status | When | Example `code` |
|---|---|---|
| 400 | Invalid input, unknown sort field, bad date range, unknown/inactive customer, product or category | (field errors), `validation_failed` |
| 401 | Missing, invalid or revoked token | — |
| 403 | Role lacks permission (e.g. Staff cancelling an order) | — |
| 404 | Resource not found | `product.not_found`, `order.not_found` |
| 405 | Unsupported method (e.g. `DELETE /products/{id}`) | — |
| 409 | Duplicate name/SKU/email, insufficient stock, invalid status transition, concurrent change, last-admin or self-lockout protection, customer with orders | `product.duplicate_sku`, `order.insufficient_stock`, `order.invalid_status_transition`, `order.concurrent_status_change`, `user.last_active_admin` |
| 429 | Rate limit on authentication endpoints | `rate_limit.exceeded` |

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Insufficient stock for 'KB-200': requested 4, available 3.",
  "status": 409,
  "code": "order.insufficient_stock",
  "traceId": "0HNQE73VPQKE0"
}
```

Unexpected errors return a generic 500 without exception details.
