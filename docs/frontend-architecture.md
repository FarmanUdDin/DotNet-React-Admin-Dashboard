# AdminFlow — Frontend Architecture (Milestone 5)

React single-page application in `frontend/`, talking to the ASP.NET Core API from Milestones 1–4.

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
    │   ├── ui/                        # Button, Field (Input/PasswordInput/Select), Card, Badge,
    │   │                              # Table, Pagination, SearchInput, Dropdown, Feedback
    │   │                              # (Skeleton/EmptyState/ErrorState/Alert), Spinner, Toast
    │   └── shared/                    # BrandMark, ErrorBoundary, StatusPages (403/404),
    │                                  # ResourceListPage, list-filters, OrderStatusBadge
    ├── features/
    │   ├── auth/                      # AuthProvider, RouteGuards, LoginForm/LoginPage,
    │   │                              # auth-api, auth-context, permissions, schemas, types
    │   ├── dashboard/                 # api (queries), StatCards, SalesOverviewChart,
    │   │                              # RecentOrdersCard, TopProductsCard, DashboardPage
    │   ├── profile/                   # ProfilePage, ChangePasswordForm, schemas
    │   └── users | products | categories | customers | orders/pages/   # read-only lists
    ├── layouts/                       # AppLayout, Sidebar, Topbar, navigation config
    ├── services/
    │   ├── api/                       # api-client, api-error, auth-interceptor
    │   └── auth/                      # token-store, session (single-flight refresh)
    ├── types/api.ts                   # PagedResult, ProblemDetails, RoleName, OrderStatus
    ├── utils/                         # cn, format (currency, dates, UTC helpers)
    └── test/                          # setup, MSW server, render helpers
```

Feature folders only contain what exists. The management pages for users, products, categories,
customers and orders are read-only lists in this milestone (see section 10).

## 3. API contracts

The TypeScript types mirror the C# DTOs exactly (camelCase, enums as names, `DateOnly` as `yyyy-MM-dd`):

| Endpoint | Frontend usage |
|---|---|
| `POST /auth/login` `{ email, password }` → `AuthResponse` | `authApi.login` (no other fields are sent; a test asserts this) |
| `POST /auth/refresh` (cookie + `X-Requested-With`) → `AuthResponse` | `refreshSession()` |
| `POST /auth/logout` → 204 | `authApi.logout` |
| `GET /auth/me` → `UserResponse` | Profile page |
| `POST /auth/change-password` `{ currentPassword, newPassword, confirmNewPassword }` → 204 | ChangePasswordForm |
| `GET /dashboard/summary`, `sales-overview`, `recent-orders`, `top-products` | Dashboard |
| `GET /users`, `/products`, `/categories`, `/customers`, `/orders` → `PagedResult<T>` | List pages |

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
| `/dashboard` | `RequireAuth` + `viewDashboard` | Admin, Manager, Staff |
| `/users` | `manageUsers` | Admin |
| `/products`, `/categories` | `manageProducts` | Admin, Manager |
| `/customers` | `viewCustomers` | Admin, Manager, Staff |
| `/orders` | `processOrders` | Admin, Manager, Staff |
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

## 9. Design system and accessibility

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

## 10. Not implemented in this milestone

- **Create, edit and status actions** for users, products, categories, customers and orders. The lists
  are read-only for now; the forms and order workflows belong to Milestone 6, and the APIs already exist.
- **Reports:** shown as a disabled "Soon" entry.
- **"Remember me":** not implemented. The session length is decided by the backend (an absolute 7-day
  refresh cookie), and a client-side toggle couldn't change it securely.
- **Modal, ConfirmDialog and Textarea components:** not built yet, because nothing uses them; Milestone 6
  will add them with the forms.

## 11. Environment variables (`frontend/.env.example`)

| Variable | Default | Exposed to browser |
|---|---|---|
| `VITE_API_BASE_URL` | `/api/v1` | yes: a URL, never a secret |
| `VITE_CURRENCY` | `USD` | yes |
| `ADMINFLOW_API_PROXY_TARGET` | `https://localhost:7083` | no (dev server only) |

`VITE_*` values are compiled into the public bundle, so never put secrets in them. `.env` files are
git-ignored; only `.env.example` is committed.

## 12. Development and testing

```bash
cd frontend
npm install
npm run dev          # http://localhost:5173 (needs the API on https://localhost:7083)
npm run lint         # ESLint, zero warnings allowed
npm run type-check   # tsc -b (strict)
npm test             # Vitest + Testing Library + MSW (39 tests)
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
