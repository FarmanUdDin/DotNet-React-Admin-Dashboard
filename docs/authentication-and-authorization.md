# AdminFlow — Authentication and Authorization

Milestone 3 adds JWT access tokens, rotating HttpOnly-cookie refresh tokens, role-based
authorization policies, CSRF protection and rate limiting on top of the ASP.NET Core Identity
model from Milestone 2.

## 1. Architecture

```mermaid
flowchart LR
    subgraph API["AdminFlow.API"]
        AC[AuthController]
        JB[JWT bearer handler<br/>+ OnTokenValidated]
        CS[RequireCsrfHeader filter]
        RL[Rate limiter]
        POL[Authorization policies]
        CK[RefreshTokenCookie]
    end
    subgraph APP["AdminFlow.Application"]
        IAS[IAuthService]
        IUSV[IUserSessionValidator]
        DTO[DTOs + AuthErrors + Result]
    end
    subgraph INF["AdminFlow.Infrastructure"]
        AS[AuthService]
        JTS[JwtTokenService]
        RTS[RefreshTokenService]
        USV[UserSessionValidator]
        UM[UserManager / Identity]
        DB[(SQL Server)]
    end
    AC --> IAS --> AS
    AS --> UM --> DB
    AS --> JTS
    AS --> RTS --> DB
    JB --> IUSV --> USV --> DB
    AC --> CK
```

| Layer | Responsibility |
|---|---|
| Domain | `RefreshToken` entity (family, rotation, revocation reason) and `RefreshTokenRevocationReason`. No ASP.NET Core or JWT dependencies. |
| Application | `IAuthService`, `IUserSessionValidator`, request/response DTOs with DataAnnotations validation, `AuthErrors`, and the `Result`/`Error` types. |
| Infrastructure | `AuthService` (Identity `UserManager`), `JwtTokenService`, `RefreshTokenService`, `UserSessionValidator`, and options with startup validation. |
| API | `AuthController`, JWT bearer setup, the refresh-token cookie, the CSRF filter, authorization policies, rate limiting, ProblemDetails mapping and Swagger. |

The authentication use cases are implemented in Infrastructure because they depend on
the ASP.NET Core Identity types (`ApplicationUser`, `UserManager`), which live there.
Validation uses DataAnnotations on the DTOs (`[Required]`, `[EmailAddress]`, `[Compare]`, length
limits) through `[ApiController]`. The Identity password policy is enforced by `UserManager`.
No extra validation library is needed.

## 2. Endpoints

| Method | Route | Auth | CSRF header | Rate limit | Success |
|---|---|---|---|---|---|
| POST | `/api/v1/auth/register` | anonymous | — | `auth-register` | 201 `UserResponse` |
| POST | `/api/v1/auth/login` | anonymous | — | `auth-login` | 200 `AuthResponse` + cookie |
| POST | `/api/v1/auth/refresh` | refresh cookie | required | `auth-refresh` | 200 `AuthResponse` + rotated cookie |
| POST | `/api/v1/auth/logout` | refresh cookie | required | `auth-refresh` | 204, cookie cleared |
| GET | `/api/v1/auth/me` | Bearer | — | — | 200 `UserResponse` |
| POST | `/api/v1/auth/change-password` | Bearer | — | `auth-login` | 204, cookie cleared |

All authentication responses send `Cache-Control: no-store`. Errors are RFC 9457 ProblemDetails
(`application/problem+json`) with a stable `code` extension and a `traceId`.

| Situation | Status | `code` |
|---|---|---|
| Invalid input | 400 | (validation errors per field) |
| Password policy failure | 400 | `auth.password_policy` |
| Wrong current password | 400 | `auth.incorrect_password` |
| Unknown email / wrong password / locked out | 401 | `auth.invalid_credentials` (same message for all three) |
| Invalid, expired or logged-out refresh token | 401 | `auth.invalid_refresh_token` |
| Reused (already rotated) refresh token | 401 | `auth.refresh_token_reused` |
| Missing, invalid or revoked access token | 401 | (empty challenge rendered as ProblemDetails) |
| Inactive account (only after a correct password) | 403 | `auth.account_inactive` |
| Registration disabled | 403 | `auth.registration_disabled` |
| Insufficient permissions | 403 | — |
| CSRF check failed | 403 | `csrf.missing_header`, `csrf.untrusted_origin` |
| Duplicate email | 409 | `auth.duplicate_email` |
| Rate limit exceeded | 429 + `Retry-After` | `rate_limit.exceeded` |

Unhandled exceptions become a generic 500 ProblemDetails. Stack traces and exception messages
are never returned.

## 3. JWT configuration

| Key | Default | Notes |
|---|---|---|
| `Jwt:Issuer` | `AdminFlow.API` | Validated |
| `Jwt:Audience` | `AdminFlow.Client` | Validated |
| `Jwt:SigningKey` | — (**secret**) | Base64, at least 32 bytes (256 bits). Never in appsettings. |
| `Jwt:AccessTokenExpirationMinutes` | 15 | 1–60 |
| `Jwt:ClockSkewSeconds` | 30 | Tolerance for clock drift |

The options are validated at startup (`ValidateOnStart`). The API refuses to start if the key is
missing, isn't Base64, or is shorter than 256 bits, and the error message explains how to set it.
EF Core tools and the `--seed` command don't start the web host, so they work without a key.

**Signing and validation:**
- Tokens are signed with HMAC-SHA256, and the validator accepts only `HS256`.
- Signature, issuer, audience and lifetime are all validated. Signed tokens and an expiry are required.
- `MapInboundClaims = false` keeps the claim names short and unambiguous, with `RoleClaimType = "role"` and `NameClaimType = "sub"`.

**Claims:**

| Claim | Value |
|---|---|
| `sub` | User id (Guid) |
| `email` | User email |
| `role` | One entry per Identity role (JSON array), with no duplicates |
| `jti` | Unique token id |
| `iat`, `nbf`, `exp` | Issued at, not before, expiry |
| `sst` | 128-bit SHA-256 fingerprint of the Identity security stamp (the stamp itself is never exposed) |
| `iss`, `aud` | Issuer and audience |

### Per-request session validation

After the signature and lifetime checks, `OnTokenValidated` calls `IUserSessionValidator`, which runs
one primary-key query (`SELECT IsActive, SecurityStamp FROM Users WHERE Id = @sub`). The request is
rejected with **401** when:

- the user was deleted or **deactivated**, or
- the security stamp changed, which happens after a **password change**. This means existing access
  tokens are invalidated immediately, not only when they expire.

**Cost:** one indexed lookup per authenticated request. That's negligible at this scale, and correctness
is worth more than avoiding it. If it ever becomes a bottleneck, a short-lived (for example 30-second)
cache keyed by user id is the next step. It would only delay deactivation by the cache duration.

Role changes do not rotate the security stamp, so new roles show up in the next access token,
at most 15 minutes later. User management (Milestone 4) should call `UpdateSecurityStampAsync`
when it changes roles, so the change takes effect immediately.

## 4. Registration

- **Configurable** with `Registration:Enabled`. It defaults to `false` in `appsettings.json`, since accounts
  in an admin dashboard are normally created by an administrator, and is `true` in
  `appsettings.Development.json`. When disabled, the endpoint returns 403 `auth.registration_disabled`.
- New users always get the **Staff** role. `RegisterRequest` has no role property, and unknown JSON
  properties such as `"roles": ["Admin"]` are ignored. A test covers this.
- Accounts are created with `UserManager.CreateAsync`, which hashes the password with Identity's
  PBKDF2 hasher. User creation and role assignment run in one database transaction.
- A duplicate email returns 409. This inevitably reveals that an account exists, which is the usual
  trade-off for self-registration; the registration rate limit keeps probing slow. Disable registration
  if that matters.

## 5. Login

1. `UserManager.FindByEmailAsync` looks up the user by normalized email.
2. Unknown email, a locked-out account and a wrong password all return the **same 401 response**.
   For unknown emails and locked accounts, the password hasher still runs against a dummy hash, so
   response times don't reveal which case applies either.
3. A wrong password increments `AccessFailedCount`. Identity lockout then applies:
   **5 failures lock the account for 15 minutes**.
4. An inactive account is reported (403) only after the correct password was supplied.
5. On success: the failure count is reset, an access token is issued, and a new refresh-token family
   is started, with only its hash saved. The raw refresh token goes into the cookie.

Passwords, raw refresh tokens and token hashes are never logged. Failed sign-ins are logged with the
user id when the account exists, never with the password.

## 6. Refresh tokens

### Generation and storage

- 64 bytes from `RandomNumberGenerator` (512 bits), encoded as Base64Url (86 characters).
- Only `SHA-256(token)` is stored, as 64 uppercase hex characters, in `RefreshTokens.TokenHash`, which
  has a unique index. The token is already high-entropy random data, so a fast unsalted hash is the right
  choice: there is nothing to brute-force, and lookup is an indexed equality match on the hash.
- Lifetime: `RefreshToken:LifetimeDays` (default **7**, maximum 90). It is **absolute**: rotation does not
  extend it, so a session always ends 7 days after sign-in.

### Schema changes (migration `AddRefreshTokenFamilyAndRevocationReason`)

| Change | Why |
|---|---|
| `FamilyId uniqueidentifier NOT NULL` + index | Groups every token rotated from one sign-in, so reuse revokes exactly that session |
| `RevocationReason nvarchar(32) NULL` | `Rotated`, `Logout`, `ReuseDetected`, `PasswordChanged`, `UserInactive`, for auditing and reuse decisions |
| `RevokedAt` marked as a concurrency token (model only) | Revocation becomes `UPDATE ... WHERE Id = @id AND RevokedAt IS NULL` |

The migration is additive only: no columns were dropped and no data was rewritten.

### Rotation (`POST /refresh`)

```mermaid
sequenceDiagram
    participant B as Browser
    participant A as API
    participant D as SQL Server
    B->>A: POST /refresh (cookie, X-Requested-With)
    A->>D: SELECT token WHERE TokenHash = SHA256(cookie)
    alt not found / expired / revoked by logout etc.
        A-->>B: 401 invalid_refresh_token, clear cookie
    else revoked by rotation (reuse!)
        A->>D: revoke all active tokens in the family
        A-->>B: 401 refresh_token_reused, clear cookie
    else user inactive
        A->>D: revoke all of the user's tokens
        A-->>B: 401
    else active
        A->>D: one transaction: UPDATE old SET RevokedAt WHERE RevokedAt IS NULL; INSERT successor
        A-->>B: 200 new access token + rotated cookie
    end
```

### Reuse detection

If a token that was already **rotated** is presented again, two parties hold the same session
(for example, after cookie theft). Every active token in that **family** is revoked with reason
`ReuseDetected`, the request is rejected, and a security event is logged:

```
SECURITY: revoked refresh token {TokenId} was presented again for user {UserId}.
Token family {FamilyId} revoked ({RevokedCount} active tokens). The user must sign in again.
```

Only ids are logged, never tokens or hashes. The user's other sessions (other families) are not affected.
Tokens revoked for other reasons (logout, password change, deactivation) belong to sessions that are
already over. They are rejected quietly, without raising a false theft alarm.

### Concurrency

Revoking the old token is guarded by the `RevokedAt` concurrency token. If two requests rotate the same
token at the same time, the database lets exactly one `UPDATE` affect the row. The other gets a
`DbUpdateConcurrencyException`, and that request is **treated as reuse**: the family is revoked and it
returns 401.

**Verified on SQL Server:** 4 parallel refresh requests with the same cookie gave **1 × 200 and 3 × 401**.

Because of this strict rule, the frontend must make sure only **one refresh request is in flight at a
time**. See section 12.

## 7. Cookie settings

| Attribute | Value |
|---|---|
| Name | `__Secure-AdminFlow-RefreshToken` (the prefix makes browsers require `Secure`) |
| `HttpOnly` | yes: JavaScript can never read it |
| `Secure` | yes, always (browsers accept Secure cookies on `http://localhost`) |
| `SameSite` | `Strict` (configurable: `RefreshToken:Cookie:SameSite`) |
| `Path` | `/api/v1/auth`: not sent to any other endpoint |
| `Domain` | not set (host-only) |
| `Expires` | the token's absolute expiry |

The refresh token is never returned in a response body, and must never be stored in `localStorage`,
`sessionStorage` or a JavaScript-readable cookie.

## 8. CSRF protection

Refresh and logout are authenticated by a cookie, so they are protected in three layers:

1. **`SameSite=Strict`**: browsers don't send the cookie on cross-site requests at all.
2. **Required custom header** `X-Requested-With: XMLHttpRequest`. HTML forms and simple cross-site
   requests cannot set it, and a cross-origin script can only send it after a CORS preflight, which is
   granted only to `Cors:AllowedOrigins`.
3. **Origin validation**: if an `Origin` header is present, it must be the API's own origin or one of
   `Cors:AllowedOrigins`. Otherwise the request gets 403.

Endpoints that use Bearer tokens (`/me`, `/change-password`) are not exposed to CSRF, because browsers
never attach the `Authorization` header automatically. ASP.NET Core antiforgery tokens would add a
token-fetch round trip without adding protection on top of the measures above, so they are not used.

## 9. Logout

`POST /logout` reads the cookie, hashes it, and revokes the matching token if it is active
(reason `Logout`). It always clears the cookie and always returns 204, including when the cookie is
missing or the token is already invalid.

**The access token is not revoked by logout.** It stays valid until it expires (at most 15 minutes).
The frontend discards it from memory. A **password change** does invalidate access tokens immediately,
through the security-stamp check.

## 10. Password change

`POST /change-password` (Bearer) takes `currentPassword`, `newPassword` and `confirmNewPassword`.
`UserManager.ChangePasswordAsync` verifies the current password, enforces the password policy,
re-hashes the password and rotates the security stamp.

In the same database transaction, **every refresh token of the user is revoked** (`PasswordChanged`).
Every existing access token fails its next request, because the `sst` claim no longer matches. The
response clears the cookie, and the user signs in again with the new password. The user id always
comes from the validated token, never from the request body.

## 11. Roles and authorization policies

Roles are seeded in Milestone 2: `Admin`, `Manager`, `Staff`. Endpoints reference **policy names**
(`AdminFlow.API.Authorization.AuthorizationPolicies`), so the mapping from roles to permissions lives
in one place:

| Policy | Admin | Manager | Staff |
|---|:-:|:-:|:-:|
| `CanManageUsers` (users and roles) | ✅ | | |
| `CanManageProducts` (products and categories) | ✅ | ✅ | |
| `CanManageCustomers` | ✅ | ✅ | |
| `CanViewCustomers` | ✅ | ✅ | ✅ |
| `CanManageOrders` | ✅ | ✅ | |
| `CanProcessOrders` (permitted order workflow) | ✅ | ✅ | ✅ |
| `CanViewDashboard` | ✅ | ✅ | ✅ |
| `CanViewReports` | ✅ | ✅ | |

- **Secure by default:** the fallback policy requires an authenticated user on every endpoint without
  `[AllowAnonymous]`. Only register, login, refresh, logout and the health endpoints are anonymous.
  Swagger is served by middleware in Development only.
- Unauthenticated requests get 401, and authenticated requests without permission get 403.
- No endpoint lets a user change their own roles. Only `CanManageUsers` (Admin) will manage roles in Milestone 4.
- Inactive users are rejected on login, on refresh and on every authenticated request.
- Business endpoints arrive in Milestone 4. Until then, the policies are verified through a test-only
  probe controller (`tests/AdminFlow.API.Tests/Support/AuthorizationProbeController.cs`) that is never
  part of the API.

## 12. Rate limiting

ASP.NET Core rate limiting middleware applies fixed windows **per client IP** (configurable under `RateLimiting`):

| Policy | Endpoints | Default |
|---|---|---|
| `auth-login` | login, change-password | 20 requests / 60 s |
| `auth-register` | register | 5 requests / 15 min |
| `auth-refresh` | refresh, logout | 30 requests / 60 s |

When a limit is exceeded, the API returns 429 ProblemDetails with a `Retry-After` header. Requests are
not queued.

- The limits are deliberately generous, so many users behind one shared NAT address are not locked out.
  Per-account brute force is stopped by the **Identity lockout**, which rate limiting does not replace.
- Behind a reverse proxy, configure `ForwardedHeaders` so `RemoteIpAddress` is the real client address.
  Otherwise all clients share one bucket.
- The limiters are in-memory, per instance. Scaling out would need a distributed limiter.

## 13. CORS

The `FrontendPolicy` CORS policy:
- Uses **explicit origins** from `Cors:AllowedOrigins` (`http://localhost:5173` in Development, none by default).
  Wildcards are rejected at startup.
- Uses `AllowCredentials()` and never `AllowAnyOrigin`.
- Allows the methods `GET, POST, PUT, PATCH, DELETE, OPTIONS`.
- Allows the headers `Content-Type, Authorization, Accept, X-Requested-With`.
- Caches the preflight response for 10 minutes.

## 14. Frontend integration (Milestone 5)

1. **Login:** `POST /api/v1/auth/login` with `{ email, password }`.
2. Keep `accessToken` and `expiresAtUtc` **in memory only** (for example, a React context). Don't persist them.
3. The refresh token arrives as an HttpOnly cookie. JavaScript never sees it.
4. Send `Authorization: Bearer <accessToken>` on API calls.
5. **Refresh** shortly before expiry, or after a 401: `POST /api/v1/auth/refresh` with
   `credentials: 'include'` and the header `X-Requested-With: XMLHttpRequest`. Replace the in-memory
   token with the new one.
   - Use a **single in-flight refresh** (share one promise between concurrent callers). Two parallel
     refreshes with the same cookie are treated as reuse and end the session.
6. On page load, call refresh once to restore the session from the cookie.
7. **Logout:** `POST /api/v1/auth/logout` (same headers), then drop the in-memory token.
8. Never try to read the refresh cookie from JavaScript.

**Recommended local setup:** proxy `/api` from the Vite dev server (`http://localhost:5173`) to
`https://localhost:7083`, so the browser sees a single origin. This sidesteps CORS and works with
`SameSite=Strict`. Calling `https://localhost:7083` directly from `http://localhost:5173` is cross-site
under schemeful same-site rules (different schemes), so browsers would not send a Strict cookie.

```ts
// vite.config.ts (Milestone 5)
server: { proxy: { '/api': { target: 'https://localhost:7083', changeOrigin: true, secure: false } } }
```

In production, serve the SPA and the API from the same site (for example `app.example.com` and
`api.example.com`, or one host), over HTTPS.

## 15. Local development secrets

The signing key is a secret. Generate a random 384-bit key and store it in user secrets without
displaying it (run from `backend/`).

PowerShell:

```powershell
dotnet user-secrets set "Jwt:SigningKey" ([Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))) --project src/AdminFlow.API
```

Git Bash:

```bash
dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 48)" --project src/AdminFlow.API
```

For production, set the `Jwt__SigningKey` environment variable or use a secret store such as Azure Key Vault.
Rotating the key invalidates every outstanding access token. Refresh tokens are unaffected, so users
get a new access token on their next refresh.

Other secrets in user secrets:

| Key | Purpose |
|---|---|
| `AdminSeed:Email`, `AdminSeed:Password` | Initial administrator (Milestone 2 seeding) |
| `ConnectionStrings:DefaultConnection` | Only if your SQL Server instance differs from `.\SQLEXPRESS` |

## 16. Testing in Swagger

1. Run the API (`https` profile) and open https://localhost:7083/swagger.
2. `POST /api/v1/auth/login`, then copy `accessToken`.
3. Click **Authorize** and paste the token (without `Bearer `).
4. Call `GET /api/v1/auth/me`.
5. For `refresh` and `logout`, Swagger UI sends the cookie automatically because it is same-origin.
   The `X-Requested-With` field is pre-filled with `XMLHttpRequest`.

## 17. Known limitations

- Access tokens are not revoked on logout (they expire within 15 minutes). A password change or
  deactivation does block them immediately.
- Strict reuse handling means concurrent refreshes from several tabs end the session. The frontend
  must serialize refresh (section 14).
- Expired and revoked refresh-token rows are kept for auditing. A cleanup job is planned for Milestone 7.
- Rate limiting is per instance and per IP.
