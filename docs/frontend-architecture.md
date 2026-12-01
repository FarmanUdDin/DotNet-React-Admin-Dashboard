# AdminFlow — Frontend Architecture (Milestones 5–6)

React single-page application in `frontend/`, talking to the ASP.NET Core API from Milestones 1–4.
Milestone 5 built the foundation (session handling, layout, dashboard). Milestone 6 added the
management UI: forms, the order workflow and user administration (section 9).

## 1. Technology

| Area | Choice | Version |
|---|---|---|
| Build / dev server | Vite (Rolldown) | 8.4 |
| UI | React | 19.3 |
| Language | TypeScript, `strict` | 6.0 (the newest version supported by typescript-eslint) |
| Styling | Tailwind CSS v4 (`@tailwindcss/vite`, tokens in `@theme`) | 4.3 |
| Routing | react-router-dom (data router) | 7.18 |
| Server state | TanStack Query | 5.108 |
| HTTP | axios | 1.21 |
| Forms / validation | react-hook-form + zod + @hookform/resolvers | 7.92 / 4.6 / 7.0 |
| Charts | Recharts | 3.11 |
| Icons | lucide-react | 1.84 |
| Tests | Vitest + Testing Library + MSW + jsdom | 5.1 / 16.3 / 3.0 / 31 |
| Lint | ESLint 10 flat config, typescript-eslint `strictTypeChecked`, react-hooks, react-refresh | — |

There are no other UI libraries; the components in `src/components/ui` are built for this app.

## 2. Folder structure

```
frontend/
├── index.html, vite.config.ts, eslint.config.js, tsconfig*.json, .env.example
├── public/favicon.svg
└── src/
    ├── main.tsx, index.css            # entry; Tailwind design tokens
    ├── app/                           # App, providers, router, query-client
    ├── components/
    │   ├── ui/                        # Button, Field (Input/PasswordInput/Select/Textarea), Card,
    │   │                              # Badge, Table, Pagination, SearchInput, Dropdown, Dialog +
    │   │                              # ConfirmDialog, Feedback (Skeleton/EmptyState/ErrorState/
    │   │                              # Alert), Spinner, Toast
    │   └── shared/                    # BrandMark, ErrorBoundary, StatusPages (403/404), PageHeader,
    │                                  # DataTable, RowActions, DetailList, SearchPicker,
    │                                  # OrderStatusBadge
    ├── hooks/useListParams.ts         # URL-backed paging, search, sort and filters
    ├── features/
    │   ├── auth/                      # AuthProvider, RouteGuards, Can, usePermission, LoginPage,
    │   │                              # SetupPasswordPage, auth-api, permissions, schemas, types
    │   ├── dashboard/                 # api (queries), stat cards, chart, recent orders, top products
    │   ├── profile/                   # ProfilePage, ChangePasswordForm, schemas
    │   ├── categories/ products/      # api.ts (types, query keys, queries, mutations), schemas.ts,
    │   ├── customers/ orders/ users/  # components/ (form dialogs), pages/, *.test.tsx
    ├── layouts/                       # AppLayout, Sidebar, Topbar, Breadcrumbs, navigation config
    ├── services/
    │   ├── api/                       # api-client, api-error, auth-interceptor
    │   └── auth/                      # token-store, session (single-flight refresh)
    ├── types/api.ts                   # PagedResult, ProblemDetails, RoleName, OrderStatus
    ├── utils/                         # cn, format (currency, dates, UTC), form-errors
    └── test/                          # setup, MSW server, fixtures (test-only shapes), render helpers
```

Each feature owns its API module. Pages never call axios directly.

## 3. API contracts

The TypeScript types mirror the C# DTOs exactly (camelCase, enums as names, `DateOnly` as `yyyy-MM-dd`):

| Endpoint | Frontend usage |
|---|---|
| `POST /auth/login` `{ email, password }` → `AuthResponse` | `authApi.login` (no other fields are sent; a test asserts this) |
| `POST /auth/refresh` (cookie + `X-Requested-With`) → `AuthResponse` | `refreshSession()` |
| `POST /auth/logout` → 204 | `authApi.logout` |
| `GET /auth/me` → `UserResponse` | Profile page |
| `POST /auth/change-password` `{ currentPassword, newPassword, confirmNewPassword }` → 204 | ChangePasswordForm |
| `POST /auth/setup-password` `{ email, token, newPassword, confirmNewPassword }` → 204 | SetupPasswordPage (invitation links) |
| `GET /dashboard/summary`, `sales-overview`, `recent-orders`, `top-products` | Dashboard |
| `GET /categories` · `POST` · `PUT /{id}` · `PATCH /{id}/status` | Categories page and form; product category options |
| `GET /products` · `POST` · `PUT /{id}` · `PATCH /{id}/status` · `PATCH /{id}/stock` `{ quantityChange }` | Products page, form, stock dialog; order product picker |
| `GET /customers` · `GET /{id}` · `GET /{id}/orders` · `POST` · `PUT /{id}` · `PATCH /{id}/status` · `DELETE /{id}` | Customers list, details with order history; order customer picker |
| `GET /orders` (status, from, to filters) · `GET /{id}` · `POST` · `PATCH /{id}/status` `{ status }` | Orders list, details and status workflow, new order |
| `GET /users` (role, isActive filters) · `GET /roles` · `POST` · `PUT /{id}` · `PUT /{id}/roles` · `PATCH /{id}/status` · `POST /{id}/password-setup` | Users page, dialogs, invitation links |

Lists send `page`, `pageSize`, `search`, `sortBy` (only the API's whitelisted keys) and
`sortDirection`, and read `PagedResult<T>`. Every request body contains exactly the fields of the
matching C# request DTO, and several tests assert the exact JSON.

## 4. Authentication flow

```mermaid
sequenceDiagram
    participant B as Browser (React)
    participant V as Vite dev server (proxy)
    participant A as AdminFlow API
    Note over B: App start: status = loading
    B->>V: POST /api/v1/auth/refresh (cookie, X-Requested-With)
    V->>A: forwarded over HTTPS
    alt valid refresh cookie
        A-->>B: 200 AuthResponse + rotated cookie
        Note over B: token in memory, user in context → authenticated
    else no or invalid cookie
        A-->>B: 401
        Note over B: anonymous → /login (intended URL kept)
    end
    B->>A: POST /auth/login {email, password}
    A-->>B: 200 { accessToken, expiresAtUtc, user } + Set-Cookie (HttpOnly)
    B->>A: GET /orders  Authorization: Bearer <token>
    A-->>B: 401 (token expired)
    B->>A: POST /auth/refresh (one request for all waiting callers)
    A-->>B: 200 new token + rotated cookie
    B->>A: GET /orders (retried once)
```

### Token storage

| Secret | Where it lives | Why |
|---|---|---|
| Access token (15 min JWT) | A module variable in `services/auth/token-store.ts` | Never in localStorage, sessionStorage, cookies or React state. Storage dumps and other tabs can't read it, and a reload clears it. |
| Refresh token (7 days) | `__Secure-AdminFlow-RefreshToken` HttpOnly cookie, set by the API | JavaScript can't read it. Verified in the browser: `document.cookie` is empty. |

localStorage holds exactly one UI preference (whether the sidebar is collapsed) and nothing else.

### Session restore

On start-up, `AuthProvider` calls `refreshSession()` before deciding the user is signed out. While it
runs, every protected route shows "Restoring your session…", so a page reload never bounces a signed-in
user to `/login`.

### Refresh handling (`services/api/auth-interceptor.ts`, `services/auth/session.ts`)

The request interceptor adds `Authorization: Bearer <token>`, except for requests marked `skipAuth`
(login, refresh, logout).

When a response is 401:
1. If the request is marked `skipAuthRefresh` (the auth endpoints) or was already retried, the error is
   returned. This means a failed login never triggers a refresh, and a request can't loop.
2. Otherwise the interceptor calls `refreshSession()` and retries the original request **once** with
   the new token.
3. If the refresh fails, it calls `expireSession()`. That clears the token and the query cache, and the
   app shows `/login` with "Your session has ended".

**Single-flight:** `refreshSession()` keeps one in-flight promise. Five requests that all get 401 at
once share one refresh request, and so do React StrictMode's double effects. This matters because the
API treats two uses of the same refresh token as **token theft** and ends the session.

**Across tabs:** the refresh runs inside a Web Lock (`navigator.locks`, `adminflow-session-refresh`), so
two tabs never present the same cookie at the same moment. The second tab waits, then sends the
already-rotated cookie.

`403 Forbidden` is not treated as a session problem. It's passed through, and the page shows an error.

**Role changes:** every successful refresh publishes the returned user to `AuthProvider`. When an admin
changes someone's roles, the API invalidates their access token, and the next refresh brings the new
roles into the UI automatically.

### Logout

`POST /auth/logout` revokes the refresh token and clears the cookie. The frontend then clears the
in-memory token, the TanStack Query cache and the auth state, and goes to `/login`.

If the request **fails** (for example, the API is unreachable), the app still signs out locally but
shows a warning: "Signed out on this device only… the session could not be revoked." It never claims
a server-side logout that didn't happen. In that case the cookie may still be valid until it expires
(at most 7 days) or until the next successful logout.

### Password change

After `204`, the API has revoked every refresh token and rotated the security stamp. The UI ends the
local session and the login page explains why. The guard keeps `/profile` as the return destination.
Server validation errors (for example "The current password is incorrect.") are shown on the matching
field.

## 5. CSRF and the same-origin requirement

The API protects refresh and logout with:
1. a `SameSite=Strict` cookie,
2. a required `X-Requested-With: XMLHttpRequest` header, which `apiClient` sends on every request, and
3. `Origin` validation against `Cors:AllowedOrigins`, which includes `http://localhost:5173`.

**Why the browser calls `/api/v1` on its own origin:** `http://localhost:5173` →
`https://localhost:7083` is a different scheme, which browsers treat as a **cross-site** request. A
`SameSite=Strict` cookie is neither sent nor stored in that case, so refresh would always fail. The
browser therefore talks only to the Vite dev server, and Vite proxies `/api` to the API over HTTPS.
The backend's CSRF protections stay fully enabled.

The proxy keeps TLS validation **on** (`secure: true`). `npm run dev` starts Node with `--use-system-ca`,
so the ASP.NET Core development certificate trusted in the OS store is accepted. In production, serve
the SPA and the API from the same site (same host, or a reverse proxy) over HTTPS.

## 6. Routing and role-based navigation

| Route | Guard | Roles |
|---|---|---|
| `/login` | `GuestOnly` (signed-in users go to their intended page or `/dashboard`) | — |
| `/setup-password` | public (invitation links) | — |
| `/dashboard` | `RequireAuth` + `viewDashboard` | Admin, Manager, Staff |
| `/users` | `manageUsers` | Admin |
| `/products`, `/categories` | `manageProducts` | Admin, Manager |
| `/customers`, `/customers/:id` | `viewCustomers` | Admin, Manager, Staff |
| `/orders`, `/orders/new`, `/orders/:id` | `processOrders` | Admin, Manager, Staff |
| `/profile` | signed in | all |
| `*` | 404 page | — |

**Behaviour:**
- Anonymous users are redirected to `/login` with the original path and query string, and returned
  there after signing in.
- A route the role can't use renders the **403 Access denied** page, without calling the API.
- The sidebar shows only permitted entries (`layouts/navigation.ts`):
  - Admin: Dashboard, Users, Products, Categories, Customers, Orders, Reports (disabled, "Soon"), Profile.
  - Manager: Dashboard, Products, Categories, Customers, Orders, Profile.
  - Staff: Dashboard, Customers, Orders, Profile.

`features/auth/permissions.ts` mirrors the backend policies, for UX only. **The API is the security
boundary:** it enforces every policy independently, whatever the UI shows.

**Inside pages**, `<Can permission="…">` and `usePermission()` hide actions the role can't use:
- Staff see customers and their details, but not New, Edit, Deactivate or Delete (`manageCustomers`).
- Staff can create orders and move them forward, but never see Cancel (`manageOrders`).
- The order product picker uses `GET /products`, which Staff may read (`CanViewProducts`), even
  though the Products page itself is for Admin and Manager.

Breadcrumbs come from each route's `handle.title`.

## 7. Data fetching and errors

- **Query client** (`app/query-client.ts`):
  - Data stays fresh for 30 s, with no refetch on window focus.
  - Only network errors and 5xx are retried (twice); 4xx answers are final.
  - The cache is cleared on login, logout and session expiry, and never holds tokens.
- **Cancellation:** every query passes the TanStack `signal` to axios, so leaving a page cancels its
  requests.
- **Error normalization:** `services/api/api-error.ts` turns any failure into an `ApiError`:
  - `kind` is one of validation, unauthorized, forbidden, not-found, conflict, rate-limited, server,
    network, cancelled or unknown.
  - It carries a safe message, the API `code`, the `traceId`, camelCase `fieldErrors` and `Retry-After`.
  - For 5xx responses only a generic message is shown, never server details.
- **Where errors appear:** forms show field errors inline and form-level errors in an alert. Pages show
  `ErrorState` with a retry button. Notable actions such as sign-out use toasts. An `ErrorBoundary`
  around each page keeps navigation working if a page throws during rendering.
- **Honesty:** failed queries show an error state. Data is never replaced with placeholders or fake
  numbers.

## 8. Dashboard

All figures come from the four dashboard endpoints:
- **Six stat cards:** revenue (Confirmed to Delivered orders), total orders, customers, products,
  pending orders and completed orders.
- **Sales overview:** a Recharts area chart with 7-day, 30-day, 90-day (weekly) and 12-month (monthly)
  ranges. These are sent as inclusive UTC dates, matching the API's date semantics.
- **Recent orders and top products.**

Each section loads independently, with skeletons, an error state with retry, and an empty state.
Currency uses `Intl.NumberFormat` (display currency from `VITE_CURRENCY`, default USD; amounts are not
converted). Timestamps are shown in the viewer's time zone, and calendar dates in UTC.

## 9. Management UI (Milestone 6)

### Building blocks

| Component | Purpose |
|---|---|
| `Dialog` | Portal modal: `role="dialog"`, `aria-modal`, labelled by its title, focus trap, Escape and backdrop close (both blocked while saving), focus returned to the trigger |
| `ConfirmDialog` | Every destructive or state-changing action (deactivate, delete, status transitions). The app never uses `alert()` or `confirm()` |
| `DataTable` | Takes a query result. It handles the skeleton, error with retry, empty state, sortable headers with `aria-sort`, a caption, columns hidden on mobile, and pagination |
| `useListParams` | Page, search (debounced), sort and filters live in the URL query string, so lists are linkable and survive reloads. Changing a filter resets to page 1 |
| `PageHeader`, `RowActions`, `DetailList`, `SearchPicker` | Page title, actions and back link; per-row keyboard menu; definition lists; a searchable picker for the order form |
| `utils/form-errors.ts` | Maps ProblemDetails field errors and known error codes (for example `product.duplicate_sku`) onto react-hook-form fields. Anything else becomes a form-level alert |

### TanStack Query conventions

- Every feature `api.ts` exports a key factory, for example `productKeys.all / lists() / list(params)`,
  plus `queryOptions` builders, so pages and invalidation use the same keys.
- Lists use `placeholderData: keepPreviousData`, so paging doesn't flash a skeleton.
- Mutations invalidate everything they can affect:
  - A product change invalidates products, categories (product counts) and the dashboard.
  - Placing or changing an order invalidates orders, products (stock), customers (order counts) and
    the dashboard.
  - Order mutations also write the returned order into the detail cache.
- If an order status change fails, the order is refetched, so the page shows what the server holds.

### Feature notes

- **Products:**
  - SKU and price are validated on the client: price must be ≥ 0, have at most two decimals and stay
    within the database column's range.
  - Stock can't be edited in the product form. It changes through **Adjust stock**, which sends a
    relative `quantityChange` and previews the resulting stock.
  - Low-stock and out-of-stock badges are shown in the list.
- **Customers:**
  - The details page shows contact data and paged order history.
  - **Delete** is offered only when `orderCount` is 0, because the API rejects deletion otherwise.
    Customers with orders are deactivated instead.
- **Orders:**
  - Status buttons come only from the server's `allowedTransitions`, and Cancel is hidden from Staff.
    Every transition needs confirmation.
  - Subtotal, tax and totals are displayed exactly as the API returns them; the frontend never
    calculates them.
  - The new-order form sends only `{ customerId, notes, items: [{ productId, quantity }] }`. It warns
    when a quantity exceeds the stock it last saw, and the API makes the final decision.
- **Users:**
  - Creating a user sends no password. The API returns a one-time password-setup token, which the UI
    turns into an invitation link (`/setup-password?email=…&token=…`) shown once, with copy and expiry.
    **New invitation link** issues a fresh token.
  - You can't deactivate yourself or remove your own Admin role, and the API's last-administrator
    protection message is shown as returned.
- **Invitation page:** `/setup-password` is public. Email and token are prefilled from the link (the
  token field is hidden), the password policy matches the backend, and success leads to sign-in.

### Backend gaps (documented, not worked around)

| Missing in the API | UI consequence |
|---|---|
| Delete for categories, products, orders, users | Not offered; records are deactivated (orders cancelled) instead, by design |
| Product images | No image upload or display |
| Editing order lines after placement | Orders can't be edited; only their status changes |
| Reports endpoints | Reports stays a disabled "Soon" navigation entry |
| Sending invitation emails | The admin copies the link and shares it through a trusted channel |

## 10. Design system and accessibility

- **Tokens:** defined once in `src/index.css` (`@theme`): blue primary scale, navy sidebar colours,
  canvas, surface, line and ink neutrals, status colours, `radius-card` and `radius-control`,
  `shadow-card` and `shadow-popover`. Components use only these tokens.
- **Layout:**
  - A sidebar that collapses on desktop (the preference is remembered) and becomes an off-canvas
    drawer below `lg`, closing on Escape and on navigation.
  - A sticky top bar with the page title and an account menu.
  - A skip-to-content link.
- **Accessibility:**
  - Labelled inputs, with `aria-invalid` and `aria-describedby` for errors.
  - Visible `:focus-visible` outlines.
  - A keyboard-operable menu (arrow keys, Escape, focus return).
  - A password show/hide toggle that uses `aria-pressed`.
  - Live regions for toasts and record counts.
  - Reduced-motion support.
- **Responsive:** tables scroll horizontally inside their card, and secondary columns hide below `md`.
  The browser check found no horizontal page overflow at 375 px or 768 px, or at desktop width.

## 11. Not implemented

- **Reports:** shown as a disabled "Soon" entry (no API yet).
- **"Remember me":** not implemented. The session length is decided by the backend (an absolute 7-day
  refresh cookie), and a client-side toggle couldn't change it securely.
- The backend gaps listed in section 9.

## 12. Environment variables (`frontend/.env.example`)

| Variable | Default | Exposed to browser |
|---|---|---|
| `VITE_API_BASE_URL` | `/api/v1` | yes: a URL, never a secret |
| `VITE_CURRENCY` | `USD` | yes |
| `ADMINFLOW_API_PROXY_TARGET` | `https://localhost:7083` | no (dev server only) |

`VITE_*` values are compiled into the public bundle, so never put secrets in them. `.env` files are
git-ignored; only `.env.example` is committed.

## 13. Development and testing

```bash
cd frontend
npm install
npm run dev          # http://localhost:5173 (needs the API on https://localhost:7083)
npm run lint         # ESLint, zero warnings allowed
npm run type-check   # tsc -b (strict)
npm test             # Vitest + Testing Library + MSW (88 tests)
npm run test:coverage  # the same, with a coverage report in coverage/
npm run test:e2e     # Playwright against an isolated API and database (see docs/testing-and-quality-assurance.md)
npm run build        # type-check + production build to dist/
npm run preview      # serve the production build on http://localhost:4173
```

If the dev proxy reports a certificate error, trust the ASP.NET Core development certificate
(`dotnet dev-certs https --trust`). Never disable TLS validation instead.

**Tests:**
- MSW intercepts real axios requests, so the actual client, interceptors, providers, routes and pages
  run under test.
- Unmatched requests fail the test (`onUnhandledFrame: 'error'`).

| Area | Covered |
|---|---|
| `ApiError` | ProblemDetails mapping, field errors, 5xx sanitizing, Retry-After, network errors |
| Interceptors | Bearer header, skipAuth, CSRF header, refresh and retry once, single refresh for concurrent 401s, no loops, no refresh for auth endpoints or 403, token cleared on failed refresh |
| AuthProvider and guards | Session restore before rendering, redirect to `/login` and back with the query string, GuestOnly, 403 page, 404 page |
| Navigation | Exact sidebar entries for Admin, Manager and Staff; Reports disabled |
| Logout | API call with CSRF header, token and cache cleared; warning when the server is unreachable |
| Login form | Client validation, server error message, no duplicate submission, show/hide password, exact request body |
| Change password | Server field-error mapping; local sign-out with notice and return path |
| Dashboard | Skeleton → real figures, UTC range parameters, error state without fake numbers plus retry, empty states |
| Products | Search, category filter, sort and paging sent to the API (filters survive paging); form validation (required fields, negative price, two decimals, SKU format, no inactive categories); exact create body; 409 duplicate SKU on the SKU field; stock adjustment body and insufficient-stock error; confirm before deactivating; Staff gets 403 |
| Categories | Validation; duplicate name on the field; edit prefilled with exact PUT body; error state with retry after a network failure |
| Customers | Email and phone validation; Staff see no management actions; details, order history and breadcrumbs; confirmed delete only without orders; not-found state |
| Orders | Server totals shown verbatim; only `allowedTransitions` offered; Staff can't cancel; confirm then PATCH body; rejected transition shown; status and date filters; new-order validation and exact body; insufficient stock from the API keeps the form |
| Users | Self-protection (no self-deactivate, own Admin role locked); create without password and the exact invitation link; last-admin 409 message; API 403 shown as an error state |
| Invitation | Prefill from the link, password-policy validation, exact setup-password body, redirect to sign-in |
| Shared components | DataTable (loading, error and retry, empty, sort state, row actions, stale page), Pagination, Dialog (focus trap, Escape, focus return, busy), ConfirmDialog, OrderStatusBadge, EmptyState/ErrorState, toasts (live-region roles, dismiss, auto-dismiss) |

Test-only response shapes live in `src/test/fixtures.ts`. The application itself contains no mock data.
