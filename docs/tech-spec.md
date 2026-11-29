# Technical Specification — ERPKalagee

> Per-feature technical design. Stack rationale lives in `SystemDesign.md`; link to it, do not repeat it.
> Owned by the `tech-spec` skill. Every item traces to one or more `REQ-*` IDs.
> Scope: **PH-1 only**. MS-1.1 (WB-1.1.1 to WB-1.1.5) in full detail; MS-1.2 to MS-1.4 at item level (full detail is written at each milestone's G2 after reading the real code). The stock engine (TS-017) has its full design now because it is the riskiest part.
> Binding decisions: SD-100 (clean layers), SD-101 (application services, FluentValidation, no CQRS, no mediator), SD-103 (EF Core + Npgsql, `AsNoTracking` reads), SD-104 (every query names its index), SD-105 (tenancy), SD-106 (stock engine), SD-107 (REST `/v1`, RFC 7807, bounded paging, idempotency keys), SD-110 (Serilog, global handler, health, rate limiting, audit).

## 1. Feature design

### Conventions used by every item (apply them; items below only state deviations)
- **Layers (SD-100):** `src/Kalgee.Api` (minimal-API route groups per feature, endpoint filters, DI root), `src/Kalgee.Application` (one application service per feature, e.g. `StaffService`, request/response DTOs, FluentValidation validators, interfaces such as `IAppDbContext`, `IEmailSender`, `IFileStorage`, `IClock`), `src/Kalgee.Domain` (entities, value objects such as `Gstin`, `Pan`, `Quantity`, domain rules, no framework references), `src/Kalgee.Infrastructure` (EF Core `AppDbContext`, interceptors, Npgsql, SMTP, file storage, JWT), `src/Kalgee.Migrations` (EF migrations assembly). Pattern per use case: **application service method** called by one thin endpoint (SD-101).
- **API (SD-107):** all business routes under `/v1`; camelCase JSON; RFC 7807 problem details with `type = urn:kalgee:problem:<code>`, `code`, `traceId`, and `errors` (field → messages) for validation. Status use: 400 validation, 401 unauthenticated, 403 forbidden, 404 not found (also for other tenants' ids), 409 conflict (uniqueness, stale `version`, idempotency in progress, stock busy), 413/415 upload limits, 422 business rule refused, 429 throttled.
- **Paging (one standard, SD-107, listing §14.4):** query `page` (default 1), `pageSize` (default 25, max 100; above max → 400), `sort` (whitelisted fields, `-` prefix for descending), `q` (search). Response `{ items, page, pageSize, totalCount, hasNextPage }`. Append-only logs (audit, ledger, notifications) also require a date range (default last 30 days, max 366 days) so offsets stay small. Field selection (`fields=`) is offered only where payloads are large (product and stock lists, MS-1.4).
- **Idempotency (SD-107, REQ-NFR-009):** every `POST` that creates a resource accepts header `Idempotency-Key` (UUID). It is **required** on stock postings, approvals and payments (MS-1.2 to MS-1.4), optional elsewhere. Stored in `idempotency_keys` scoped per user; same key + same request hash → the stored status and body are replayed; same key + different body → 422 `idempotency-key-reused`; first call still running → 409 `idempotency-in-progress`. Retention 7 days (covers a weekend offline exhibition in PH-6).
- **Optimistic concurrency on edits:** every editable entity exposes `version` (PostgreSQL `xmin` mapped as EF concurrency token). `PATCH`/`PUT` must send it; stale → 409 `conflict-version`.
- **Time:** server stamps `created_at`/`updated_at` (UTC `timestamptz`) through `IClock`; client-sent times are stored only as `device_created_at` where an operation allows it (PH-6 readiness). Dates without time (expiry, manufacturing) are `date`, evaluated in the company timezone.
- **Types and names (SD-104):** snake_case tables and columns (EFCore.NamingConventions), `uuid` keys generated in the app as UUID v7 (time-ordered), money `numeric(18,2)`, unit cost `numeric(18,4)`, quantity `numeric(18,3)`, status columns `text` + `CHECK` (no PostgreSQL enums, easier migrations), `created_at, created_by, updated_at, updated_by` on every table. Index names `ix_<table>_<cols>`, unique `ux_<table>_<cols>`, `company_id` first in tenant indexes.
- **Tenancy (SD-105):** tenant tables implement `ITenantOwned` (`company_id uuid not null`). Section TS-001 describes the filter and the guard.
- **Mobile readiness (listing §14.4, REQ-NFR-009):** `/v1` only, no breaking change inside `v1`; device-aware sessions and push tokens (TS-002); bounded paging; idempotent creates; problem details; server-stamped times. Minimum supported app version: none yet (first app release is PH-6); sessions record `appVersion` so a minimum can be enforced later without a contract change.

### TS-001 [IMPLEMENTED 2026-11-15 12:30] @PH-1 @WB-1.1.1 Solution skeleton, tenancy base, platform plumbing and API conventions
- Implements: REQ-NFR-001, REQ-NFR-004, REQ-NFR-009, REQ-NFR-011
- Components touched: backend, frontend (`apps/admin` shell, see UI scope), local run kit, CI
- Technical flow:
  1. Solution `Kalgee.sln` with the four layer projects plus `Kalgee.Migrations`; tests in `tests/Kalgee.UnitTests`, `tests/Kalgee.IntegrationTests` (WebApplicationFactory + Testcontainers PostgreSQL), `tests/Kalgee.ArchitectureTests` (layer rules, SD-100). `Directory.Build.props`: nullable, `TreatWarningsAsErrors`, analyzers; `.editorconfig`.
  2. Request pipeline order: forwarded headers → Serilog request logging → global exception handler (problem details) → HTTPS redirection/HSTS (non-Development) → security headers → CORS (allow-list) → rate limiter → authentication → **session check** (TS-002) → **tenant resolution** → authorization → endpoint filters (validation, idempotency) → endpoint.
  3. **Tenant resolution:** `ITenantContext` (scoped) is filled from the access token: `cid` claim for company users; for the Super Admin the `cid` of an impersonation token (TS-006) or none. Anonymous requests have no tenant.
  4. **Global query filter:** `AppDbContext.OnModelCreating` registers `HasQueryFilter(e => e.CompanyId == _tenant.CompanyId)` for every `ITenantOwned` type by convention (no per-entity opt-in, so a new table cannot forget it). With no tenant in the context, tenant queries throw `TenantContextMissingException` (fail closed) instead of returning everything.
  5. **Cross-tenant guard:** a `SaveChangesInterceptor` sets `company_id` on added `ITenantOwned` entities from the context (client values ignored) and throws `CrossTenantWriteException` if a modified or deleted entity's `company_id` differs from the context. `IgnoreQueryFilters()` is allowed only in an allow-list of classes (auth lookup, platform services, jobs); an architecture test fails on any other use.
  6. Referenced ids in requests (role ids, file ids, later category or unit ids) are always resolved through the filtered `DbSet`, so another company's id resolves to "not found".
  7. Plumbing: Serilog (JSON console sink, enrich with `traceId`, `userId`, `companyId`; destructuring policy masks properties named like password, token, secret, key, otp); `GET /health` (unversioned, DB check, 200/503); OpenAPI: `docs/api-contract.yaml` is the contract; the generated document is compared with it by a contract test; the TypeScript client for `apps/admin` is generated from the contract (`openapi-typescript` + `openapi-fetch`).
  8. Run kit: `docker-compose.dev.yml` with PostgreSQL 17 and Mailpit (dev mail catcher), `.env.example` with dev-only values; `start.cmd` (run-kit) starts the database, applies migrations, runs the API and the admin app; Vite proxies `/v1` to the API so the browser stays same-origin in development.
  9. CI (`.github/workflows/ci.yml`): restore, build `-warnaserror`, `dotnet format --verify-no-changes`, tests (Docker available on the GitHub runner), `npm ci`, lint, `tsc --noEmit`, Vitest, build, Playwright smoke, `dotnet list package --vulnerable`, `npm audit --audit-level=high`, gitleaks secret scan. No deploy job.
- Data model changes: base entity (`id`, `company_id` for tenant tables, audit columns, `xmin` version); `companies` stub (`id`, `name`, `status`, audit columns); `idempotency_keys`; see section 3.
- Error handling and edge cases: unhandled exception → 500 `internal-error` with `traceId` only (no stack trace outside Development); DB down → `/health` 503; malformed JSON → 400; unknown query parameter values (sort field) → 400.
- Open risks: Docker and a current .NET SDK are missing on the developer machine (intake §7); WB-1.1.1 cannot pass its acceptance without them. Hallmark lint availability is assumed (UI scope).

### TS-002 [IMPLEMENTED 2026-11-28 19:49] @PH-1 @WB-1.1.2 Authentication, tokens, device sessions and password recovery
- Implements: REQ-002, REQ-003, REQ-NFR-002, REQ-NFR-009
- Components touched: backend (`AuthService`, `SessionService`, `PasswordService`, `DeviceService`), frontend (login, recovery, sessions, inactivity timer)
- Technical flow:
  1. **Identifiers:** email (trimmed, lower-cased) or Indian mobile normalised to E.164 (`+91` + 10 digits). Both unique platform-wide because the single login screen has no company selector. Email is required for every user (reset by email link); mobile is optional.
  2. **Password hashing:** Argon2id, PHC string format, parameters m = 19 MiB, t = 2, p = 1 (OWASP minimum), re-hash on login when parameters change. Policy: 8 to 128 characters, no composition rules, refuse the user's own email/mobile (open question OQ-T3 on stricter rules).
  3. **Login** `POST /v1/auth/login` (`identifier`, `password`, `clientType` web|mobile, `device` {name, platform, appVersion, pushToken?, pushProvider?}):
     - lookup by identifier through the allow-listed unfiltered query (`ux_users_email` / `ux_users_mobile`);
     - lockout check first: `lockout_until > now` → 429 `login-locked` with `Retry-After` (also for a correct password);
     - verify hash (a dummy hash is verified for unknown identifiers so timing does not reveal existence); the attempt is counted before the hash is verified (conditional on row version and on the account not being locked), and a proven password clears the count; at 5 counted attempts set `lockout_until = now + 15 min` (OQ-T2) and return 429 from then on; the count starts again after an expired lock or when `last_failed_login_at` is 15 minutes old, the same rule for unknown identifiers (kept in memory), so lockout does not reveal which accounts exist;
     - status `inactive`, or `invited` after the password is proven → 403 `account-inactive` (an invited user with no password gets 401 `invalid-credentials`, SEC-BE-002); company `suspended` or soft-deleted → 403 `company-suspended` (REQ-009 rule, wired in WB-1.1.4);
     - success: reset counters, create `user_sessions` row (device name, platform, app version, user agent, IP, refresh hash, `last_activity_at = now`), store push token on the session if sent, issue tokens, write audit/security event `login`.
  4. **Tokens:** access token = JWT, HS256 only (algorithm pinned, `none` refused), 10-minute lifetime, issuer/audience validated, 30 s clock skew; claims `sub` (user), `sid` (session), `cid` (company, absent for the Super Admin), `rk` (role kind: super_admin, company_admin, staff), `act` (only on impersonation tokens). Permissions are **not** in the token; they are resolved per request (TS-003) so revocation is immediate. Signing key ≥ 256 bits from user-secrets (dev) or the secret store (deployed), with `kid` for rotation.
  5. **Refresh token:** 32 random bytes (base64url), stored only as SHA-256 hash; absolute lifetime 30 days; **rotation on every refresh** (new token, old hash moved to `previous_refresh_token_hash`). Presenting a previous (already rotated) token = reuse → the whole session is revoked (`revoke_reason = refresh-reuse`) and a security event is logged. Refresh of an inactive user revokes the session (`revoke_reason = user-inactive`) and returns 401 `session-expired`.
     - Web (`clientType = web`): refresh token only in cookie `__Secure-kalgee_rt` (HttpOnly, Secure, SameSite=Strict, Path=/v1/auth), never in the body. `POST /v1/auth/refresh` reads the cookie and requires header `X-Requested-With: kalgee-admin` (CSRF defence with SameSite and the CORS allow-list).
     - Mobile (`clientType = mobile`): refresh token in the response body; the app keeps it in Keystore/Keychain storage (PH-6).
  6. **Session check per request:** middleware loads the session by `sid` (memory cache 15 s, evicted on revocation): revoked → 401 `session-expired`; `last_activity_at + idle timeout < now` → session revoked (`idle-timeout`), 401 `session-expired`; else `last_activity_at` is updated at most once per 60 s. Idle timeout default 30 min from configuration `Auth:IdleTimeoutMinutes`; the company-level override is a field of `company_settings` (WB-1.3.1, OQ-T1). Refresh also refuses idle sessions, so the server enforces REQ-003 even if the browser timer is bypassed.
  7. **Sessions:** `GET /v1/auth/sessions` (own active sessions, current flagged), `DELETE /v1/auth/sessions/{sessionId}` (one device), `POST /v1/auth/logout` (current), `POST /v1/auth/logout-all` (all including current). Revocation sets `revoked_at`, clears `push_token`, evicts the cache entry; web responses also expire the cookie.
  8. **Push token per device:** `PUT /v1/devices/current/push-token` (`token`, `provider` fcm|apns) stores it on the current session and clears the same token from any other active session (one device holds a token once); `DELETE /v1/devices/current/push-token` removes it. Delivery itself is PH-5 (REQ-124).
  9. **Forgot / reset:** `POST /v1/auth/forgot` always returns 202 (no enumeration); for a known active user it invalidates earlier unused tokens and emails a link `<adminUrl>/reset-password?token=…` (32 random bytes, stored hashed, 30 minutes, single use). `POST /v1/auth/reset` sets the new password, marks the token used, revokes **all** sessions, resets lockout. The same token table with purpose `invite` (72 hours) sets the first password of invited users (TS-003, TS-005).
  10. **Change password** `POST /v1/auth/change-password`: verify current (wrong → 422 `invalid-current-password`, counts towards lockout), set new, revoke all other sessions.
  11. **Email:** `IEmailSender` with an SMTP implementation pointed at Mailpit in development (real provider settings come in WB-1.2.4); templates are plain text + simple HTML with no user-controlled HTML.
  12. **Security events** (`login`, `login-failed`, `lockout`, `logout`, `logout-all`, `refresh-reuse`, `password-reset`, `password-changed`) go to `audit_log` and Serilog without passwords, tokens or full identifiers (masked email/mobile in logs).
- Data model changes: `users`, `user_sessions`, `password_reset_tokens` (section 3). Super Admin seeded once from configuration (`Seed:SuperAdmin:Email`, password from user-secrets) by an idempotent startup seeder.
- Error handling and edge cases: two refreshes racing with the same token (browser tabs) → the second sees a rotated token; to avoid false reuse alarms, a refresh within 10 s of the rotation with the previous token returns 409 `refresh-race` instead of revoking (client retries once with the new cookie). Clock skew handled server-side only. Deactivated or suspended during a session → next request 401 (session revoked by the action).
- Open risks: inactivity default and lock window confirmation (OQ-T1, OQ-T2); SameSite=Strict requires the admin app and API on the same site in production (hosting undecided, SD-010).

### TS-003 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Two-level RBAC, staff users, profile and files
- Implements: REQ-001, REQ-126 (upload limits foundation), REQ-NFR-009
- Components touched: backend (`PermissionService`, `RoleService`, `AdminRoleService`, `StaffService`, `ProfileService`, `FileService`), frontend (roles matrix, staff, profile, permission-filtered menu)
- Technical flow:
  1. **Modules catalogue** `modules` seeded by migration: PH-1 codes `staff`, `roles`, `audit`, `categories`, `brands`, `units`, `suppliers`, `tax`, `products`, `stock`, `raw_materials`, `packing_items`, `labels`, `alerts`, each with its allowed actions (subset of view, create, edit, delete, export). Later phases add rows by data migration. Company-Admin-only areas (company settings, Master Configuration, approvals, subscription) are not grantable modules: they require role kind `company_admin` (REQ-060: staff are denied).
  2. **Level 1 (platform):** the Super Admin maintains `admin_roles` + `admin_role_permissions` (company admin roles) and assigns one to each Company Admin (`users.admin_role_id`). A seeded system role "Company Admin – full" holds every action of every module.
  3. **Level 2 (company):** the Company Admin maintains `roles` + `role_permissions` (staff roles, tenant tables) and assigns them through `user_roles` (a staff member may hold several roles; effective = union).
  4. **Grant ceiling:** on create/update of a staff role every requested (module, action) must be in the Company Admin's effective set, else 422 `permission-not-grantable` listing the refused pairs (REQ-001 AC 2). A caller who is not the Company Admin grants, assigns and manages only within their own permissions, and cannot manage their own account. The ceiling also applies at evaluation: staff effective = (union of staff roles) ∩ (Company Admin's current set) ∩ (plan-enabled modules, from WB-1.2.2). So reducing the admin role later can never leave staff with more than the admin.
  5. **Evaluation:** `PermissionService.GetEffective(userId)` cached in memory 60 s, key includes a per-company `permissions_version` counter bumped on any role, assignment or admin-role change (cache invalidated at once on this instance). Super Admin: all actions (platform) and, while impersonating, all company actions.
  6. **Enforcement:** endpoint extension `.RequirePermission("staff", "create")` → policy `perm:staff:create` via a custom `IAuthorizationPolicyProvider`; `.RequireCompanyAdmin()`; `.RequireSuperAdmin()` (refuses tokens with `act`, so an impersonation token cannot call platform endpoints). The fallback policy requires an authenticated user, so an endpoint without a policy is still closed. Missing permission → 403 `forbidden`.
  7. `GET /v1/me/permissions` returns role kind, effective module × actions and enabled modules (all in MS-1.1); the UI builds the menu and hides controls from it (UX only).
  8. **Staff users:** create (`fullName`, `email`, `mobile?`, `roleIds`, `photoFileId?`) → user `status = invited`, invite email with set-password link (purpose `invite`); edit; deactivate (`status = inactive`, all sessions revoked; sign-in refused, REQ-001 AC 3); activate. No delete (REQ-001 lists create, edit, deactivate). A Company Admin cannot deactivate or re-role themselves through staff endpoints; the Company Admin record is managed by the Super Admin (TS-005). Plan staff limit check hooks in at WB-1.2.2.
  9. **Profile:** `GET /v1/me`, `PATCH /v1/me` (full name, photo). Changing email or mobile is done by whoever manages the user record (Company Admin for staff, Super Admin for Company Admins) (OQ-T4).
  10. **Files (foundation for REQ-126):** `POST /v1/files` multipart (`file`, `purpose` avatar|company-logo in PH-1; more purposes from WB-1.4.1). Limits: images ≤ 2 MB, type checked by magic bytes (PNG, JPEG, WebP), stored outside the web root under a random key (`files/<companyId|platform>/<uuid>`), via `IFileStorage` with a local-disk implementation (provider settings arrive in WB-1.2.4). `GET /v1/files/{fileId}` streams with `Content-Disposition`, `X-Content-Type-Options: nosniff`, tenant-checked (company files filtered; platform files readable by any signed-in user only for purpose company-logo of their own company or by the Super Admin).
- Data model changes: `modules`, `admin_roles`, `admin_role_permissions`, `roles`, `role_permissions`, `user_roles`, `files`; `users.admin_role_id`, `users.photo_file_id`; `companies.permissions_version`.
- Error handling and edge cases: deleting a role still assigned → 409 `role-in-use`; role names unique per company (case-insensitive) → 409 `role-name-taken`; an action not allowed by a module (e.g. `export` on `roles`) → 400; uploading over the limit → 413 with the limit in the problem body; wrong type → 415.
- Open risks: REQ-001 AC 1 names "Products", which exists only from WB-1.4.1; MS-1.1 proves the rule on the `staff` module and WB-1.4.5 re-runs it on Products (see section 5.1, C-1).

### TS-004 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Activity and audit trail
- Implements: REQ-004, REQ-NFR-005
- Components touched: backend (`AuditInterceptor`, `AuditQueryService`), frontend (record history drawer)
- Technical flow:
  1. Entities marked `IAudited` are captured by a `SaveChangesInterceptor` in the **same transaction** as the change: action `create` / `update` / `delete` / domain actions (`status-change`, `deactivate`, `impersonation-start`, …), `changes` jsonb `{ field: { old, new } }` for changed properties only.
  2. Properties marked `[AuditMasked]` (password hash, token hashes, secret values, later bank account numbers) are written as `"***"`; `[NotAudited]` properties (row version, `last_activity_at`) are skipped.
  3. Actor from the request: `actor_user_id`, `actor_role_kind`, `via_impersonation`; `company_id` = tenant of the changed row (or the impersonated company), null for platform rows; `ip`, `trace_id`. Jobs write `actor_user_id = null`, `actor_role_kind = system`.
  4. Immutability: no update/delete API; a trigger `trg_audit_log_append_only` always raises on `UPDATE`/`DELETE` (no session bypass); the offboarding retention purge in WB-1.2.4 must use a separate database role.
  5. Query `GET /v1/audit-log` (permission `audit:view`; filters `entityType`, `entityId`, `actorUserId`, `from`, `to`; paged, newest first). The Super Admin's platform activity log (filter by company and actor) is WB-1.2.4 (TS-011).
- Data model changes: `audit_log` (section 3).
- Error handling and edge cases: audit write failure rolls back the business change (never a change without its audit row); large `changes` payloads (> 32 KB) are truncated per field with a marker.
- Open risks: audit volume grows with stock postings in PH-2; monthly partitioning is deferred until measured (indexes below serve PH-1 volumes).

### TS-005 [IMPLEMENTED 2026-11-29 03:12] @PH-1 @WB-1.1.4 Company (tenant) management, GSTIN/PAN rules and the single Company Admin
- Implements: REQ-005, REQ-006, REQ-085 (company GSTIN), REQ-009 (suspended companies cannot sign in)
- Components touched: backend (`CompanyService`, `CompanyAdminService`, `GstinValidator`, reference data), frontend (Super Admin company screens)
- Technical flow:
  1. **Create** `POST /v1/platform/companies` (Super Admin; `Idempotency-Key` accepted): name, logo file, GSTIN, PAN, address (line 1, line 2, city, pincode), contact email and phone, currency (default INR), timezone (default Asia/Kolkata), financial-year start month (default 4 = April), initial status `trial` or `active`.
  2. **GSTIN validation** (`Gstin` value object, Domain): upper-case and trim; format `^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$`; state code (first 2 digits) must exist in the GST state code list (`gst_states`, seeded: 01–38, 97, 99); check character = mod-36 checksum over the first 14 characters (factor 1, 2 alternating from the left; sum of quotient and remainder of each product by 36; check = (36 − sum mod 36) mod 36). **PAN** format `^[A-Z]{5}[0-9]{4}[A-Z]$` and must equal GSTIN characters 3–12 (OQ-T5 to confirm with the CA). `state_code` is derived from the GSTIN and drives place of supply later (TS-014).
  3. **Uniqueness:** unique indexes on `gstin` and `pan` over **all** rows including soft-deleted ones (a GSTIN belongs to one company until offboarding deletes it). Violations → 409 `gstin-taken` / `pan-taken` (pre-check for a friendly message; the unique index is the real guard).
  4. **Edit** `PATCH /v1/platform/companies/{id}` (Super Admin only): profile fields and the **GSTIN/PAN correction** (re-validated, audited with old and new values, REQ-006 AC 3). The company-side profile endpoint (WB-1.3.1) has no GSTIN/PAN fields, so a Company Admin can never change them.
  5. **Status** `POST /v1/platform/companies/{id}/status` with `action` suspend | reactivate and a required `reason`: suspend allowed from trial/active/expired; reactivate returns to the status held before the suspension (read from history). Each change writes `company_status_history` and the audit log. Suspend revokes every session of the company's users. From WB-1.2.1 the subscription jobs drive trial → active → expired → suspended through the same `CompanyStatusService`.
  6. **Delete** `DELETE /v1/platform/companies/{id}`: soft delete (`deleted_at`), sessions revoked, company hidden from lists by default (`includeDeleted=true` shows it); data removal is the offboarding flow (WB-1.2.4).
  7. **Company Admin** `POST /v1/platform/companies/{id}/admin` (`fullName`, `email`, `mobile?`, `adminRoleId`): exactly one per company, enforced by the partial unique index `ux_users_company_admin` (concurrent creates: one wins, the other → 409 `company-admin-exists`). The Admin receives an invite link (purpose `invite`). `PATCH …/admin` edits contact data and admin role. `POST …/admin/reset-credentials` clears the password hash (old password refused at once, REQ-005 AC 3), revokes all sessions, resets lockout and emails a new set-password link (purpose `reset`). Changing the Admin's email with `PATCH …/admin` deliberately keeps the sessions (reset credentials revokes them).
  8. Reference data `GET /v1/reference/gst-states` (code, name) for forms and the place-of-supply service.
- Data model changes: `companies` completed, `company_status_history`, `gst_states` (section 3).
- Error handling and edge cases: invalid GSTIN → 400 with a field error on `gstin` and nothing saved (REQ-085 AC 1); status action not allowed from the current status → 422 `invalid-status-transition`; editing with a stale `version` → 409; creating an Admin for a deleted company → 404.
- Open risks: the example GSTIN in the acceptance criteria fails the checksum (section 5.1, C-2); tests use `24AAAAA0000A1Z8`.

### TS-006 [IMPLEMENTED 2026-11-29 03:12] @PH-1 @WB-1.1.4 'Login as' a company and company usage overview
- Implements: REQ-007
- Components touched: backend (`ImpersonationService`, `UsageService`), frontend (banner, usage card)
- Technical flow:
  1. `POST /v1/platform/companies/{id}/impersonation` (Super Admin, own token without `act`) with a required `reason`: creates a `user_sessions` row for the Super Admin with `impersonated_company_id`, returns an **access token only** (no refresh), lifetime 30 minutes, claims `cid = company`, `act = super-admin user id`. Audit `impersonation-start` (company scoped).
  2. While impersonating the UI sends the impersonation token; the tenant filter applies to that company and every change is audited with `actor_user_id = Super Admin`, `via_impersonation = true`, `company_id = company` (REQ-007 AC 1). Platform endpoints refuse tokens with `act`, and so do the Super Admin's own account routes (change password, log out all, sessions, `PATCH /v1/me`, push token). During login-as `GET /v1/me/permissions` shows everything while granting stays capped by the company's Admin.
  3. `POST /v1/platform/impersonation/end` (impersonation token) revokes that session; audit `impersonation-end`. Expiry ends it as well; the UI returns to the Super Admin's own session.
  4. `GET /v1/platform/companies/{id}/usage`: `users` (count of non-deleted users of the company, live query), `products` and `ordersThisMonth` (0 until the modules exist; switched to `usage_counters` in WB-1.2.2), `storageBytes` (sum of `files.size_bytes`).
- Data model changes: `user_sessions.impersonated_company_id` (TS-002).
- Error handling and edge cases: impersonating a suspended or deleted company is allowed for support (read and fix) but shown in the banner; a Company Admin or staff calling these endpoints → 403.
- Open risks: REQ-007 AC 2 (12 products) can only be verified from WB-1.4.1.

### TS-007 [IMPLEMENTED 2026-11-29 08:50] @PH-1 @WB-1.1.5 Milestone integration: cross-tenant regression and mobile-readiness check
- Implements: REQ-NFR-001, REQ-NFR-009 (and the MS-1.1 journey over REQ-001 to REQ-007)
- Components touched: integration tests, Playwright journey, demo script `docs/demo/MS-1.1.md`
- Technical flow:
  1. **Cross-tenant suite:** test fixture seeds companies A and B with one record of every tenant entity; the suite enumerates the API's endpoint metadata, and for every route with an id parameter calls it with a company-A token and company-B ids → expects 404 (or 403 for admin-only routes); list endpoints with an A token must contain no B id. New endpoints are covered automatically; an endpoint can only be excluded with a reasoned attribute.
  2. **Mobile-readiness check (contract test over `docs/api-contract.yaml`):** every business path starts with `/v1`; every operation returning a list uses the `Page*` envelope and declares `page`/`pageSize`; every create (`POST` returning 201) declares `Idempotency-Key`; login accepts device fields; `/v1/devices/current/push-token` exists. Also a backward-compatibility diff (oasdiff) against the contract approved at the previous gate: no breaking change in `v1`.
  3. Milestone Playwright journey (UI scope J-5) and Hallmark audit of all MS-1.1 screens.
- Data model changes: none.
- Error handling and edge cases: none new.
- Open risks: endpoint metadata enumeration needs a convention for id parameters (`{…Id}` route values); documented in the backend scope.

### MS-1.2 to MS-1.4: item-level designs (full detail at each milestone's G2)

### TS-008 [NEW 2026-11-14 11:00] @PH-1 @WB-1.2.1 Plans and subscription lifecycle with the job runner
- Implements: REQ-008, REQ-009
- Outline: tables `plans` (plan type inventory|inventory_ecommerce, name, active), `plan_limits` (per plan × cycle weekly|monthly|yearly: price `numeric(18,2)`, trial days, max staff, max products, max orders per month, ecommerce flag, enabled module codes), `subscriptions` (company, plan, cycle, status trial|active|grace|expired|paused|cancelled, start, end, grace days), `subscription_events` (history). Lifecycle as a domain state machine in `Subscription` (assign, upgrade, downgrade, renew, pause, cancel); upgrades apply limits at once. **Job runner** (decided now, confirmed at MS-1.2 G2): in-process `BackgroundService` scheduler with a `job_runs` table and a PostgreSQL advisory lock per job (no new dependency, enough for daily jobs; Hangfire only if retries/dashboard are needed later). Daily expiry job: end date passed → grace; grace passed → expired and company suspended via `CompanyStatusService` (REQ-009 AC 1). Fake `IClock` in tests. Indexes: `ux_plan_limits_plan_cycle`, `ix_subscriptions_status_end_date (status, end_date)` for the job, `ux_subscriptions_company_current (company_id) WHERE status IN (trial, active, grace, paused)`.

### TS-009 [NEW 2026-11-14 11:00] @PH-1 @WB-1.2.2 Plan limits, fair-use metering and notifications foundation
- Implements: REQ-009 (reminders), REQ-010, REQ-123
- Outline: `ILimitService.Check(company, limit)` called by the services that create staff, products and orders → 422 `plan-limit-reached` with `limit`, `used` and `upgradeHint` (REQ-010 AC 1); enabled modules intersect effective permissions (TS-003). Fair use: ASP.NET Core rate limiter partitioned by `company_id` (token bucket, limits per plan, default open: OQ-T7) → 429 with `Retry-After`, other companies unaffected (REQ-010 AC 2); `usage_counters` (company, metric, period, value) updated by the services and by a nightly reconciliation. Notifications: `notifications` (company, user, type, title, body, link, read_at), `notification_preferences` (user, type, channel in_app|email, enabled); `INotificationService` writes in-app and sends email by preference (REQ-123 AC 2); reminder job at 7, 3, 1 days before expiry (REQ-009 AC 3). Indexes: `ix_notifications_user_created (user_id, created_at DESC)`, `ix_notifications_user_unread (user_id) WHERE read_at IS NULL`, `ux_usage_counters_company_metric_period`.

### TS-010 [NEW 2026-11-14 11:00] @PH-1 @WB-1.2.3 Subscription invoices and Razorpay for the platform
- Implements: REQ-011
- Outline: `subscription_invoices` (company, subscription, number, financial year, issue date, platform GSTIN and company GSTIN snapshot, place of supply, taxable value, CGST/SGST or IGST from the platform tax settings, total, status issued|paid|cancelled, PDF file), `subscription_payments` (invoice, method manual|razorpay, amount, reference, Razorpay order/payment ids, status, paid_at). Numbering per financial year, consecutive, ≤ 16 characters (same rule as REQ-043), allocated under a row lock on a `document_sequences` row. PDF generation library chosen at G2 (QuestPDF candidate; check its licence terms). Razorpay: create order server-side with the platform keys; webhook `POST /v1/webhooks/razorpay` verifies `X-Razorpay-Signature` (HMAC-SHA256 over the raw body, constant-time compare), deduplicates by event id, marks paid and renews (REQ-011 AC 1); bad signature → 400, logged (AC 2). Indexes: `ux_subscription_invoices_fy_number`, `ix_subscription_invoices_company_issue_date`, `ux_subscription_payments_razorpay_payment_id`, `ux_webhook_events_provider_event_id`.

### TS-011 [NEW 2026-11-14 11:00] @PH-1 @WB-1.2.4 Platform administration
- Implements: REQ-004 (Super Admin activity log), REQ-013, REQ-014, REQ-015, REQ-016, REQ-017
- Outline: dashboard and reports as read queries over companies, subscriptions and invoices (counts by status, revenue by plan, signups by month, expiring within N days, churn, plan distribution). `announcements` (kind announcement|maintenance, title, body as plain text, starts/ends) + `announcement_dismissals` (user) → shown until dismissed (REQ-014). `compliance_profiles` (food, packaged, other; field definitions) and `global_categories` (name, parent, profile) (REQ-015). `platform_settings` (non-secret values) and secrets through the shared `ISecretStore` (`secret_values`, AES-256-GCM, master key from the secret store, `last4` stored for masked display, every reveal/use logged) (REQ-016); missing bank-verification settings block bank detail saves (used in PH-3). Platform activity log = `audit_log` filtered by company and `actor_role_kind = super_admin`. Offboarding: `offboarding_requests` (company, requested_by, retention_until, status requested|exporting|exported|deleted, export file) with the export job (zip of CSV per table + files) and the retention deletion job (deletes only after `retention_until`, REQ-017 AC). Indexes: `ix_audit_log_actor_kind_occurred (actor_role_kind, occurred_at DESC)`, `ix_announcements_active (starts_at, ends_at)`, `ix_offboarding_requests_status_retention`.

### TS-012 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.1 Company settings, Master Configuration and encrypted keys
- Implements: REQ-059, REQ-060, REQ-NFR-008
- Outline: `company_settings` (one row per company: profile extras, bank details, invoice template choice, numbering settings, alert thresholds, adjustment approval value, idle timeout override, RMC price basis, tax-inclusive flag; FEFO and no-negative-stock are constants returned read-only), `master_configuration` (company, feature code: whatsapp, sms, email, store_razorpay, cod, custom_domain, production_rmc, default_tax, ca_contact, ca_monthly_send, ca_include_salary, payroll, ecommerce_settings; `enabled`, `active`, non-secret fields jsonb), secrets in `secret_values` (shared with TS-011). Rule: `active = enabled AND required keys saved AND the provider's validation hook passes` (stubs until providers arrive), so "switched on without keys" stays inactive with a message (REQ-060 AC 1); reads return `last4` only (AC 2); Company Admin only (`RequireCompanyAdmin`, AC 3). Subscription view reads TS-008/TS-009/TS-010 data. Indexes: `ux_company_settings_company`, `ux_master_configuration_company_feature`, `ux_secret_values_owner_name`.

### TS-013 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.2 Catalogue masters
- Implements: REQ-020, REQ-085 (supplier GSTIN)
- Outline: `categories` (company, parent, name, compliance profile; company rows) read together with `global_categories` through one query service (global rows read-only, flagged `isGlobal`, REQ-020 AC 1), `brands`, `units` (company, code, name, decimals allowed), `unit_conversions` (from unit, to unit, factor `numeric(18,6)`; conversion service, REQ-020 AC 2), `suppliers` (name, contact, address, payment terms days, GSTIN validated with the `Gstin` value object, state code derived). Indexes: `ux_categories_company_parent_name`, `ux_brands_company_name`, `ux_units_company_code`, `ux_unit_conversions_company_from_to`, `ix_suppliers_company_name`, `ix_suppliers_company_gstin`; name search with `pg_trgm` GIN only if measured slow (small tables).

### TS-014 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.3 Tax master, company defaults and place of supply
- Implements: REQ-021, REQ-062, REQ-085
- Outline: `tax_systems` (code `IN-GST`, country IN, currency INR), `tax_rates` (system, code, components jsonb or child rows CGST/SGST/IGST with `numeric(5,2)` rates), `hsn_codes` (system, code 4–8 digits, description, default rate); a second country is a new `tax_systems` row without changing GST rows (REQ-021 AC 2). `company_tax_defaults` (company, CGST, SGST, IGST, tax-inclusive flag). Products carry `tax_on_default` (bool) + own rates; changing the default updates only `tax_on_default = true` products in one set-based update, plus "apply to selected" (REQ-062 AC 1). `tax_rate_changes` (who, when, scope default|product, old and new rates) (AC 3). `TaxCalculator` (Domain): inclusive → taxable = price × 100 / (100 + rate), rounding to 2 decimals half away from zero (AC 2: 112 at 12% → 100 + 12). `PlaceOfSupplyService`: seller state vs buyer state (from GSTIN or address) → CGST+SGST or IGST (REQ-085 AC 2). Indexes: `ux_hsn_codes_system_code`, `ix_products_company_tax_on_default` (MS-1.4), `ix_tax_rate_changes_company_changed`.

### TS-015 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.4 Excel/CSV import and export framework
- Implements: REQ-022
- Outline: generic `IImportDefinition<TRow>` per entity (columns, parser, row validator, upsert by natural key), `import_jobs` (company, entity, file, file hash, status uploaded|validating|previewed|confirming|completed|failed, counts), `import_rows` (job, row number, raw jsonb, errors jsonb, status valid|invalid|imported). Flow: template → upload (≤ 5 MB, ≤ 5,000 rows, xlsx/csv) → background validation → preview grid with row errors (REQ-022 AC 1) → fix rows and re-validate → confirm (`Idempotency-Key` required; a confirmed job cannot be confirmed again, rows upsert by natural key, so nothing is imported twice, AC 2) → audit. Export streams xlsx/csv of the filtered list (AC 3); cells starting with `= + - @` are prefixed to stop formula injection. Libraries chosen at G2 (ClosedXML, CsvHelper candidates). Indexes: `ix_import_jobs_company_created`, `ix_import_rows_job_status_row`.

### TS-016 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.1 Finished goods product master
- Implements: REQ-023, REQ-083, REQ-084, REQ-126
- Outline: `products` (company, name, SKU, barcode, category, brand, unit, description, visible_on_website, cost/MRP/selling/wholesale prices `numeric(18,2)`, HSN, tax type taxable|nil|exempt|zero, tax_on_default + CGST/SGST/IGST, active), `product_images` (product, file, sort), `product_compliance` (product, profile, Legal Metrology fields, FSSAI fields; required set chosen by the category's compliance profile, REQ-083). Rules: selling price ≤ MRP (REQ-023 AC 1, 422 `price-above-mrp`), HSN digits 4 to 8 (REQ-084 AC 1), SKU and barcode unique per company. Images through `/v1/files` (purpose product-image, ≤ 2 MB, resized to 2 sizes in a background step). Hidden products are excluded from storefront queries (PH-4). Creating a product creates its `stock_items` row (TS-017). Indexes: `ux_products_company_sku`, `ux_products_company_barcode WHERE barcode IS NOT NULL`, `ix_products_company_category`, `ix_products_company_name`.

### TS-017 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.2 Stock engine: lots, batches, movement ledger, FEFO and no negative stock
- Implements: REQ-024, REQ-025, REQ-026, REQ-032, REQ-033 (used later by REQ-031, REQ-037, PH-2 purchases, sales, production, exhibitions and the store)
- Components touched: backend (`StockPostingService`, `FefoAllocator`, `StockQueryService`, `AdjustmentService`, `ApprovalService`), frontend (opening stock, adjustments, approvals, stock on hand)
- Pattern: one application service `StockPostingService.PostAsync(StockPosting)` is the **only** writer of stock quantities (SD-106). Quantity setters on `StockItem`, `InventoryLot` and `StockBatch` are internal to the Domain posting logic; a review check and an architecture test enforce it.

**Data model**
| Table | Key columns | Notes |
|-------|-------------|-------|
| `stock_items` | id, company_id, item_type (finished_good, raw_material, packing, label), ref_id (product / raw material / packing item / label id), unit_id, holding_kind (batch for finished goods, lot for the others), on_hand_qty `numeric(18,3)` CHECK ≥ 0, min_stock_qty, reorder_qty, version | One row per stockable item; **the lock row** for every posting of that item. `ux_stock_items_company_type_ref` |
| `inventory_lots` | id, company_id, stock_item_id, lot_number, supplier_id, qty_received, qty_on_hand CHECK ≥ 0, unit_cost `numeric(18,4)`, expiry_date `date` null, received_at, status (available, blocked), source_type, source_id | Raw material, packing and label stock (REQ-032). Lot number auto `L-<yyMMdd>-<seq>` unless entered |
| `stock_batches` | id, company_id, stock_item_id, batch_number, manufactured_on, expiry_date, qty_on_hand CHECK ≥ 0, unit_cost, selling_price, mrp, received_at, status (available; PH-2 adds qa/paused/recalled values), source_type, source_id | Finished goods (REQ-032); MRP per batch (listing §4.21) with selling_price ≤ mrp CHECK |
| `stock_movements` | id, company_id, stock_item_id, inventory_lot_id null, stock_batch_id null (exactly one set, CHECK), movement_source (opening, purchase, sale, production, return, adjustment, issue, wastage), qty_delta `numeric(18,3)` ≠ 0, unit_cost, balance_after (item level), reason, source_type, source_id, occurred_at (server), device_created_at null, created_by | Append-only ledger (trigger like `audit_log`), REQ-024 |
| `stock_adjustments` | id, company_id, stock_item_id, holding id (optional), direction add\|reduce, qty, unit_cost, value `numeric(18,2)`, reason (required), status pending_approval\|applied\|rejected\|failed, approval_request_id, failure_reason | REQ-026 |
| `approval_requests` | id, company_id, request_type (stock_adjustment; PH-2/3 add PO, write-off), entity_id, amount, requested_by, requested_at, status pending\|approved\|rejected\|failed, decided_by, decided_at, note | Shared approval inbox |

**Concurrency approach (decision, SD-106): pessimistic row lock on the item row, in a fixed order, plus database CHECK constraints as the last line of defence.**
- Every posting runs in one transaction (`READ COMMITTED`) and first locks the `stock_items` rows of all items it touches: `SELECT id FROM stock_items WHERE company_id = @c AND id = ANY(@ids) ORDER BY id FOR UPDATE` (parameterised `FromSql`, `SET LOCAL lock_timeout = '5s'`). Locking in id order makes deadlocks between multi-item postings impossible.
- With the item row held, no other writer can change that item's holdings, so the FEFO read and the updates see a stable set. Holdings are not locked individually.
- Why not optimistic concurrency (`xmin` retry): under bursts on one popular item (stall billing, PH-6 offline sync) retries pile up and the outcome depends on retry budgets; the lock gives a deterministic "exactly one succeeds" (REQ-025 AC 1) with millisecond hold times. Why not `SERIALIZABLE`: every caller would need retry loops on serialization failures, and false conflicts appear on range reads. Why not only a conditional `UPDATE … WHERE qty_on_hand >= x`: it protects one holding but not a FEFO split across several holdings.
- Readers (stock lists, previews) never lock (MVCC).
- `CHECK (qty_on_hand >= 0)` on `stock_items`, `inventory_lots`, `stock_batches`: if code ever bypasses the engine, the database refuses negative stock (mapped to 409 and logged as an error).

**FEFO allocation algorithm (`FefoAllocator`, pure Domain function, REQ-033)**
```
Allocate(holdings, qtyRequested, pinnedHoldingId?):
  candidates = holdings where status = available and qty_on_hand > 0
  if pinnedHoldingId: candidates = [that holding]          // user-chosen batch (adjustment of a damaged batch; PH-2 bill override)
  order candidates by expiry_date ASC NULLS LAST, received_at ASC, id ASC
  available = sum(candidates.qty_on_hand)
  if available < qtyRequested: return Shortfall(available, qtyRequested)
  remaining = qtyRequested; lines = []
  for h in candidates while remaining > 0:
     take = min(h.qty_on_hand, remaining); lines.add(h, take); remaining -= take
  return Allocation(lines)
```
Holdings query (`TS-017.Q1`): `SELECT … FROM stock_batches|inventory_lots WHERE company_id = @c AND stock_item_id = @i AND qty_on_hand > 0 AND status = 'available' ORDER BY expiry_date NULLS LAST, received_at, id` served by `ix_stock_batches_fefo` / `ix_inventory_lots_fefo`.

**Posting flow (`StockPostingService.PostAsync`)**
1. Validate the posting (items exist in the tenant, quantities > 0 with the unit's allowed decimals, reason present where required).
2. Begin transaction; lock item rows (above).
3. Outbound lines: run `FefoAllocator`; any shortfall → roll back the whole posting (all-or-nothing) and return 422 `insufficient-stock` with `itemName`, `available`, `requested` (REQ-025 AC 2).
4. Inbound lines: create the lot/batch (opening, stock-in) or increase the named holding (returns, later phases).
5. Update holding quantities and `stock_items.on_hand_qty`; insert one `stock_movements` row per holding touched with `balance_after`.
6. Save (audit rows in the same transaction), commit. Invariants: per item `on_hand_qty = Σ qty_delta`; per holding `qty_on_hand = Σ qty_delta of that holding` (REQ-024 AC 2).

**Operations in PH-1:** opening stock (creates lots/batches, source `opening`, REQ-024 AC 1, REQ-032), adjustments (REQ-026: reason required; value = qty × unit cost of the allocated or named holdings; value above the company's approval value (`company_settings`, OQ-T6) → `approval_requests` row, stock unchanged until a Company Admin approves; on approval the posting runs with a fresh availability check and, if stock is now short, the request becomes `failed` with the reason; adjustments entered by the Company Admin are applied directly and audited), manual stock-in for raw material, packing and labels (new lot with price, feeds price history, TS-018), wastage/spoilage/misprint (outbound, source `wastage`, TS-018), allocation preview (read-only FEFO result, no lock).

**Failure cases**
| Case | Result |
|------|--------|
| Not enough stock (also across all FEFO holdings) | 422 `insufficient-stock`, nothing posted |
| Lock wait > 5 s | 409 `stock-busy` with `Retry-After: 1`; safe to retry with the same `Idempotency-Key` |
| Deadlock or serialization error (should not occur) | 409 `stock-busy`, logged as error |
| CHECK violation (engine bypassed) | 409 `insufficient-stock`, logged as error |
| Retry of a completed posting | idempotency replay of the first result, no second movement |
| Approval of a request whose stock has gone | request `failed`, 422 to the approver, stock unchanged |
| Holding of another company named in the request | 404 (tenant filter) |

**Tests:** FEFO allocator unit tests (10 Jan before 20 Jan, REQ-033 AC; nulls last; ties by received_at; pinned holding; shortfall); concurrency integration test on a real PostgreSQL container (3 on hand, two parallel 2-unit reductions released by a barrier, 25 iterations: exactly one success and one `insufficient-stock`, final on hand 1, ledger sum 1, REQ-025 AC 1); multi-item opposite-order postings complete without deadlock; ledger balance property test (seeded random sequence of 200 postings over 3 items: invariants hold after each step, no negative); CHECK-constraint test (direct SQL update to −1 fails); idempotent opening stock (same key twice → one lot); approval flow (REQ-026 AC 1 and 2).
- Open risks: expired holdings are still allocatable in PH-1 (no requirement says otherwise, OQ-T8, must be settled before PH-2 sales); quantity precision per unit (3 decimals) to confirm.

### TS-018 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.3 Raw material, packing and label masters and stock
- Implements: REQ-031, REQ-037
- Outline: `raw_materials` (company, code, name, unit, category, default supplier, price), `packing_items` (company, name, kind box|pouch|bottle|cap|carton|other, unit, price), `labels` (company, product, size, language, design reference file, price); each creates its `stock_items` row. Stock-in, opening, adjustments and wastage go through `StockPostingService` (lots). `price_history` (company, item type, item id, lot id, unit price, qty, effective_at): latest = last row, average = Σ(price × qty) / Σ qty (REQ-031 AC 1); wastage reasons spoilage|wastage|misprint with a wastage list (REQ-031 AC 2, REQ-037 AC 1). Indexes: `ux_raw_materials_company_code`, `ix_packing_items_company_name`, `ix_labels_company_product`, `ix_price_history_company_item_effective (company_id, item_type, item_id, effective_at DESC)`, `ix_stock_movements_company_source_occurred (company_id, movement_source, occurred_at DESC)` for the wastage list.

### TS-019 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.4 Alerts, valuation, barcodes and product import
- Implements: REQ-027, REQ-028, REQ-029, REQ-037, REQ-084
- Outline: `alert_rules` (company, kind low_stock|expiry, thresholds: per item min stock on `stock_items`, expiry days default 30/15/7 in company settings), `alerts` (company, kind, stock item, holding, threshold, raised_at, acknowledged_at, resolved_at) with a partial unique index so the daily job raises one open alert per item/holding/threshold ("appears once", REQ-027 AC 1 and 2) and notifies via TS-009. Valuation query: Σ holding qty × unit cost and × selling price (batch selling price for finished goods; OQ-T9 for other types), REQ-028. Barcodes: Code 128 and QR rendered server-side (PNG/SVG) and a label-sheet PDF (`count` labels) (REQ-029); library at G2 (ZXing.Net + the TS-010 PDF library candidates). Product import = TS-015 definition for products (HSN required, tax rates, REQ-084 AC 2). Indexes: `ux_alerts_open (company_id, kind, stock_item_id, holding_id, threshold) WHERE resolved_at IS NULL` (NULLS NOT DISTINCT), `ix_alerts_company_raised`, `ix_stock_batches_company_expiry (company_id, expiry_date) WHERE qty_on_hand > 0`, `ix_inventory_lots_company_expiry` (same shape), `ix_stock_items_company_below_min (company_id) WHERE on_hand_qty < min_stock_qty` (partial index serving the low-stock scan of the daily job).

### TS-020 [NEW 2026-11-14 11:00] @PH-1 @WB-1.2.5 @WB-1.3.5 @WB-1.4.5 Milestone integration and phase gate
- Implements: REQ-NFR-001, REQ-NFR-009 (regression), journeys over the milestone REQs
- Outline: each integration batch re-runs the cross-tenant suite and the mobile-readiness and backward-compatibility checks of TS-007 over all endpoints built so far, adds its milestone journey (subscription lifecycle with a fake clock; company setup from zero including imports; product → opening stock → adjustment with approval → valuation → alerts), writes `docs/demo/MS-1.x.md` / `docs/demo/PH-1.md`, and WB-1.4.5 runs the `/security-audit` scanners. WB-1.4.5 also re-runs REQ-001 AC 1 on the real Products module and REQ-007 AC 2 with real product counts.

## 2. API contract
Defined in `api-contract.yaml` (OpenAPI 3.0.3). Contract changes are tagged there as `x-status`; each operation has `x-implements`, `x-permission` (or `x-auth`) and, for MS-1.2 to MS-1.4 operations, `x-detail: outline` (path, method and purpose fixed now; schemas written at that milestone's G2). The mobile app (PH-6) depends on: `/v1` versioning, `login` device fields, `refreshToken` in the body for `clientType=mobile`, `listSessions`/`revokeSession`/`logoutAll`, `registerPushToken`/`removePushToken`, the `Page*` envelopes, `Idempotency-Key`, problem details and `version` for edits.

## 3. Data model

### 3.1 MS-1.1 tables (full)
All tables also have `created_at timestamptz not null`, `created_by uuid null`, `updated_at timestamptz not null`, `updated_by uuid null` unless stated; `version` = `xmin`.

| Table | Columns (type, constraints) | Tenant |
|-------|------------------------------|--------|
| `companies` | id uuid PK; name text not null (1–200); logo_file_id uuid null FK files; gstin varchar(15) not null; pan varchar(10) not null; state_code char(2) not null FK gst_states; address_line1 text not null; address_line2 text null; city text not null; pincode varchar(6) not null CHECK `^[1-9][0-9]{5}$`; contact_email text not null; contact_phone varchar(16) not null; currency char(3) not null default 'INR'; timezone text not null default 'Asia/Kolkata'; fy_start_month smallint not null default 4 CHECK 1–12; status text not null CHECK (trial, active, expired, suspended) default 'trial'; permissions_version int not null default 0; deleted_at timestamptz null | is the tenant |
| `company_status_history` | id uuid PK; company_id uuid not null FK; from_status text null; to_status text not null; reason text not null (1–500); changed_by uuid not null; changed_at timestamptz not null (no updated_*) | yes |
| `gst_states` | code char(2) PK; name text not null; is_union_territory bool not null (seed, no audit columns) | reference |
| `users` | id uuid PK; company_id uuid null FK companies (null = Super Admin); role_kind text not null CHECK (super_admin, company_admin, staff); full_name text not null (1–120); email text not null (lower-case, ≤ 254); mobile varchar(16) null (E.164); password_hash text null; status text not null CHECK (invited, active, inactive); admin_role_id uuid null FK admin_roles (required when company_admin, CHECK); photo_file_id uuid null FK files; failed_login_count int not null default 0; lockout_until timestamptz null; last_failed_login_at timestamptz null (decay of the failure count); last_login_at timestamptz null; password_changed_at timestamptz null; CHECK (role_kind = 'super_admin') = (company_id IS NULL) | yes (filter on company_id; Super Admin rows only via allow-listed queries) |
| `user_sessions` | id uuid PK; user_id uuid not null FK; company_id uuid null; impersonated_company_id uuid null FK companies; device_name text not null (1–100); platform text not null CHECK (web, android, ios); app_version varchar(32) null; user_agent varchar(512) null; ip_address inet null; refresh_token_hash bytea null (null for impersonation sessions); previous_refresh_token_hash bytea null; rotated_at timestamptz null; refresh_expires_at timestamptz null; last_activity_at timestamptz not null; revoked_at timestamptz null; revoke_reason text null; push_token text null (≤ 4096); push_provider text null CHECK (fcm, apns); push_token_updated_at timestamptz null | user-scoped (always queried by user_id or token hash) |
| `password_reset_tokens` | id uuid PK; user_id uuid not null FK; purpose text not null CHECK (reset, invite); token_hash bytea not null; expires_at timestamptz not null; used_at timestamptz null; requested_ip inet null; created_at | user-scoped |
| `modules` | code text PK; name text not null; sort_order int not null; allowed_actions text[] not null (seed) | reference |
| `admin_roles` | id uuid PK; name text not null; description text null; is_system bool not null default false | platform |
| `admin_role_permissions` | admin_role_id uuid FK ON DELETE CASCADE; module_code text FK modules; action text CHECK (view, create, edit, delete, export); PK (admin_role_id, module_code, action) | platform |
| `roles` | id uuid PK; company_id uuid not null; name text not null (1–80); description text null | yes |
| `role_permissions` | company_id uuid not null; role_id uuid FK ON DELETE CASCADE; module_code text FK; action text CHECK; PK (company_id, role_id, module_code, action) | yes |
| `user_roles` | company_id uuid not null; user_id uuid FK; role_id uuid FK; PK (company_id, user_id, role_id) | yes |
| `audit_log` | id uuid PK; company_id uuid null; occurred_at timestamptz not null; actor_user_id uuid null; actor_role_kind text not null CHECK (super_admin, company_admin, staff, system, anonymous); via_impersonation bool not null default false; entity_type text not null; entity_id uuid null; action text not null; changes jsonb null; ip inet null; trace_id varchar(64) null (no created_*/updated_*; append-only trigger) | tenant rows + platform rows; company queries filtered, platform queries allow-listed |
| `files` | id uuid PK; company_id uuid null (null = platform file); purpose text not null CHECK (avatar, company-logo; extended later); content_type text not null; size_bytes bigint not null CHECK > 0; sha256 bytea not null; storage_key text not null; original_name text not null (≤ 255) | yes (null company only via allow-listed queries) |
| `idempotency_keys` | id uuid PK; user_id uuid not null; key uuid not null; company_id uuid null; method varchar(8); route text not null; request_hash bytea not null; status text CHECK (in_progress, completed); response_status int null; response_body jsonb null; resource_id uuid null; created_at; expires_at timestamptz not null | user-scoped |

Seeds (migration data, idempotent): `gst_states`, `modules`, system admin role "Company Admin – full". The Super Admin user is created by the startup seeder from configuration, never by a migration (no credentials in migrations).

### 3.2 Indexes and the queries they serve (MS-1.1)
| Index | Table | Columns and order | Type / predicate | Serves (TS query) |
|-------|-------|-------------------|------------------|-------------------|
| `ux_companies_gstin` | companies | gstin | unique | TS-005 uniqueness check and insert guard |
| `ux_companies_pan` | companies | pan | unique | TS-005 uniqueness |
| `ix_companies_status_name` | companies | status, name | btree, `WHERE deleted_at IS NULL` | TS-005 company list filtered by status, sorted by name (≤ 1,000 rows; `q` search on name/GSTIN is a filter on this scan) |
| `ix_company_status_history_company_changed` | company_status_history | company_id, changed_at DESC | btree | TS-005 status history; reactivate reads the latest row |
| `ux_users_email` | users | email | unique | TS-002 login/forgot by email; TS-003 duplicate check |
| `ux_users_mobile` | users | mobile | unique, `WHERE mobile IS NOT NULL` | TS-002 login by mobile; duplicate check |
| `ux_users_company_admin` | users | company_id | unique, `WHERE role_kind = 'company_admin'` | TS-005 one Admin per company; get Admin of a company |
| `ix_users_company_kind_status_name` | users | company_id, role_kind, status, full_name | btree | TS-003 staff list (filter status, sort name); TS-006 user count; TS-005 revoke sessions of a company (user ids) |
| `ix_user_sessions_user_active` | user_sessions | user_id, last_activity_at DESC | btree, `WHERE revoked_at IS NULL` | TS-002 list sessions, logout-all, revoke on deactivate/suspend |
| `ux_user_sessions_refresh_hash` | user_sessions | refresh_token_hash | unique, `WHERE refresh_token_hash IS NOT NULL` | TS-002 refresh lookup |
| `ix_user_sessions_previous_hash` | user_sessions | previous_refresh_token_hash | btree, `WHERE previous_refresh_token_hash IS NOT NULL` | TS-002 refresh-reuse detection |
| `ux_user_sessions_push_token` | user_sessions | push_token | unique, `WHERE push_token IS NOT NULL AND revoked_at IS NULL` | TS-002 move a push token to the registering session |
| `ux_password_reset_tokens_hash` | password_reset_tokens | token_hash | unique | TS-002 reset/invite lookup |
| `ix_password_reset_tokens_user_open` | password_reset_tokens | user_id | btree, `WHERE used_at IS NULL` | TS-002 invalidate earlier tokens |
| `ux_admin_roles_name` | admin_roles | lower(name) | unique expression | TS-003 admin role name uniqueness |
| `ux_roles_company_name` | roles | company_id, lower(name) | unique expression | TS-003 role list sorted by name; uniqueness |
| `ix_user_roles_company_role` | user_roles | company_id, role_id | btree | TS-003 role-in-use check |
| (PK) `user_roles` | user_roles | company_id, user_id, role_id | PK | TS-003 effective permissions: roles of a user |
| (PK) `role_permissions` | role_permissions | company_id, role_id, module_code, action | PK | TS-003 effective permissions: permissions of roles |
| `ix_audit_log_company_occurred` | audit_log | company_id, occurred_at DESC, id DESC | btree | TS-004 company audit list by date range |
| `ix_audit_log_company_entity` | audit_log | company_id, entity_type, entity_id, occurred_at DESC | btree | TS-004 record history drawer |
| `ix_audit_log_actor_occurred` | audit_log | actor_user_id, occurred_at DESC | btree | TS-004 filter by actor |
| `ix_files_company` | files | company_id INCLUDE (size_bytes) | btree covering | TS-006 storage usage sum |
| `ux_idempotency_keys_user_key` | idempotency_keys | user_id, key | unique | TS-001 idempotency lookup/insert |
| `ix_idempotency_keys_expires` | idempotency_keys | expires_at | btree | TS-001 daily cleanup of expired keys |

Foreign keys that are joined or filtered (`company_status_history.company_id`, `user_sessions.user_id`, `password_reset_tokens.user_id`, `user_roles.role_id`) are covered by the indexes above; `users.photo_file_id`, `companies.logo_file_id`, `users.admin_role_id` are looked up only by primary key of the parent and need no index at PH-1 volumes.

### 3.3 Stock engine indexes (TS-017)
| Index | Table | Columns and order | Type / predicate | Serves |
|-------|-------|-------------------|------------------|--------|
| `ux_stock_items_company_type_ref` | stock_items | company_id, item_type, ref_id | unique | lookup of an item's stock row; lock query (`id = ANY` uses PK) |
| `ix_inventory_lots_fefo` | inventory_lots | company_id, stock_item_id, expiry_date NULLS LAST, received_at, id | btree, `WHERE qty_on_hand > 0` | TS-017.Q1 FEFO holdings (lots) |
| `ix_stock_batches_fefo` | stock_batches | company_id, stock_item_id, expiry_date NULLS LAST, received_at, id | btree, `WHERE qty_on_hand > 0` | TS-017.Q1 FEFO holdings (batches); stock on hand by batch |
| `ux_inventory_lots_company_item_number` | inventory_lots | company_id, stock_item_id, lot_number | unique | lot number uniqueness |
| `ux_stock_batches_company_item_number` | stock_batches | company_id, stock_item_id, batch_number | unique | batch number uniqueness |
| `ix_stock_movements_company_item_occurred` | stock_movements | company_id, stock_item_id, occurred_at DESC, id DESC | btree | ledger view per item (date range, paged) |
| `ix_stock_movements_company_source_ref` | stock_movements | company_id, source_type, source_id | btree | movements of a document (adjustment, later bills) |
| `ix_stock_adjustments_company_status_created` | stock_adjustments | company_id, status, created_at DESC | btree | adjustment list by status |
| `ix_approval_requests_company_status_requested` | approval_requests | company_id, status, requested_at DESC | btree | approval inbox (pending first) |

### 3.4 Migrations
EF Core migrations in `src/Kalgee.Migrations`, one migration per work batch (plus separate migrations for seeds), reviewed as SQL (`dotnet ef migrations script`); raw SQL inside migrations only for what EF cannot express (partial/expression indexes with `NULLS NOT DISTINCT`, CHECK constraints, append-only triggers). Migrations are tested from an empty database in every integration test run.

## 4. Sequence diagrams

**Login and refresh rotation (TS-002)**
```mermaid
sequenceDiagram
  participant U as User
  participant FE as Admin app / Mobile app
  participant API as Kalgee.Api
  participant AS as AuthService
  participant DB as PostgreSQL
  U->>FE: identifier + password
  FE->>API: POST /v1/auth/login (clientType, device)
  API->>AS: LoginAsync
  AS->>DB: users by ux_users_email / ux_users_mobile
  AS->>AS: lockout check, Argon2id verify, status + company status
  AS->>DB: insert user_sessions (refresh hash), audit 'login'
  AS-->>API: access JWT (sid, cid, rk) + refresh token
  API-->>FE: 200 (web: refresh in HttpOnly cookie; mobile: in body)
  Note over FE,API: 10 min later
  FE->>API: POST /v1/auth/refresh (cookie + X-Requested-With, or body)
  API->>AS: RefreshAsync
  AS->>DB: session by ux_user_sessions_refresh_hash (else previous hash = reuse -> revoke)
  AS->>AS: idle timeout and expiry check
  AS->>DB: rotate hash, last_activity_at
  AS-->>FE: new access + refresh token
```

**Impersonation ('login as', TS-006)**
```mermaid
sequenceDiagram
  participant SA as Super Admin (admin app)
  participant API as Kalgee.Api
  participant DB as PostgreSQL
  SA->>API: POST /v1/platform/companies/{id}/impersonation (own token, reason)
  API->>DB: insert user_sessions (impersonated_company_id), audit 'impersonation-start'
  API-->>SA: access token (cid = company, act = SA), 30 min, no refresh
  SA->>API: PATCH /v1/staff/{userId} (impersonation token)
  API->>DB: tenant filter = company; update + audit (actor SA, via_impersonation)
  SA->>API: POST /v1/platform/impersonation/end
  API->>DB: revoke session, audit 'impersonation-end'
```

**Stock posting (TS-017)**
```mermaid
sequenceDiagram
  participant C as Client
  participant API as Kalgee.Api (idempotency filter)
  participant SP as StockPostingService
  participant DB as PostgreSQL
  C->>API: POST /v1/stock/adjustments (Idempotency-Key)
  API->>DB: insert idempotency_keys (in_progress) or replay
  API->>SP: PostAsync(lines)
  SP->>DB: BEGIN; SET LOCAL lock_timeout; SELECT stock_items ... ORDER BY id FOR UPDATE
  SP->>DB: FEFO holdings (ix_*_fefo)
  SP->>SP: FefoAllocator -> allocation or shortfall
  alt shortfall
    SP->>DB: ROLLBACK
    API-->>C: 422 insufficient-stock (item, available, requested)
  else allocated
    SP->>DB: update holdings + on_hand, insert stock_movements, audit
    SP->>DB: COMMIT (with idempotency response)
    API-->>C: 201
  end
```

## 5. Technical risks and mitigations
| Risk | Mitigation |
|------|-----------|
| Tenant leak through a missed filter or a raw query | Convention-based global filter, fail-closed tenant context, cross-tenant write guard, allow-list for `IgnoreQueryFilters` (architecture test), cross-tenant suite over all endpoints (TS-007); database row-level security is a possible extra layer (OQ-T10) |
| Negative or double-counted stock under concurrency | TS-017 locking design, CHECK constraints, idempotent postings, concurrency and property tests |
| Token theft on the web | Access token in memory only, refresh in HttpOnly SameSite=Strict cookie with rotation and reuse detection, server-side idle timeout |
| Breaking the future mobile app | `/v1` contract tests and oasdiff backward-compatibility check from MS-1.1 on |
| Toolchain gaps (no Docker, old .NET SDK) | Must be fixed before WB-1.1.1 (intake §7); integration tests depend on Docker |
| Third-party library licences (PDF, barcode) | Decided at the milestone G2 with a licence check |

### 5.1 Open questions and contradictions
| # | Question / contradiction | Default used until answered | Owner |
|---|--------------------------|-----------------------------|-------|
| C-1 | REQ-001 AC 1 and the MS-1.1 milestone acceptance use "Products: view", but the Products module is built in WB-1.4.1 | MS-1.1 proves the rule on the `staff` module (API 403 + hidden controls); WB-1.4.5 re-runs it on Products | developer |
| C-2 | Example GSTIN `24AAAAA0000A1Z5` (REQ-006, WB-1.1.4, MS-1.1 acceptance) fails the GSTIN checksum that WB-1.1.4's tests require; the valid check character is 8 | Tests use `24AAAAA0000A1Z8` | developer: default accepted 2026-11-15 |
| C-3 | Company logo (WB-1.1.4) and profile photo (WB-1.1.3) need file storage, which the plan places in WB-1.2.4 / WB-1.4.1 | Minimal `files` + local-disk `IFileStorage` in WB-1.1.3; WB-1.2.4 adds provider settings | developer: default accepted 2026-11-15 |
| C-4 | REQ-031 / WB-1.4.3 AC "purchases at 50 and 60": purchases are PH-2 | PH-1 price history is fed by opening-stock and manual stock-in lots; purchase bills feed it from WB-2.1.3 | developer: default accepted 2026-11-15 |
| OQ-T1 | Who configures the inactivity timeout (REQ-003 "configurable"): platform or each company? | 30 min platform default; company override in `company_settings` (WB-1.3.1) | developer: default accepted 2026-11-15 |
| OQ-T2 | Lock window after 5 failed logins (REQ-NFR-002) | 15 minutes | developer: default accepted 2026-11-15 |
| OQ-T3 | Password policy beyond length | 8–128 characters, no composition rules | developer: default accepted 2026-11-15 |
| OQ-T4 | May users change their own email/mobile (login identifiers)? | No; managed by the Company Admin (staff) or Super Admin (Company Admin) | developer: default accepted 2026-11-15 |
| OQ-T5 | PAN must equal GSTIN characters 3–12 (validation) | Enforced | CA |
| OQ-T6 | Adjustment approval value (REQ-026 "a set value") default | Company setting, default 5,000 INR | developer: default accepted 2026-11-15 |
| OQ-T7 | Fair-use request limits per plan (REQ-010) | 600 requests/min per company, burst 100 | developer: default accepted 2026-11-15 |
| OQ-T8 | Are expired batches/lots allocatable by FEFO for sales and issues? | PH-1: yes (no rule given); decide before PH-2 sales | developer / CA: PH-1 default accepted 2026-11-15; still to settle with the CA before PH-2 sales |
| OQ-T9 | REQ-028 values every stock type at selling price, but raw material, packing and labels have no selling price | Selling-price valuation shown for finished goods only; others show cost | developer: default accepted 2026-11-15 |
| OQ-T10 | PostgreSQL row-level security as a second tenant guard (stack-postgresql default) is not in SD-105 | Not built in PH-1; decide at G2 (SEC-004) | developer: not built in PH-1, accepted 2026-11-15 (R-1 stays open) |
| OQ-T11 | Email and mobile unique across the whole platform (one person cannot be staff in two companies with the same email) | Unique platform-wide | developer: default accepted 2026-11-15 |
