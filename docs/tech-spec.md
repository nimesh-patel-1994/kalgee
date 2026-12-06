# Technical Specification — ERPKalagee

> Per-feature technical design. Stack rationale lives in `SystemDesign.md`; link to it, do not repeat it.
> Owned by the `tech-spec` skill. Every item traces to one or more `REQ-*` IDs.
> Scope: **PH-1 only**. MS-1.1 (WB-1.1.1 to WB-1.1.5) in full detail; MS-1.2 in full detail (G2 approved 2026-11-29); MS-1.3 in full detail (G2 approved 2026-12-05); MS-1.4 at item level (full detail is written at its G2 after reading the real code). The stock engine (TS-017) has its full design now because it is the riskiest part.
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
  11. **Email:** `IEmailSender` with an SMTP implementation pointed at Mailpit in development (real provider settings come in WB-1.2.3); templates are plain text + simple HTML with no user-controlled HTML.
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
  10. **Files (foundation for REQ-126):** `POST /v1/files` multipart (`file`, `purpose` avatar|company-logo in PH-1; more purposes from WB-1.4.1). Limits: images ≤ 2 MB, type checked by magic bytes (PNG, JPEG, WebP), stored outside the web root under a random key (`files/<companyId|platform>/<uuid>`), via `IFileStorage` with a local-disk implementation (provider settings arrive in WB-1.2.3). `GET /v1/files/{fileId}` streams with `Content-Disposition`, `X-Content-Type-Options: nosniff`, tenant-checked (company files filtered; platform files readable by any signed-in user only for purpose company-logo of their own company or by the Super Admin).
- Data model changes: `modules`, `admin_roles`, `admin_role_permissions`, `roles`, `role_permissions`, `user_roles`, `files`; `users.admin_role_id`, `users.photo_file_id`; `companies.permissions_version`.
- Error handling and edge cases: deleting a role still assigned → 409 `role-in-use`; role names unique per company (case-insensitive) → 409 `role-name-taken`; an action not allowed by a module (e.g. `export` on `roles`) → 400; uploading over the limit → 413 with the limit in the problem body; wrong type → 415.
- Open risks: REQ-001 AC 1 names "Products", which exists only from WB-1.4.1; MS-1.1 proves the rule on the `staff` module and WB-1.4.4 re-runs it on Products (see section 5.1, C-1).

### TS-004 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Activity and audit trail
- Implements: REQ-004, REQ-NFR-005
- Components touched: backend (`AuditInterceptor`, `AuditQueryService`), frontend (record history drawer)
- Technical flow:
  1. Entities marked `IAudited` are captured by a `SaveChangesInterceptor` in the **same transaction** as the change: action `create` / `update` / `delete` / domain actions (`status-change`, `deactivate`, `impersonation-start`, …), `changes` jsonb `{ field: { old, new } }` for changed properties only.
  2. Properties marked `[AuditMasked]` (password hash, token hashes, secret values, later bank account numbers) are written as `"***"`; `[NotAudited]` properties (row version, `last_activity_at`) are skipped.
  3. Actor from the request: `actor_user_id`, `actor_role_kind`, `via_impersonation`; `company_id` = tenant of the changed row (or the impersonated company), null for platform rows; `ip`, `trace_id`. Jobs write `actor_user_id = null`, `actor_role_kind = system`.
  4. Immutability: no update/delete API; a trigger `trg_audit_log_append_only` always raises on `UPDATE`/`DELETE` (no session bypass); the offboarding retention purge in WB-1.2.3 must use a separate database role.
  5. Query `GET /v1/audit-log` (permission `audit:view`; filters `entityType`, `entityId`, `actorUserId`, `from`, `to`; paged, newest first). The Super Admin's platform activity log (filter by company and actor) is WB-1.2.3 (TS-011).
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
  6. **Delete** `DELETE /v1/platform/companies/{id}`: soft delete (`deleted_at`), sessions revoked, company hidden from lists by default (`includeDeleted=true` shows it); data removal is the offboarding flow (WB-1.2.3).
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
- Error handling and edge cases: impersonating a suspended company is allowed for support (read and fix) but shown in the banner; a deleted company is refused (404), as is one with an open offboarding request (422 `offboarding-open`), and starting an offboarding ends the company's open login-as sessions; a Company Admin or staff calling these endpoints → 403.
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

### MS-1.2: detailed design (G2 approved 2026-11-29)
Assumptions marked **(OQ-n)** are listed in section 5.1 and had their defaults accepted at G2 on 2026-11-29.

### TS-021 [IMPLEMENTED 2026-11-29 17:52] @PH-1 @WB-1.2.1 Database least privilege: owner, application and purge roles
- Implements: REQ-NFR-005, REQ-024 and REQ-025 (database guard), SEC-BE-009
- Built first in WB-1.2.1, as its own change set with its own security review, before any new table.
- Components touched: `docker-compose.dev.yml`, `ops/db/roles.sql`, `run/run.json`, `.env.example`, CI workflow, `DesignTimeDbContextFactory`, API startup, integration test fixtures
- Technical flow:
  1. Three login roles: **owner** (`kalgee`, owns the schema, runs migrations), **application** (`kalgee_app`, the only role of the running API), **purge** (`kalgee_purge`, used only by the retention job of TS-011). None of the last two is superuser, `CREATEDB`, `CREATEROLE`, `BYPASSRLS` or a member of the owner.
  2. `ops/db/roles.sql` is idempotent: creates the two roles if missing and sets their passwords from `psql` variables. It runs as a one-shot Docker Compose service (the PostgreSQL image has `psql`) on **every** start, so an existing development volume is upgraded without being recreated. No password is written in a migration. Dev-only defaults sit in compose and `.env.example`, like the owner's today; deployed environments take them from the secret store.
  3. Grants are a migration: `REVOKE CREATE ON SCHEMA public FROM PUBLIC`; application role gets `USAGE` on the schema, `SELECT, INSERT, UPDATE, DELETE` on all tables and `USAGE, SELECT` on sequences, plus `ALTER DEFAULT PRIVILEGES` for later tables; then `REVOKE UPDATE, DELETE, TRUNCATE ON audit_log` and all rights on `__EFMigrationsHistory`. Purge role gets `SELECT, DELETE` on tenant tables only. Every later append-only table (`stock_movements`, WB-1.4.2) adds the same revoke in its own migration.
  4. Connection strings: `ConnectionStrings__Default` = application role; `ConnectionStrings__Migrations` = owner (read only by `dotnet ef` and CI; `DesignTimeDbContextFactory` requires it); `ConnectionStrings__Purge` = purge role. `start.cmd` applies roles, then migrations as owner, then starts the API.
  5. **Startup guard:** the API checks `current_user` and refuses to start (clear log message, no secrets) if it is a superuser, owns any application table, or may create objects in the schema. No setting turns the guard off.
  6. Tests run the API as the application role against the Testcontainer; a separate owner connection exists only for set-up DDL used by tests (for example the failing-audit test).
- Data model changes: roles and grants only.
- Error handling and edge cases: a missing role or password fails the start with the role name; the smoke script and `testdata.ps1` keep working (checked in the batch).
- Open risks: R-1 (row-level security) stays open; this change makes it possible later. The API process also holds the purge credential, used by one job; a separate worker process is decided with hosting.

### TS-008 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.1 Plans and subscription lifecycle with the job runner
- Implements: REQ-008, REQ-009
- Components touched: `Domain/Subscriptions` (`Plan`, `Subscription` state machine, `BillingPeriod`), `Application/Subscriptions` (`PlanService`, `SubscriptionService`, `SubscriptionExpiryJob`), `Infrastructure/Jobs`, admin screens
- Technical flow:
  1. **Plans:** name, `planType` `inventory` | `inventory_ecommerce`, up to one row per cycle `weekly` | `monthly` | `yearly` with price, trial days, grace days, max staff, max products, max orders per month, API requests per minute (optional), eCommerce flag and enabled module codes. A limit left empty means unlimited. `ecommerce = true` is refused on type `inventory` (422 `ecommerce-not-in-plan-type`). Archived plans cannot be assigned.
  2. **Snapshot:** a subscription copies price, grace days and limits from the plan cycle when it is assigned, renewed, upgraded or downgraded. Editing a plan changes no running subscription.
  3. **Dates:** `date` values in the company timezone; `endDate` is inclusive. End = start + 7 days, 1 month or 1 year, minus one day (a month-end start stays at month end).
  4. **Statuses:** `trial`, `active`, `grace`, `expired`, `paused`, `cancelled`. **Actions** (`applySubscriptionAction`, with reason): `assign` (no current subscription; trial when trial days > 0), `upgrade`, `downgrade` (both apply the new limits at once; dates unchanged; no proration, **OQ-12**), `renew` (extends by one cycle from the current end), `pause`, `resume` (end date moves by the paused days), `cancel` (ends at the end date, no grace; undone by `renew`). Anything else → 422 `invalid-subscription-action`. One current subscription per company (partial unique index; a lost race → 409).
  5. **Company status follows:** trial → `trial`; active → `active`; grace → `expired` (users still sign in and see a banner); expired → `suspended` with all sessions revoked. `company_status_history` gets a `source` (`manual` | `subscription`). A renewal or payment reactivates only a suspension whose source is `subscription`; a manual suspension is lifted only by the Super Admin. A manual reactivation follows the latest subscription as of today (a paused one becomes `active`, decision c below) and is refused with 422 `invalid-status-transition` when it has ended. A cancelled subscription that reaches its end suspends the company. `assign` after expiry lifts a subscription suspension. `pause` is allowed only while `active` and not past the end date. Once a subscription has run out (past grace, or past the end when cancelled), upgrade, downgrade and cancel are refused even before the job records it; assign may answer 409 until the next job run, while renew stays available. Decided 2026-11-29 (CHG-035, built in WB-1.2.2): (a) a start date after the company's today is refused (400 on `startDate`); (b) the Super Admin may manually suspend a company already suspended by its subscription, and a renewal or payment then does not lift it; (c) a manual reactivation of a company with a paused subscription sets it to `active`. These replace any conflicting sentence above.
  6. **Job runner:** in-process `BackgroundService` ticking every 15 minutes; each job takes a PostgreSQL advisory lock, is idempotent for the company's local date, and writes `job_runs` (job, started, finished, counts, error). No new library (Hangfire only if a dashboard or retries are needed later).
  7. **Expiry job:** for each current subscription not paused: today > end → grace (event, company `expired`); today > end + grace days → expired and company suspended (REQ-009 AC 1: with 3 grace days this happens on day 4). A trial that ends follows the same path. One failing company is logged and does not stop the others.
  8. Companies without a subscription (those created in MS-1.1) are left alone and have no limits (**OQ-13**).
  9. `Subscription` and `SubscriptionEvent` are a deliberate BE-REV-006 exception: they have a fail-closed query filter and no tenant-context writer; any later company-side writer must prove ownership.
- Data model changes: section 3.5.
- Error handling and edge cases: actions on a deleted company → 404; stale `version` → 409; the same `Idempotency-Key` replays the first result.
- Open risks: one API instance runs the jobs; the advisory lock keeps two instances safe.

### TS-009 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.2 Plan limits, fair-use metering and notifications foundation
- Implements: REQ-009 (reminders), REQ-010, REQ-123
- Components touched: `Application/Limits`, `Application/Notifications`, rate limiter, `PermissionService`, email templates, admin screens
- Technical flow:
  1. **Limits:** `ILimitService` replaces `NoPlanLimits`. Inside the creating transaction it takes an advisory lock on the company, counts and refuses with 422 `plan-limit-reached` (`limit`, `used`, `max`, `upgradeHint`), so two parallel creates cannot pass the limit. Staff count = staff users that are `invited` or `active`; activating a deactivated user checks again. Products and monthly orders use the same service when those modules arrive (WB-1.4.1, PH-2). A downgrade below current usage removes nothing; new creates are refused.
  2. **Modules:** effective permissions are intersected with the subscription's enabled modules. `dashboard`, `staff`, `roles`, `audit` and `settings` are always on. eCommerce off removes the eCommerce modules (REQ-008 AC 2). Changing the subscription bumps `permissions_version`.
  3. **Fair use:** token bucket per `company_id` for authenticated company requests (including login-as): default 600 per minute, burst 100, overridable per plan cycle (OQ-T7, accepted); 429 `rate-limited` with `Retry-After`. Super Admin, health and anonymous routes keep their own limits. `shortcut(BE-025)`: counters live in one instance's memory.
  4. **Metering:** API requests are counted in memory and added to `usage_counters` (company, metric, period `yyyy-MM`) every 60 seconds and at shutdown. Staff and product usage stay live counts, so nothing can drift. `getCompanyUsage` gains the plan maximums.
  5. **Notifications:** `INotificationService.Notify(users, type, title, body, link, dedupeKey)` writes the in-app row in the caller's transaction and queues email after commit when the user's preference allows it. Types now: `subscription-expiring`, `subscription-expired`, `payment-received`. In-app cannot be switched off; email can, per type (REQ-123 AC 2). Text is plain; links are app-relative paths. Read, read-all and preference routes act only on the caller's own rows and refuse login-as tokens.
  6. **Reminder job:** 7, 3 and 1 days before the end date, to the Company Admin; `dedupeKey` `sub:{id}:{endDate}:{days}` makes a second run silent.
- Data model changes: section 3.5.
- Error handling and edge cases: email failure is logged and never undoes the in-app row; another user's notification id → 404.
- Open risks: the email queue is in memory (existing sender); an email queued during a restart is lost.

### TS-010 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.2 Subscription invoices and manual payments
- Implements: REQ-011 (invoices, manual payments, history)
- Components touched: `Domain/Billing` (`SubscriptionInvoice`, `TaxSplit`, `InvoiceNumber`), `Application/Billing`, `Infrastructure/Pdf`, admin screens
- Technical flow:
  1. **Billing settings** (first section of `platform_settings`): legal name, GSTIN (validated like a company's), address, SAC code, GST rate, invoice prefix. Issuing is refused with 422 `billing-settings-missing` until all are saved; nothing is pre-filled (**OQ-14**). `getPlatformSettings` and `updatePlatformSettings` are built here with the full contract shapes; the other sections and the secrets arrive with TS-011.
  2. **Issue:** from a subscription for a period. Taxable value = plan price (tax added on top, **OQ-14**); supplier and company state codes equal → CGST and SGST at half the rate each, otherwise IGST; each tax rounded half-up to 2 decimals. Names, addresses, GSTINs, SAC, rates and amounts are stored as a snapshot and never recalculated.
  3. **Number:** `<prefix>/<yy><yy>/<5 digits>` per financial year (April start), at most 16 characters, allocated from `document_sequences` under a row lock inside the insert transaction, so there are no gaps or repeats. One invoice per subscription and period (unique index) → 409 `invoice-exists`.
  4. **Renewal invoice job:** issues the next period's invoice 7 days before the end date for a subscription that is not cancelled or paused (**OQ-15**). A `renew` action issues it too.
  5. **PDF:** rendered on demand from the snapshot with MigraDoc/PDFsharp (MIT licence) and an embedded open-licence font (**OQ-16**). The layout needs the CA's confirmation (listing §4.21).
  6. **Manual payment:** method, reference, paid date, amount equal to the amount due (no part payments); `Idempotency-Key` required. In one transaction: payment row, invoice `paid`, subscription end moved to the invoice's period end when it is later (so a prior `renew` is not counted twice), company reactivated per TS-008 step 5, notification to the Company Admin.
  7. **History:** payments per company, newest first.
- Data model changes: section 3.5.
- Error handling and edge cases: paying a paid invoice → 422 `invoice-not-payable`; wrong amount → 422 `amount-mismatch`; invoice cancellation and credit notes are not in this milestone (**OQ-17**).
- Open risks: tax treatment and invoice wording are not confirmed by a CA.

### TS-022 [IMPLEMENTED 2026-11-30 09:39] @PH-1 @WB-1.2.3 Razorpay payments for subscriptions
- Implements: REQ-011 (online payment)
- Components touched: `Application/Billing` (`IPaymentGateway`, `RazorpayWebhookService`), `Infrastructure/Razorpay`, secret store (TS-011), Company Admin billing screen
- Technical flow:
  1. Settings: key id, key secret and webhook secret, stored in the secret store. Missing → 422 `online-payment-not-configured` and the button is hidden.
  2. **Order:** the Company Admin asks for an order for an own unpaid invoice; the server computes the amount in paise from the invoice, creates the Razorpay order through a named `HttpClient` (fixed host, timeout), stores a payment row `created` and returns order id, key id and amount. An open order for the same amount is reused. A failed payment allows a new order (retry).
  3. **Checkout** runs in the browser. Its success callback only shows "Waiting for confirmation"; the browser never marks anything paid.
  4. **Webhook** `POST /v1/webhooks/razorpay` (anonymous, per-IP limit, body ≤ 64 KB): HMAC-SHA256 of the **raw bytes** with the webhook secret, constant-time compare with `X-Razorpay-Signature`; bad → 400, security log and audit entry without the body (REQ-011 AC 2). Events are recorded once by `X-Razorpay-Event-Id`. `payment.captured` and `order.paid`: order id, amount and currency must match the stored row, then the transaction of TS-010 step 6 runs once (REQ-011 AC 1). `payment.failed`: row `failed`. A second captured payment for a paid invoice is stored as `excess` for a manual refund. Unknown events and orders → 200, recorded as ignored.
  5. **Suspended companies** cannot sign in, so they cannot pay online; the Super Admin records their payment (**OQ-18**).
- Data model changes: `webhook_events`; Razorpay columns of `subscription_payments`.
- Error handling and edge cases: gateway error or timeout → 502 `payment-gateway-error`, nothing marked; processing failure → 500 so Razorpay sends the event again (the event row commits with the effect).
- Open risks: automation signs its own events with a test secret and uses a fake gateway. A real test-mode checkout and delivered webhook passed on 2026-12-05 (BE-M-001, developer, local development server); a failed test-mode payment and its `payment.failed` webhook passed the same day.

### TS-011 [IMPLEMENTED 2026-11-30 09:39] @PH-1 @WB-1.2.3 Platform administration
- Implements: REQ-004 (Super Admin activity log), REQ-013, REQ-014, REQ-015, REQ-016, REQ-017
- Components touched: `Application/Platform`, `Application/Secrets`, jobs, admin screens
- Technical flow:
  1. **Secret store:** `ISecretStore` over `secret_values` (scope, name, ciphertext, nonce, tag, key version, `last4`), AES-256-GCM with a new 96-bit nonce per write, scope and name as additional data, master key `Secrets:MasterKey` from user-secrets or the secret store. API fields are write-only; reads return `configured` and `last4`; every use is logged. No master key → secret writes and uses fail with 422 `secret-store-not-configured`; the rest of the API runs.
  2. **Settings:** sections `billing`, `email`, `sms`, `whatsapp`, `storage`, `bankVerification`, `taxTemplates`, `retention`. Email settings replace the configured SMTP values when saved. Storage offers `local` only until hosting is chosen. SMS, WhatsApp and bank verification are stored, not called. `bankVerification.configured` is exposed for PH-3, where it blocks saving bank details (REQ-016 AC 2 is proven there).
  3. **Dashboard:** companies not deleted: total, trial, active, expired (company `expired` or suspended by subscription), suspended manually; new signups per month (12 months); subscriptions ending within `days` (default 7); revenue by plan = taxable value of paid invoices in the range.
  4. **Reports** `revenue` | `churn` | `plan-distribution` with a date range, returned as `rows`. Churn per month = subscriptions that expired or were cancelled ÷ subscriptions current at the start of the month.
  5. **Announcements:** kind `announcement` | `maintenance`, title, plain-text body, start and end. Every signed-in company user sees active ones not yet dismissed; dismissal is per user (REQ-014).
  6. **Compliance profiles** are seeded: `food` (FSSAI: veg or non-veg, ingredients, nutrition per 100 g/ml, allergens, storage), `packaged` (Legal Metrology: manufacturer or packer, generic name, net quantity, consumer care, country of origin), `other` (none). **Global categories:** name, optional parent (two levels), profile; unique name under a parent; delete refused with children (and, from WB-1.3.2, when used).
  7. **Activity log:** `audit_log` rows with `actor_role_kind = super_admin`, filtered by company, actor and date range.
  8. **Offboarding:** start needs the company name typed exactly and a reason; the company is suspended (source `offboarding`), sessions revoked, `retention_until` = today + retention days (default 90, minimum 30, **OQ-19**). While a request is open the renewal invoice, reminder and expiry jobs leave the company out; after a cancel the next expiry run catches up. Status `requested` → `exporting` → `exported` | `export-failed` → `deleted`, or `cancelled`. **Export job:** zip with one CSV per tenant table plus the company row, users and audit trail, and the uploaded files; password hashes, token hashes and secrets are never included; CSV cells are formula-safe. Download is Super Admin only and audited. **Cancel** is possible until deletion. **Deletion job:** only for `exported` requests with today > `retention_until`; one transaction through the purge role (the audit trigger allows `DELETE` for `kalgee_purge` only), files removed after commit, retried safely. Kept: the offboarding record, platform audit entries, subscription invoices and payments, and a bare company row (name, GSTIN, `purged_at`) that they refer to; the GSTIN and PAN unique indexes then ignore purged rows (**OQ-20**).
- Data model changes: section 3.5.
- Error handling and edge cases: a second open request → 409 `offboarding-open`; download before `exported` → 422 `export-not-ready`; a failed export blocks deletion and can be restarted by cancelling and starting again.
- Open risks: legal retention periods are not confirmed; large exports run in the API process.

### TS-023 [IMPLEMENTED 2026-11-30 09:39] @PH-1 @WB-1.2.4 History panel names (rest of BUG-004)
- Implements: REQ-004, REQ-NFR-005
- Technical flow: `listAuditLog` and `listPlatformAuditLog` add `labels` (id → name) per entry for referenced ids (`companyId`, `adminRoleId`, photo and logo file ids, role ids, user ids), resolved in one batch per page inside the caller's tenant scope; an id the caller may not see or that no longer exists gets no label and is shown as "Unknown". The panel shows the label instead of the id.
- Data model changes: none.

### MS-1.3: detailed design (G2 approved 2026-12-05)
Written on 2026-12-05 after reading the code of MS-1.1 and MS-1.2. Reused, not redesigned: `Company` and `CompanyProfile` (TS-005), `ISecretStore` over `secret_values` (TS-011 step 1), `PlanLimitService` counting and the subscription snapshot (TS-008, TS-009), `listMySubscriptionInvoices` and the company invoice page (TS-010, TS-022), `global_categories` and `compliance_profiles` (TS-011 step 6), `Gstin` and `gst_states` (TS-005), `IFileStorage`/`FileService` (TS-003), `IScheduledJob` runner (TS-008 step 6), `IAuditWriter` and the audit interceptor (TS-004), `SafeCsv` (TS-011 step 8), the module catalogue (`categories`, `brands`, `units`, `suppliers`, `tax` already seeded), tenant filter and guard (TS-001), the database roles (TS-021). Assumptions marked **(OQ-n)** are in section 5.1 with their defaults. Pattern per use case: application service method, command (`create*`, `update*`, `delete*`, `confirm*`) or read query (`get*`, `list*`), one endpoint each (SD-101); every query names its index in section 3.6 (SD-104).

### TS-012 [IMPLEMENTED 2026-12-05 20:31] @PH-1 @WB-1.3.1 Company settings, Master Configuration, encrypted keys and the subscription view
- Implements: REQ-059, REQ-060, REQ-NFR-008, REQ-003 (company idle timeout, OQ-T1)
- Components touched: `Domain/CompanySetup` (`CompanySettings`, `StockRules`, `FeatureCatalogue`, `FeatureState`, `MasterConfigurationEntry`), `Application/CompanySetup` (`CompanyProfileService`, `CompanySettingsService`, `MasterConfigurationService`, `MySubscriptionService`, `IIdleTimeoutResolver`, `IFeatureGate`, `IFeatureKeyValidator`), `Application/Secrets` (`SecretScopes.Company(id)`), `Application/Files/FileService` (logo delta), `Application/Auth` (`AuthService`, `SessionService` read the resolver), `Infrastructure/Offboarding` (export allow-list, purge), `Api/Endpoints/CompanySetupEndpoints.cs`, admin screens UI-033 to UI-035.
- Technical flow:
  1. **Profile** (`getCompanyProfile` read, `updateCompanyProfile` command): the tenant's `companies` row is loaded by `ITenantContext.CompanyId` (never from the route). PATCH applies the sent fields of name, logo, address and contacts through `Company.Apply` with the current currency, timezone and financial-year month, which stay with the Super Admin (OQ-25); GSTIN and PAN are not in the schema (REQ-006). Stale `version` → 409.
  2. **Logo (delta to TS-003 step 10, already announced in the contract):** `uploadFile` with purpose `company-logo` is allowed for role kind `company_admin` and stored as a file of the company (`company_id` = tenant). The profile accepts a `company-logo` file of the own company, or keeps the current one (a platform logo set by the Super Admin). `getFile`: the Super Admin may read any `company-logo` file, so the company detail screen still shows a logo the company uploaded.
  3. **Settings** (`getCompanySettings` read, `updateCompanySettings` command): one `company_settings` row per company, created by the first save. GET without a row returns the defaults (OQ-36) with `version` 0; PATCH applies only the fields sent (presence tracked as in `CompanyService`), compares `version` (row version, or 0 when there is no row); two first saves at once → the unique index → 409 `conflict-version`. Rules: FSSAI 14 digits; IFSC `^[A-Z]{4}0[A-Z0-9]{6}$`; invoice prefix `^[A-Z0-9]{1,5}$`, so `<prefix>/<yyyy>/<5 digits>` stays within 16 characters (listing §4.21; numbering itself runs in PH-2 through `document_sequences`); 1 to 3 distinct expiry alert days 1–365, stored in descending order; approval value 0 to 99,999,999.99; idle timeout 5–240 minutes or empty; RMC price basis `latest | average | batch_actual`. `stockRules` is the Domain constant `StockRules { Fefo = true, NegativeStockAllowed = false }`, never stored and not accepted on input (REQ-059 AC 1).
  4. **Bank account number (REQ-NFR-008):** write-only `bankAccountNumber` (9–18 digits) goes to `ISecretStore.SetAsync(SecretScopes.Company(companyId), "bank.accountNumber")`; the response shows `{ configured, last4 }` from `ListAsync`, so it is never decrypted for display. No master key → 422 `secret-store-not-configured`. Bank name, branch, IFSC and holder are ordinary columns. Decryption happens only when sales invoices print it (PH-2), and every use is logged.
  5. **Idle timeout (OQ-T1):** `IIdleTimeoutResolver.GetMinutesAsync(companyId?)` returns the company override or `Auth:IdleTimeoutMinutes`; memory cache 60 s per company, evicted on save on this instance. `AuthService` (login response `idleTimeoutMinutes`, refresh check) and `SessionService` (per-request check) use it instead of the option. Super Admin sessions use the platform value; login-as sessions the company's.
  6. **Feature catalogue** (Domain, static, fixed order):

     | Code | Group | Fields (* required) | Keys (all required) | Active when |
     |------|-------|---------------------|---------------------|-------------|
     | `whatsapp` | messaging | provider*, senderId* | apiKey | on, fields, keys |
     | `sms` | messaging | provider*, senderId* | apiKey | on, fields, keys |
     | `email` | messaging | host*, port*, fromAddress*, username | password | on, fields, keys |
     | `store_razorpay` | payments | none | keyId, keySecret, webhookSecret | on, eCommerce in plan, keys |
     | `cod` | payments | none | none | on, eCommerce in plan |
     | `custom_domain` | website | domain* (host name, stored, never fetched, SEC-015) | none | on, eCommerce in plan, fields |
     | `ecommerce_settings` | website | none (placeholder; fields arrive in PH-4) | none | on, eCommerce in plan |
     | `production_rmc` | modules | none | none | on |
     | `payroll` | modules | none | none | on |
     | `default_tax` | tax | CGST, SGST, IGST shown read-only from `company_tax_defaults` | none | defaults saved (not editable here, OQ-22) |
     | `ca_monthly_pack` | ca | caName*, firmName*, caMobile*, caEmails* (1–5, at least one not CC) | none | on, fields (the switch is "monthly CA sending") |
     | `ca_include_salary` | ca | none | none | on |
  7. **Active rule** (`FeatureState.Evaluate`, pure, unit-tested), first match wins: switched off → `switched-off`; needs eCommerce and the current subscription's `ecommerce` is false → `not-in-plan`; a required field missing → `fields-needed`; a required key not saved → `keys-needed`; else active. `default_tax`: active when tax defaults are saved, else `not-set`. Evaluated on every read, never stored, so a later plan change or key save shows at once. The admin app shows `fields-needed` as "Details and keys needed" when a required key is also not saved (CHG-074). `missing` lists the field or key names. Later phases ask `IFeatureGate.IsActiveAsync(code)` (same evaluation) before they use a provider.
  8. **Save** (`updateMasterConfigurationFeature` command, one transaction): `default_tax` → 422 `feature-managed-elsewhere`; a settings field the feature does not take → 400 on that field; switching a store feature from off to on without eCommerce in the plan → 422 `ecommerce-not-in-plan` (switching off is always allowed); keys sent without a master key → 422 `secret-store-not-configured`; each key value checked by the feature's `IFeatureKeyValidator` without any outbound call (PH-1: Razorpay key id starts with `rzp_test_` or `rzp_live_`; others 8–500 characters, no spaces) → 400 on `secrets[i].value`, nothing saved. Then upsert `master_configuration` (row version, or 0 when new), `ISecretStore.SetAsync(SecretScopes.Company(companyId), "<featureCode>.<keyName>")` per key, one security event `secret-saved` per key through `IAuditWriter` (company, feature, key name; never the value), save (the entry is audited by the interceptor), return the evaluated feature. Switched on without keys → 200 with `active = false`, `inactiveReason = keys-needed`, `missing = [apiKey]` (REQ-060 AC 1).
  9. **Masking and access:** keys are never returned: reads use `ListAsync` (last 4 characters, nothing decrypted; REQ-060 AC 2, REQ-NFR-008 AC 1); keys are replaced, never removed (OQ-26); a decryption by a later provider writes a `secret-used` security event with the company. Every route `RequireCompanySetup` (Company Admin or login-as): staff → 403 (REQ-060 AC 3); the Super Admin during login-as may change them, audited as impersonation.
  10. **Subscription view** (`getMySubscription` read): latest subscription of the tenant (`ix_subscriptions_company_created`, same query as `PlanLimitService.Latest`), `renewalDate` = end date + 1 day, null when cancelled at the end, paused or absent (OQ-37); usage: staff = invited and active staff users (the count the limit uses, so "3 of 5" matches the refusal at 5, REQ-059 AC 2), products and orders 0 until their modules exist (as `UsageService`), storage = sum of the company's file sizes (`ix_files_company`); maximums from the subscription snapshot. Invoices stay `listMySubscriptionInvoices` (built in WB-1.2.2); nothing else in billing changes.
  11. **Offboarding coverage:** `company_settings` and `master_configuration` join the export allow-list (`CompanyExportReader`) and the purge list (`CompanyPurger`), with purge grants in their migration. The purge also runs `delete from secret_values where scope = @scope` with the scope built in code from the company id (the purge role gets `select, delete on secret_values`; platform rows have another scope). Company keys are never exported.
- Data model changes: `company_settings`, `master_configuration` (section 3.6); company keys and the bank account number are rows of `secret_values` with scope `company:<id without dashes>`.
- Error handling and edge cases: a deleted or suspended company cannot sign in, so it reaches none of this; impersonation writes are attributed to the Super Admin; concurrent saves of one feature → 409; a master key that changed since a key was saved → `ReadAsync` throws, the gate reports the feature inactive with `keys-needed` and the error is logged (the key must be saved again).
- Open risks: company keys share the platform table, protected by scope discipline (BE-REV-025) rather than the tenant filter; SEC-BE-017.

### TS-013 [IMPLEMENTED 2026-12-06 00:03] @PH-1 @WB-1.3.1 @WB-1.3.2 Catalogue masters
- Implements: REQ-020, REQ-085 (supplier GSTIN)
- Components touched: `Domain/Masters` (`Unit`, `UnitConversion`, `UnitConverter`, `Category`, `Brand`, `Supplier`), `Application/Masters` (`UnitService` (WB-1.3.1), `CategoryService`, `BrandService`, `SupplierService` (WB-1.3.2)), `Application/Reference/ReferenceDataService` (compliance profiles), `Application/Platform/GlobalCategoryService` (delete check), `Api/Endpoints/MasterEndpoints.cs`, screens UI-036 to UI-039.
- Technical flow:
  1. **Units** (WB-1.3.1): code (`^[A-Za-z0-9._-]{1,10}$`, unique per company without regard to case), name, allowed decimals 0–3. Delete refused with 422 `unit-in-use` while a conversion uses it (from WB-1.4.1 also stock items).
  2. **Conversions:** "1 from-unit = factor to-units", factor > 0, at most 1,000,000 and 6 decimals. One conversion per from-unit; the to-unit has no conversion of its own and the from-unit is no other conversion's to-unit, so base units are leaves and there are no chains or loops (422 `invalid-conversion`; a second conversion of the same from-unit → 409 `conversion-exists`). Corrected by delete and create (OQ-28).
  3. **`UnitConverter`** (Domain, pure, `decimal`): same unit → q; direct a→b → q × f; inverse b→a → q ÷ f; through a shared base (a→c, b→c) → q × fa ÷ fb; otherwise 422 `no-conversion`. Rounded half away from zero to the to-unit's decimals, `rounded` true when that changed the value. 1 box = 12 pcs, 2 box → 24 pcs (REQ-020 AC 2).
  4. **Categories** (WB-1.3.2): own rows in `categories` (tenant), global rows in `global_categories` (platform table without a tenant filter, read-only here). `listCategories` (read query TS-013.Q1) is one EF `Concat` (UNION ALL) of both projections with `isGlobal`, filters `scope`, `parentId`, `topLevelOnly`, `q`, ordered by `lower(name), id`, counted per part. Update or delete of a global id → 422 `global-category-read-only`; an id in neither → 404 (REQ-020 AC 1).
  5. **Parents (OQ-29):** a sub-category sits under an own top-level category (`parent_id`) or a global top-level category (`global_parent_id`), never both; two levels as for global categories (TS-011); a category with sub-categories stays top-level (422 `invalid-parent`). Every category has a compliance profile; the form pre-fills a sub-category with its parent's.
  6. **Names:** unique under the same parent per company (`ux_categories_company_parent_name`); also refused with 409 `category-name-taken` when a global category has that name at the same place (top level against global top level; under a global parent against its global sub-categories), checked in the service.
  7. **Delete own category:** refused with 422 `category-in-use` while it has sub-categories (products from WB-1.4.1).
  8. **Global category delete (delta to BE-031):** the foreign key `categories.global_parent_id → global_categories(id)` makes the platform delete fail while a company uses it; `GlobalCategoryService.DeleteAsync` maps the foreign-key violation (SQLSTATE 23503) to 422 `category-in-use`, so no cross-tenant query is added. In the same way a global top-level category with company categories under it cannot get a parent: the trigger `trg_global_categories_stays_top` refuses the change (SQLSTATE 23001, mapped by `UpdateAsync` to 422 `category-in-use`), and `trg_categories_global_parent_is_top` keeps a company category under a top-level global one when both change at once (23503, `invalid-parent`).
  9. **Compliance profiles for companies:** `listReferenceComplianceProfiles` returns the seeded profiles to any signed-in user (`listComplianceProfiles` stays Super Admin only).
  10. **Brands:** name unique per company without regard to case; delete is free until products exist (WB-1.4.1 adds `brand-in-use`).
  11. **Suppliers:** GSTIN optional (unregistered suppliers exist); when sent it is parsed by `Gstin` (upper-case, format, state code, checksum; TS-005) and the state code and PAN are derived; a sent `stateCode` that differs → 400 on `stateCode`; without GSTIN `stateCode` is required and must exist in `gst_states`. Invalid GSTIN → 400 on `gstin`, nothing saved (REQ-085 AC 1). Name unique per company (OQ-30), GSTIN unique per company (partial unique index). No delete: `active` false hides a supplier from pickers (purchases refer to it in PH-2).
  12. All master entities are `IAudited`, creates accept `Idempotency-Key`, edits need `version`, ids of another company give 404 (tenant filter). Lists are sorted by name (units by code); `q` searches name (and GSTIN prefix for suppliers).
- Data model changes: `units`, `unit_conversions` (WB-1.3.1); `categories`, `brands`, `suppliers` (WB-1.3.2); section 3.6.
- Error handling and edge cases: two creates of the same name at once → one 201, one 409 (unique index; the service pre-check only gives the friendly message); deleting a unit and creating a conversion to it at once → the foreign key refuses one of them (409 or 422).
- Open risks: EF translation of `Concat` with ordering and paging; if it fails, Q1 becomes one parameterised `FromSql` UNION ALL query recorded in section 3.6 (only that query).

### TS-014 [IN-PROGRESS 2026-12-06 00:03] @PH-1 @WB-1.3.2 @WB-1.3.3 Tax master, company defaults, rate changes and place of supply
- Implements: REQ-021, REQ-062, REQ-085
- Components touched: `Domain/Tax` (`TaxCalculator`, `TaxType`, `SupplyType`, `PlaceOfSupply`, `GstSplit`, `TaxDefaultPolicy`), `Application/Tax` (`TaxMasterService`, `CompanyTaxDefaultsService`, `TaxRateChangeService`, `PlaceOfSupplyService`, port `IProductTaxRates`), `Api/Endpoints/TaxEndpoints.cs`, migrations with seed data, screens UI-040 and UI-058.
- Technical flow:
  1. **Tax master** (WB-1.3.2, REQ-021): `tax_systems` seeded with `IN-GST` (India, INR); `tax_rates` seeded per GST rate with `components` jsonb `[{CGST, r/2, intra-state}, {SGST, r/2, intra-state}, {IGST, r, inter-state}]` (OQ-31). A second country is a new system with its own rates and components; GST rows are not touched (REQ-021 AC 2). Reference tables: the application role may only read them (grants); no API writes them. The platform `taxTemplates` setting of TS-011 stays a separate Super Admin list and is not read here.
  2. **HSN codes:** seeded from a data file in the migrations project (`Seed/hsn-in.csv`, curated 4-digit headings for the goods of this platform with short original descriptions, OQ-31). Search (TS-014.Q3): digits → `code LIKE @q || '%'` on `ux_hsn_codes_system_code` (`varchar_pattern_ops`); words → `description ILIKE` over a small table. Products check HSN by pattern (4–8 digits, REQ-084), not against the seed.
  3. **Company defaults** (WB-1.3.2, `getCompanyTaxDefaults` read, `updateCompanyTaxDefaults` command): one `company_tax_defaults` row, created by the first save; GET without a row returns `configured = false`, `pricesIncludeTax = false`, version 0. Rules: CGST and SGST take up to 3 decimals and IGST up to 2 (half of 0.25 % is 0.125); CGST = SGST and IGST = CGST + SGST (422 `invalid-tax-split`); IGST is a rate of the company's system (422 `rate-not-in-tax-master`). The tax-inclusive price setting lives here (OQ-24). Saved values are returned unchanged on reopening (WB-1.3.2 AC 2); the change is audited with old and new values by the interceptor. Company Admin only.
  4. **`TaxCalculator`** (Domain, pure, `decimal`, 100% branch coverage): input amount, rate, inclusive flag, `TaxType` (`taxable | nil-rated | exempt | zero-rated`), `SupplyType`. Not taxable → tax 0, taxable value = amount. Inclusive: taxable = round2(amount × 100 ÷ (100 + rate)), tax = amount − taxable. Exclusive: tax = round2(taxable × rate ÷ 100). Intra-state: CGST = round2(tax ÷ 2), SGST = tax − CGST (the odd paisa goes to CGST); inter-state: IGST = tax. round2 = 2 decimals, half away from zero. 112 at 12 % inclusive → taxable 100, tax 12 (CGST 6, SGST 6) (REQ-062 AC 2). Bills (PH-2) store the rates they used (listing §4.17).
  5. **Default change** (WB-1.3.3): when a save changes the rates, the same transaction adds one `tax_rate_changes` row (scope `default`, source `manual`, old rates (null on the first save), new rates, `products_affected`, `changed_by`, `via_impersonation`) and calls `IProductTaxRates.FollowDefaultAsync(old, new)`, which moves products with `tax_on_default = true` to the new rates in one set-based update and returns the count (`productsUpdated`). The rule itself is the Domain function `TaxDefaultPolicy.Apply(products, newDefault)`: products on the default change, products with their own rates do not (REQ-062 AC 1, WB-1.3.3 AC 1). Until `products` exists, the registered `IProductTaxRates` is `NoProductTaxRates` (returns 0); WB-1.4.1 replaces it with the EF implementation on `ix_products_company_tax_on_default` (OQ-21). A change of only `pricesIncludeTax` writes no rate change row (it is in the audit trail).
  6. **Apply to selected** (`applyTaxDefaultToProducts`): contract fixed now; mapped in WB-1.4.1 with the products (OQ-21): the selected own products get the current default and `tax_on_default = true`, one `tax_rate_changes` row per product (scope `product`, source `apply-default`); no defaults yet → 422 `tax-defaults-not-set`; a foreign product id → 404.
  7. **Rate change history** (`listTaxRateChanges` read, `tax:view`, TS-014.Q4): date range as for logs (default 30 days, at most 366), newest first, user names resolved in one batch (as TS-023); answers "who, when, old and new" (REQ-062 AC 3) next to the audit trail. The table is append-only for the application role.
  8. **Place of supply** (WB-1.3.3, `calculatePlaceOfSupply`): `PlaceOfSupply.Decide(sellerState, buyerState)` (Domain): same state → intra-state (CGST + SGST), otherwise inter-state (IGST); place of supply = buyer's state. Buyer state from `buyerGstin` (parsed by `Gstin`, wins) or `buyerStateCode` (must exist in `gst_states`); neither → 400; both and different → 400. Seller = own company's `state_code` unless `sellerStateCode` is sent (required for a caller without a company). With `amount` and `ratePercent` the result also carries the `TaxCalculator` amounts (inclusive flag default: the company setting). Seller 24, buyer 27 → IGST (REQ-085 AC 2, WB-1.3.3 AC 2). Intra-state tax is labelled SGST in PH-1 (OQ-35). Subscription invoices (TS-010) keep their own computation.
- Data model changes: `tax_systems`, `tax_rates`, `hsn_codes`, `company_tax_defaults` (WB-1.3.2), `tax_rate_changes` (WB-1.3.3); section 3.6.
- Error handling and edge cases: CGST or SGST with more than 3 decimals, or IGST with more than 2 → 400; a stale `version` → 409; a save with the same rates writes no rate change row; seed migrations are idempotent (insert where missing by code).
- Open risks: GST rate slabs changed in September 2025 and the seed list needs the CA's confirmation (OQ-31); the inclusive split gives CGST and SGST one paisa apart on odd tax amounts (documented, CA to confirm before PH-2 bills).

### TS-015 [IMPLEMENTED 2026-12-06 03:30] @PH-1 @WB-1.3.3 Excel/CSV import and export framework
- Implements: REQ-022 (and REQ-085 through the supplier definition)
- Components touched: `Application/Imports` (`ImportService`, `ExportService`, `IImportDefinition`, `ImportDefinitionRegistry`, `IImportQueue`, `ImportCleanupJob`), `Application/Masters/Imports` (one definition per entity), `Infrastructure/Spreadsheets` (`ClosedXmlReader`/`Writer`, `CsvHelperReader`/`Writer`, zip limits), `Infrastructure/Imports/ImportWorker` (hosted service), `Api/Endpoints/ImportExportEndpoints.cs`, screens UI-041, UI-042.
- Libraries (OQ-34, licences to verify when the packages are added): **ClosedXML** (MIT; on DocumentFormat.OpenXml, MIT) reads and writes xlsx; **CsvHelper** (dual-licensed MS-PL and Apache-2.0) reads and writes CSV. Rejected: EPPlus (Polyform Noncommercial licence from version 5), ExcelDataReader (read only, so a second library would still be needed for writing). Fallback: NPOI (Apache-2.0). Both only in Infrastructure, behind `ISpreadsheetReader` and `ISpreadsheetWriter`.
- Technical flow:
  1. **Definitions:** `IImportDefinition` per entity: `Entity`, `Columns` (key, header, required, description, example values), `NaturalKey(values)`, `ValidateAsync(rows, context)` (FluentValidation of a typed row plus references resolved against saved data and against earlier valid rows of the same file), `PlanAsync` (action `create | update | unchanged` and the target id), `ApplyAsync(rows)` (calls the same domain methods and checks as the master services; no second copy of the rules), `ExportAsync(q)` (rows in template column order). The registry is keyed by entity; `products` is added in WB-1.4.1 (until then its template, upload and export answer 404).

     | Entity | Columns (* required) | Natural key | References and special rules |
     |--------|----------------------|-------------|------------------------------|
     | categories | name*, parent, profile (food, packaged, other; required for a top-level row, else the parent's) | parent name + name, case-insensitive | parent = an own top-level category (saved or earlier in the file) or a global top-level category |
     | brands | name* | name | none |
     | units | code*, name*, decimals*, convertsTo, factor (both or neither) | code | `convertsTo` must be a unit saved or defined in the file, else error `unknown-unit` (OQ-23); conversion rules of TS-013 step 2 |
     | suppliers | name*, gstin, stateCode (required without gstin), contactPerson, phone, email, addressLine1, addressLine2, city, pincode, paymentTermsDays, active | GSTIN when present, else name | GSTIN rules of TS-013 step 11 |
  2. **Template** (`downloadImportTemplate`, `<entity>:create`): xlsx with a sheet named after the entity (header row only), an `Example` sheet (units: kg, g → kg 0.001, l, ml → l 0.001, pcs, box → pcs 12; original dummy data) and an `Instructions` sheet; CSV = header row only.
  3. **Upload** (`uploadImport` command, request thread): `<entity>:create`; body at most 5 MB (endpoint request limit; 413 `payload-too-large`); type by content: xlsx = ZIP signature with a `[Content_Types].xml` entry, csv = valid UTF-8 without NUL bytes (BOM optional), else 415. Before ClosedXML opens an xlsx: at most 100 entries, 50 MB uncompressed in total and a 100:1 ratio per entry, else 422 `file-unreadable`. The first worksheet is read; header cells match column headers or keys without regard to case (a missing required or an unknown column → 422 `template-mismatch` with the lists). Cells are read as text (numbers and dates in invariant culture); a formula cell is a row error `formula-not-allowed`; a leading `'` before `= + - @` is removed (so exports import again); values are trimmed and at most 1,000 characters (longer → row error); empty rows are skipped; no rows → 422 `import-empty`; more than 5,000 → 422 `import-too-many-rows`. One transaction then stores the job (`validating`, SHA-256 of the file, file name as data only, `duplicate_of_job_id` = latest completed job of the entity with the same hash) and its rows (`pending`, values as jsonb), and enqueues validation. The file itself is not kept.
  4. **Worker:** `ImportWorker` (hosted service, in process) reads an unbounded `Channel<ImportWorkItem>` behind `IImportQueue` (tests use an inline queue). Each item runs in its own scope whose `RequestContext` is the job's company and acting user (uploader for validation, confirmer for confirm, with the recorded impersonation flag), so the tenant filter, permissions and audit actor are the user's. It holds `pg_try_advisory_xact_lock(hashtextextended('kalgee:import:' || jobId, 0))` while it works. At start-up, jobs still `validating` or `confirming` are queued again (`ix_import_jobs_running`); repeating a confirm is safe because the data and the `completed` status commit together.
  5. **Validation pass:** loads the rows (at most 5,000), runs the definition: duplicate natural keys in the file → every repeat after the first is invalid (`duplicate-in-file`); references resolve against saved data and valid rows only, so a row that depends on an invalid row is invalid too; sets status, action, errors and natural key per row, the job counts, and status `previewed`. A file with one row naming an unknown unit → that row invalid with `unknown-unit` on `convertsTo`, the others valid (REQ-022 AC 1, WB-1.3.3 AC 3).
  6. **Preview and fix:** `listImportRows` (read, TS-015.Q2) by status in row order. `fixImportRow` (command): job must be `previewed` (409 `import-not-editable`), row `version` checked, only the job's column keys accepted; the row is validated again at once (duplicates against other rows through `ix_import_rows_job_key`) and the job counts updated in the same transaction. `revalidateImport` re-runs the whole pass in the background (offered after fixes, because rows referring to a fixed row change too).
  7. **Confirm** (`confirmImport` command, `Idempotency-Key` required): a job already `confirming` or `completed` → 200 with the job and nothing done (REQ-022 AC 2, WB-1.3.3 AC 4); `validating` or `failed` → 422 `import-not-ready`; no valid rows → 422 `import-has-no-valid-rows`; the caller needs `<entity>:create`, and `:edit` when a valid row updates a record (403); `version` checked and status set to `confirming` by a conditional update (two confirms at once: one wins, the other gets 409 or the replay). Worker, one transaction: validate again against the current data; if a row valid at preview is now invalid → roll back, mark those rows, job back to `previewed` with `error_code = rows-changed`, nothing imported (OQ-32); otherwise apply the valid rows in file order (creates and updates are audited by the interceptor with the confirmer as actor), valid rows → `imported`, invalid rows → `skipped`, counts, `completed_at`, status `completed`; the job's own change is audited. Because rows match existing records by natural key, uploading and confirming the same file again creates nothing twice (rows come out `unchanged`).
  8. **Export** (`exportEntity` read, `<entity>:export`): the same `q` filter as the list; the template columns, so an export can be edited and imported again; categories: own rows only; suppliers: active and inactive. Counted first, more than 50,000 rows → 422 `export-too-large`. xlsx (one sheet, text cells) or CSV (UTF-8 with BOM, CRLF); every text cell goes through the `SafeCsv` rule (prefix `'` before `= + - @ tab CR`) in both formats (REQ-022 AC 3 with formula safety). Response `Content-Disposition: attachment; filename="<entity>-<yyyyMMdd>.<ext>"`, `Cache-Control: no-store`; a `data-export` security event (entity, format, row count) through `IAuditWriter`. Only the definition's columns are written; never secrets or ids of other companies.
  9. **Retention:** `ImportCleanupJob` (`IScheduledJob`, daily) deletes jobs older than 30 days; their rows go by cascade (OQ-33).
- Data model changes: `import_jobs`, `import_rows` (section 3.6).
- Error handling and edge cases: a worker crash leaves the job `validating`/`confirming` and the restart queues it again; a validation exception marks the job `failed` with `error_code = validation-error` (logged with the trace, no cell values); masters have no plan limits; an upload while another job of the same entity is open is allowed (each job is independent; the natural key keeps the data consistent).
- Open risks: validation and confirm run in the API process (one instance today; a separate worker is decided with hosting, SD-010); ClosedXML holds the workbook in memory (5 MB cap keeps this small); the batch carrying this item is large (section 5).

### MS-1.4: item-level designs (full detail at its G2)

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

### TS-019 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.1 @WB-1.4.3 Alerts, valuation, barcodes and product import
- Implements: REQ-027, REQ-028, REQ-029, REQ-037, REQ-084
- Outline: `alert_rules` (company, kind low_stock|expiry, thresholds: per item min stock on `stock_items`, expiry days default 30/15/7 in company settings), `alerts` (company, kind, stock item, holding, threshold, raised_at, acknowledged_at, resolved_at) with a partial unique index so the daily job raises one open alert per item/holding/threshold ("appears once", REQ-027 AC 1 and 2) and notifies via TS-009. Valuation query: Σ holding qty × unit cost and × selling price (batch selling price for finished goods; OQ-T9 for other types), REQ-028. Barcodes: Code 128 and QR rendered server-side (PNG/SVG) and a label-sheet PDF (`count` labels) (REQ-029); library at G2 (ZXing.Net + the TS-010 PDF library candidates). Product import = TS-015 definition for products (HSN required, tax rates, REQ-084 AC 2). Indexes: `ux_alerts_open (company_id, kind, stock_item_id, holding_id, threshold) WHERE resolved_at IS NULL` (NULLS NOT DISTINCT), `ix_alerts_company_raised`, `ix_stock_batches_company_expiry (company_id, expiry_date) WHERE qty_on_hand > 0`, `ix_inventory_lots_company_expiry` (same shape), `ix_stock_items_company_below_min (company_id) WHERE on_hand_qty < min_stock_qty` (partial index serving the low-stock scan of the daily job).

### TS-020 [IN-PROGRESS 2026-11-30 09:39] @PH-1 @WB-1.2.4 @WB-1.3.4 @WB-1.4.4 Milestone integration and phase gate
- Implements: REQ-NFR-001, REQ-NFR-009 (regression), journeys over the milestone REQs
- Outline: each integration batch re-runs the cross-tenant suite and the mobile-readiness and backward-compatibility checks of TS-007 over all endpoints built so far, adds its milestone journey (subscription lifecycle with a fake clock; company setup from zero including imports; product → opening stock → adjustment with approval → valuation → alerts), writes `docs/demo/MS-1.x.md` / `docs/demo/PH-1.md`, and WB-1.4.4 runs the `/security-audit` scanners. WB-1.4.4 also re-runs REQ-001 AC 1 on the real Products module and REQ-007 AC 2 with real product counts.
- **WB-1.3.4 detail (MS-1.3, G2 approved 2026-12-05):**
  1. **Journey "company setup from zero"**, as an API integration test (BE-T-104, fake clock, inline import queue) and as Playwright journey J-7 against the mocked API plus one live run on a throwaway database: the Super Admin creates a company and its Company Admin and assigns a plan with 5 staff; the Company Admin sets the password, signs in, saves profile and settings (invoice prefix, alert days, approval value, RMC basis), saves a bank account number (reload shows only the last 4); switches WhatsApp on without keys (inactive, "keys needed"), saves a key (active, last 4 only); opens the subscription page (plan, "0 of 5" staff, renewal date); imports units from `docs/demo/data/MS-1.3/units.csv` with one row naming an unknown unit (that row invalid, the others valid), fixes it, re-validates, confirms, confirms again (nothing twice); converts 2 box to 24 pcs; sees the global Food category read-only and creates an own sub-category under it; imports brands and suppliers; exports suppliers (file with every supplier); saves tax defaults 6 % + 6 % / 12 % and reopens them; changes them to 9 % + 9 % / 18 % and sees the rate change with who, when, old and new; a staff user opens Master Configuration and gets the 403 page. Place of supply 24 → 27 = IGST is checked in the API journey (no screen uses it in PH-1).
  2. **Regression:** the whole `dotnet test`, `npm test -- --run --coverage` and `npm run e2e` (J-1 to J-7), the cross-tenant suite (BE-T-073) that picks up every new `{…Id}` route automatically, the mobile-readiness scan (BE-T-074), oasdiff against the contract approved at this G2 (BE-T-075), axe and Hallmark on the new screens in light and dark at 375 and 1280 px, and `run/smoke.ps1`.
  3. **Demo:** `docs/demo/MS-1.3.md` (steps of the journey, each with the expected result) and the import files in `docs/demo/data/MS-1.3/` (original dummy data, CSV so they stay readable in git).
  4. **Recalibration:** batch close-out with `make-plan.ps1 -Action close` and `node .dev-pipeline/redate.mjs`; the milestone calibration row compares planned and used points per batch.
  - No new endpoint, table or screen; fixes found by the regression are its only code changes.

### TS-024 [IMPLEMENTED 2026-12-05 15:58] @PH-1 @WB-1.3.0 Slate theme, light and dark, and required-field marks
- Implements: REQ-148, REQ-149, REQ-NFR-004, SD-113. Admin app only; no API, data or backend change.
- Tokens: `index.css` defines the semantic roles of design-brief §2 on `:root` and `.dark`; status roles gain background partners; `color-scheme` follows the theme. Features use roles only (raw `primary-*`/`neutral-*` steps in components are replaced).
- Theme store: preference `light | dark | system` (default `system`); applied in `main.tsx` before the first render; listens to `prefers-color-scheme` and to other tabs; stored under `kalgee.theme` only for light or dark, removed for system; unreadable or unknown values mean system. The toaster follows the same value.
- Required fields: `FormField` (and the label of choice groups) takes `required`; the asterisk is CSS generated content with empty alternative text, so label text and accessible names do not change; the control gets `aria-required` (not native `required`, so the browser shows no own pop-up). Which fields are required comes from each form's Zod schema and its conditions. Forms validate on touch and on submit; an invalid control gets the danger border and background; focus moves to the first error on submit.
- Failure cases: storage blocked (theme still switches for the visit); server field errors use the same highlight.

## 2. API contract
Defined in `api-contract.yaml` (OpenAPI 3.0.3). Contract changes are tagged there as `x-status`; each operation has `x-implements`, `x-permission` (or `x-auth`) and, for MS-1.4 operations, `x-detail: outline` (path, method and purpose fixed now; schemas written at that milestone's G2). The mobile app (PH-6) depends on: `/v1` versioning, `login` device fields, `refreshToken` in the body for `clientType=mobile`, `listSessions`/`revokeSession`/`logoutAll`, `registerPushToken`/`removePushToken`, the `Page*` envelopes, `Idempotency-Key`, problem details and `version` for edits.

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

### 3.5 MS-1.2 tables and indexes
Audit columns and `version` as in 3.1. One migration per batch.

| Table | Main columns and constraints | Tenant | Batch |
|-------|------------------------------|--------|-------|
| `plans` | name unique (case-insensitive); plan_type CHECK (inventory, inventory_ecommerce); archived_at | platform | 1.2.1 |
| `plan_cycles` | plan_id FK; cycle CHECK (weekly, monthly, yearly); price numeric(18,2) ≥ 0; trial_days, grace_days ≥ 0; max_staff, max_products, max_orders_per_month, api_requests_per_minute int null; ecommerce bool; modules text[] | platform | 1.2.1 |
| `subscriptions` | company_id; plan_id; cycle; status CHECK; start_date, end_date; snapshot columns (price, grace_days, limits, modules, ecommerce); paused_on date null; cancel_at_end bool | yes | 1.2.1 |
| `subscription_events` | company_id; subscription_id; action; from_status, to_status; details jsonb; reason; actor_user_id null (job); occurred_at; append-only through the API | yes | 1.2.1 |
| `job_runs` | job; started_at, finished_at; succeeded bool; counts jsonb; error text null | platform | 1.2.1 |
| `company_status_history` + `source` | CHECK (manual, subscription, offboarding), default manual | yes | 1.2.1 |
| `usage_counters` | company_id; metric; period char(7); value bigint ≥ 0 | yes | 1.2.2 |
| `notifications` | company_id; user_id; type; title; body; link null; dedupe_key null; read_at null; created_at | yes | 1.2.2 |
| `notification_preferences` | company_id; user_id; type; email_enabled bool | yes | 1.2.2 |
| `platform_settings` | section PK; value jsonb | platform | 1.2.2 |
| `document_sequences` | scope; financial_year; last_number int | platform | 1.2.2 |
| `subscription_invoices` | company_id; subscription_id; number varchar(16); financial_year; issue_date; period_start, period_end; supplier and recipient snapshot jsonb; place_of_supply char(2); sac; tax_rate numeric(5,2); taxable, cgst, sgst, igst, total numeric(18,2); status CHECK (issued, paid) | yes | 1.2.2 |
| `subscription_payments` | company_id; invoice_id; method CHECK (manual, razorpay); status CHECK (created, paid, failed, excess); amount numeric(18,2); reference; razorpay_order_id, razorpay_payment_id null; paid_at | yes | 1.2.2 (Razorpay columns 1.2.3) |
| `webhook_events` | provider; event_id; event_type; outcome; received_at | platform | 1.2.3 |
| `secret_values` | scope; name; ciphertext, nonce, tag bytea; key_version int; last4 varchar(4) | platform | 1.2.3 |
| `announcements` / `announcement_dismissals` | kind, title (1–120), body (1–2000), starts_at, ends_at / announcement_id, user_id | platform / user | 1.2.3 |
| `compliance_profiles` / `global_categories` | code PK, name, fields jsonb (seed) / name, parent_id null, profile_code | reference / platform | 1.2.3 |
| `offboarding_requests` | company_id; status CHECK; reason; requested_by; retention_until date; export_file_key null; exported_at, deleted_at, cancelled_at | platform | 1.2.3 |
| `companies` + `purged_at` | `ux_companies_gstin` and `ux_companies_pan` become partial `WHERE purged_at IS NULL` | – | 1.2.3 |

| Index | Columns / predicate | Serves |
|-------|---------------------|--------|
| `ux_plans_name` | lower(name), unique | TS-008 plan list, uniqueness |
| `ux_plan_cycles_plan_cycle` | plan_id, cycle; unique | TS-008 plan read |
| `ux_subscriptions_company_current` | company_id; unique `WHERE status IN ('trial','active','grace','paused')` | TS-008 current subscription |
| `ix_subscriptions_status_end` | status, end_date | TS-008 expiry job, TS-009 reminders, TS-011 expiring soon |
| `ix_subscriptions_company_created` | company_id, created_at DESC | latest subscription of a company |
| `ix_subscription_events_company_occurred` | company_id, occurred_at DESC | history; TS-011 churn |
| `ix_job_runs_job_started` | job, started_at DESC | last run of a job |
| `ux_usage_counters` | company_id, metric, period; unique | TS-009 upsert and read |
| `ix_notifications_user_created` | company_id, user_id, created_at DESC | list |
| `ix_notifications_user_unread` | company_id, user_id `WHERE read_at IS NULL` | unread count, read-all |
| `ux_notifications_dedupe` | user_id, dedupe_key; unique `WHERE dedupe_key IS NOT NULL` | no repeated reminders |
| `ux_notification_preferences` | company_id, user_id, type; unique | preference read |
| `ux_document_sequences` | scope, financial_year; unique | TS-010 row lock |
| `ux_subscription_invoices_fy_number` | financial_year, number; unique | numbering |
| `ux_subscription_invoices_period` | subscription_id, period_start; unique | one invoice per period |
| `ix_subscription_invoices_company_issued` | company_id, issue_date DESC | company list |
| `ix_subscription_invoices_status_issued` | status, issue_date DESC | platform list, revenue |
| `ix_subscription_payments_company_paid` | company_id, paid_at DESC | history |
| `ix_subscription_payments_invoice` | invoice_id | open order, paid check |
| `ux_subscription_payments_razorpay_order` / `_payment` | unique, `WHERE … IS NOT NULL` | webhook lookup, no double payment |
| `ux_webhook_events_provider_event` | provider, event_id; unique | TS-022 replay |
| `ux_secret_values_scope_name` | scope, name; unique | TS-011 |
| `ix_announcements_window` | starts_at, ends_at | active announcements |
| `ux_announcement_dismissals` | user_id, announcement_id; unique | dismissed filter |
| `ux_global_categories_parent_name` | parent_id, lower(name); unique `NULLS NOT DISTINCT` | uniqueness, list |
| `ux_offboarding_open` | company_id; unique `WHERE status NOT IN ('deleted','cancelled')` | one open request |
| `ix_offboarding_status_retention` | status, retention_until | export and deletion jobs |
| `ix_audit_log_actor_kind_occurred` | actor_role_kind, occurred_at DESC, id DESC | TS-011 activity log |

### 3.6 MS-1.3 tables, indexes and migrations (G2 approved 2026-12-05)
Audit columns and `version` (`xmin`) as in 3.1 unless stated. "Tenant" tables implement `ITenantOwned` and are `IAudited` unless stated. Every tenant table is added to the offboarding export allow-list, the purge list and the purge grant (`grant select, delete … to kalgee_purge`) in its own migration (BE-REV-026).

| Table | Columns (type, constraints) | Tenant | Batch |
|-------|------------------------------|--------|-------|
| `company_settings` | id uuid PK; company_id uuid not null FK companies; fssai_licence_number varchar(14) null CHECK `^[0-9]{14}$`; bank_name varchar(100) null; bank_branch varchar(100) null; bank_ifsc varchar(11) null CHECK `^[A-Z]{4}0[A-Z0-9]{6}$`; bank_account_holder varchar(120) null; invoice_template text not null default 'standard' CHECK (standard, thermal); invoice_prefix varchar(5) not null default 'INV' CHECK `^[A-Z0-9]{1,5}$`; expiry_alert_days smallint[] not null default '{30,15,7}' CHECK cardinality 1–3; approval_value numeric(18,2) not null default 5000 CHECK ≥ 0; idle_timeout_minutes smallint null CHECK 5–240; rmc_price_basis text not null default 'average' CHECK (latest, average, batch_actual). The account number is a `secret_values` row (TS-012 step 4) | yes | 1.3.1 |
| `master_configuration` | id uuid PK; company_id uuid not null; feature_code text not null CHECK (the 12 codes of TS-012 step 6 except default_tax); enabled bool not null default false; settings jsonb not null default '{}' (non-secret fields only) | yes | 1.3.1 |
| `secret_values` (existing) | company keys: scope `company:<id N>`, names `<featureCode>.<keyName>` and `bank.accountNumber`; no schema change | platform table, company scope | 1.3.1 |
| `units` | id uuid PK; company_id uuid not null; code varchar(10) not null; name varchar(50) not null; decimals smallint not null CHECK 0–3 | yes | 1.3.1 |
| `unit_conversions` | id uuid PK; company_id uuid not null; from_unit_id uuid not null FK units; to_unit_id uuid not null FK units; factor numeric(18,6) not null CHECK > 0 AND ≤ 1000000; CHECK from_unit_id <> to_unit_id | yes | 1.3.1 |
| `categories` | id uuid PK; company_id uuid not null; name varchar(80) not null; parent_id uuid null FK categories (NO ACTION); global_parent_id uuid null FK global_categories (NO ACTION); CHECK NOT (parent_id IS NOT NULL AND global_parent_id IS NOT NULL); profile_code text not null CHECK (food, packaged, other) | yes | 1.3.2 |
| `brands` | id uuid PK; company_id uuid not null; name varchar(80) not null | yes | 1.3.2 |
| `suppliers` | id uuid PK; company_id uuid not null; name varchar(200) not null; contact_person varchar(120) null; phone varchar(16) null; email varchar(254) null; address_line1 varchar(200) null; address_line2 varchar(200) null; city varchar(100) null; pincode varchar(6) null CHECK `^[1-9][0-9]{5}$`; state_code char(2) not null FK gst_states; gstin varchar(15) null; payment_terms_days smallint not null default 0 CHECK 0–365; active bool not null default true | yes | 1.3.2 |
| `tax_systems` | id uuid PK; code varchar(20) not null; name text not null; country_code char(2) not null; currency char(3) not null (seed, no audit columns) | reference | 1.3.2 |
| `tax_rates` | id uuid PK; tax_system_id uuid not null FK; code varchar(20) not null; name text not null; rate numeric(5,2) not null CHECK 0–100; components jsonb not null; sort_order int not null (seed) | reference | 1.3.2 |
| `hsn_codes` | id uuid PK; tax_system_id uuid not null FK; code varchar(8) not null CHECK `^[0-9]{4,8}$`; description text not null (seed) | reference | 1.3.2 |
| `company_tax_defaults` | id uuid PK; company_id uuid not null; tax_system_id uuid not null FK; cgst_rate, sgst_rate numeric(6,3) not null; igst_rate numeric(5,2) not null; CHECK cgst_rate = sgst_rate AND igst_rate = cgst_rate + sgst_rate; prices_include_tax bool not null default false | yes | 1.3.2 |
| `tax_rate_changes` | id uuid PK; company_id uuid not null; scope text not null CHECK (default, product); product_id uuid null (FK added in WB-1.4.1); source text not null CHECK (manual, apply-default, import); old_cgst, old_sgst numeric(6,3) null; old_igst numeric(5,2) null; new_cgst, new_sgst numeric(6,3) not null; new_igst numeric(5,2) not null; products_affected int not null default 0; changed_by uuid null; via_impersonation bool not null; changed_at timestamptz not null (no updated_*; append-only for `kalgee_app`; not `IAudited`, it is itself the record) | yes | 1.3.3 |
| `import_jobs` | id uuid PK; company_id uuid not null; entity text not null CHECK (categories, brands, units, suppliers; products added in WB-1.4.1); format text not null CHECK (xlsx, csv); file_name varchar(255) not null; file_sha256 bytea not null; status text not null CHECK (validating, previewed, confirming, completed, failed); total_rows, valid_rows, invalid_rows, imported_rows, created_count, updated_count, unchanged_count int not null default 0; duplicate_of_job_id uuid null; error_code text null; confirmed_by uuid null; confirmed_at timestamptz null; confirmed_via_impersonation bool not null default false; completed_at timestamptz null | yes | 1.3.3 |
| `import_rows` | id uuid PK; company_id uuid not null; import_job_id uuid not null FK import_jobs ON DELETE CASCADE; row_number int not null; status text not null CHECK (pending, valid, invalid, imported, skipped); action text null CHECK (create, update, unchanged); natural_key text null; values jsonb not null; errors jsonb null; target_id uuid null (not `IAudited`: staging data; the import job and the records it writes are audited) | yes | 1.3.3 |

| Index | Table | Columns and order | Type / predicate | Serves |
|-------|-------|-------------------|------------------|--------|
| `ux_company_settings_company` | company_settings | company_id | unique | TS-012 settings read and first-save race |
| `ux_master_configuration_company_feature` | master_configuration | company_id, feature_code | unique | TS-012 table read (≤ 12 rows) and upsert |
| `ux_secret_values_scope_name` (existing) | secret_values | scope, name | unique | TS-012 masked read (`ListAsync` by scope), key save, purge by scope |
| `ux_units_company_code` | units | company_id, lower(code) | unique expression | TS-013.Q5 unit list by code; uniqueness; import natural key |
| `ux_unit_conversions_company_from` | unit_conversions | company_id, from_unit_id | unique | one conversion per unit; `UnitConverter` lookups; unit list join |
| `ix_unit_conversions_company_to` | unit_conversions | company_id, to_unit_id | btree | "to-unit is no base of a chain" check; unit-in-use check |
| `ux_categories_company_parent_name` | categories | company_id, coalesce(parent_id, global_parent_id), lower(name) | unique expression, `NULLS NOT DISTINCT` | TS-013.Q1 own part sorted by name; name uniqueness under a parent |
| `ix_categories_company_parent` | categories | company_id, parent_id | btree, `WHERE parent_id IS NOT NULL` | children check before delete and parent change |
| `ix_categories_global_parent` | categories | global_parent_id | btree, `WHERE global_parent_id IS NOT NULL` | foreign-key check when the Super Admin deletes a global category (platform query; `company_id` is deliberately not first) and `parentId` filter on a global parent |
| `ux_global_categories_parent_name` (existing) | global_categories | parent_id, lower(name) | unique | TS-013.Q1 global part; global name clash check |
| `ux_brands_company_name` | brands | company_id, lower(name) | unique expression | brand list by name; uniqueness; import natural key |
| `ux_suppliers_company_name` | suppliers | company_id, lower(name) | unique expression | TS-013.Q6 supplier list by name (`q` and `active` filter on this scan, ≤ a few thousand rows); import natural key |
| `ux_suppliers_company_gstin` | suppliers | company_id, gstin | unique, `WHERE gstin IS NOT NULL` | GSTIN uniqueness; import natural key; `q` by GSTIN prefix |
| `ux_tax_systems_code` | tax_systems | code | unique | system by code |
| `ux_tax_rates_system_code` | tax_rates | tax_system_id, code | unique | TS-014 rate list (`sort_order`), seed idempotency |
| `ux_hsn_codes_system_code` | hsn_codes | tax_system_id, code varchar_pattern_ops | unique | TS-014.Q3 prefix search and list by code |
| `ux_company_tax_defaults_company` | company_tax_defaults | company_id | unique | TS-014 defaults read and first-save race |
| `ix_tax_rate_changes_company_changed` | tax_rate_changes | company_id, changed_at DESC, id DESC | btree | TS-014.Q4 history by date range |
| `ix_import_jobs_company_created` | import_jobs | company_id, created_at DESC | btree | recent jobs of the company; `duplicate_of_job_id` lookup (filtered by entity and hash on ≤ 30 days of jobs) |
| `ix_import_jobs_running` | import_jobs | updated_at | btree, `WHERE status IN ('validating','confirming')` | worker start-up recovery (platform query) |
| `ix_import_jobs_created` | import_jobs | created_at | btree | `ImportCleanupJob` (platform query) |
| `ux_import_rows_job_row` | import_rows | import_job_id, row_number | unique | TS-015.Q2 preview in file order (all rows) and loading a job's rows |
| `ix_import_rows_job_status_row` | import_rows | import_job_id, status, row_number | btree | TS-015.Q2 preview filtered by status |
| `ix_import_rows_job_key` | import_rows | import_job_id, natural_key | btree | duplicate check when one row is fixed |

Named queries: **TS-013.Q1** categories list (UNION ALL of own and global, ≤ a few hundred rows per company); **TS-013.Q5** units with their conversion (left join on `ux_unit_conversions_company_from`); **TS-013.Q6** suppliers list; **TS-014.Q3** HSN search; **TS-014.Q4** rate change history; **TS-015.Q2** import preview (≤ 5,000 rows per job, paged 25–100). Every other read is by primary key or one of the unique indexes above.

Grants (in each batch's migration, after TS-021): `revoke insert, update, delete, truncate on tax_systems, tax_rates, hsn_codes from kalgee_app` (seeded reference data); `revoke update, delete, truncate on tax_rate_changes from kalgee_app`; `grant select, delete on <each new tenant table> to kalgee_purge`; `grant select, delete on secret_values to kalgee_purge` (company scope purge, TS-012 step 11; `OnlinePaymentGrants` comment updated).

**Migrations** (EF Core, one per batch plus a separate seed migration, reviewed as SQL; raw SQL only for expression and partial indexes, `NULLS NOT DISTINCT`, CHECK constraints and grants):
- WB-1.3.1 `Ms13CompanySetup`: `company_settings`, `master_configuration`, `units`, `unit_conversions`, their indexes and grants, purge grant on `secret_values`.
- WB-1.3.2 `Ms13CatalogueAndTax`: `categories` (with the foreign key to `global_categories`), `brands`, `suppliers`, `tax_systems`, `tax_rates`, `hsn_codes`, `company_tax_defaults`, indexes, grants; `Ms13TaxSeed`: IN-GST, its rates and the HSN file (idempotent inserts by code).
- WB-1.3.3 `Ms13ImportExport`: `tax_rate_changes`, `import_jobs`, `import_rows`, indexes, append-only revoke, purge grants.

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

**Online subscription payment (TS-022)**
```mermaid
sequenceDiagram
  participant CA as Company Admin
  participant API as Kalgee.Api
  participant RZ as Razorpay
  participant DB as PostgreSQL
  CA->>API: POST .../invoices/{id}/razorpay-order
  API->>RZ: create order (amount from the invoice)
  API->>DB: payment row 'created'
  API-->>CA: order id, key id, amount
  CA->>RZ: Checkout
  RZ->>API: POST /v1/webhooks/razorpay (signed)
  API->>API: verify HMAC over raw body
  API->>DB: event row, payment 'paid', invoice 'paid', extend subscription, reactivate
  API-->>RZ: 200
```

**Master Configuration save with keys (TS-012)**
```mermaid
sequenceDiagram
  participant CA as Company Admin
  participant API as Kalgee.Api (RequireCompanyAdmin)
  participant MC as MasterConfigurationService
  participant SS as ISecretStore
  participant DB as PostgreSQL
  CA->>API: PUT /v1/company/master-configuration/whatsapp {enabled, settings, secrets?, version}
  API->>MC: UpdateAsync(feature, request)
  MC->>MC: catalogue rules (fields, eCommerce in plan, key format)
  MC->>DB: BEGIN; upsert master_configuration (version)
  opt keys sent
    MC->>SS: SetAsync(company:<id>, whatsapp.apiKey, value)  (AES-256-GCM)
    MC->>DB: security event 'secret-saved' (no value)
  end
  MC->>DB: COMMIT (entry audited)
  MC->>SS: ListAsync(company:<id>)  (last 4 only, nothing decrypted)
  MC->>MC: FeatureState.Evaluate -> active or keys-needed
  API-->>CA: 200 {enabled, active, inactiveReason, secrets: configured/last4}
```

**Import: upload, background validation, fix, confirm (TS-015)**
```mermaid
sequenceDiagram
  participant U as User (units:create)
  participant API as Kalgee.Api
  participant IS as ImportService
  participant Q as ImportWorker (Channel)
  participant DB as PostgreSQL
  U->>API: POST /v1/imports/units (file)
  API->>IS: UploadAsync
  IS->>IS: size, type by content, zip limits, header match, rows as text
  IS->>DB: insert import_jobs (validating) + import_rows (pending)
  IS->>Q: enqueue validate(job)
  API-->>U: 201 job
  Q->>DB: scope as uploader; advisory lock; validate rows (unknown-unit, duplicates); job previewed
  U->>API: GET /v1/import-jobs/{jobId} (poll), GET .../rows?status=invalid
  U->>API: PATCH .../rows/{rowId} (fixed values)
  API->>DB: row validated again, counts updated
  U->>API: POST .../confirm (Idempotency-Key)
  API->>DB: status previewed -> confirming (version), confirmer recorded
  API-->>U: 202 job
  Q->>DB: BEGIN; validate again; apply valid rows (audited); rows imported/skipped; job completed; COMMIT
  U->>API: POST .../confirm again
  API-->>U: 200 job (completed), nothing imported twice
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
| MS-1.3: company keys and the bank account number sit in the platform `secret_values` table, outside the tenant filter | Scope built only from `ITenantContext` through `SecretScopes.Company` (never from input), architecture test that `ISecretStore` is called with a scope from that helper or the platform constant, BE-REV-025, purge by scope (TS-012 step 11) |
| MS-1.3: import files are untrusted (zip bombs, formulas, huge cells) | 5 MB and 5,000-row caps, zip entry and ratio limits before parsing, cells as text, formula cells refused, 1,000-character cells, formula-safe export (TS-015, SEC-BE-014) |
| MS-1.3: import validation and confirm run in the API process | Advisory lock per job, restart recovery, one transaction per confirm; a separate worker is decided with hosting (SD-010) |
| MS-1.3: WB-1.3.3 carries the whole import framework, four definitions, the wizard, export, rate changes and place of supply in 7 points | Reported at G2 as oversized; if the batch runs out, the export (BE-047/UI-042) is the part to carry over (developer's decision) |
| MS-1.3: tax default propagation cannot be shown on real products before WB-1.4.1 | Domain rule unit-tested in WB-1.3.3, port wired in WB-1.4.1, integration re-run in WB-1.4.4 (OQ-21) |
| MS-1.3: outline operations become detailed, which oasdiff reports as breaking against the old approved contract | No app uses them yet; the approved contract is replaced at this G2, as for MS-1.2 (never to make the check pass otherwise) |

### 5.1 Open questions and contradictions
| # | Question / contradiction | Default used until answered | Owner |
|---|--------------------------|-----------------------------|-------|
| C-1 | REQ-001 AC 1 and the MS-1.1 milestone acceptance use "Products: view", but the Products module is built in WB-1.4.1 | MS-1.1 proves the rule on the `staff` module (API 403 + hidden controls); WB-1.4.4 re-runs it on Products | developer |
| C-2 | Example GSTIN `24AAAAA0000A1Z5` (REQ-006, WB-1.1.4, MS-1.1 acceptance) fails the GSTIN checksum that WB-1.1.4's tests require; the valid check character is 8 | Tests use `24AAAAA0000A1Z8` | developer: default accepted 2026-11-15 |
| C-3 | Company logo (WB-1.1.4) and profile photo (WB-1.1.3) need file storage, which the plan places in WB-1.2.3 / WB-1.4.1 | Minimal `files` + local-disk `IFileStorage` in WB-1.1.3; WB-1.2.3 adds provider settings | developer: default accepted 2026-11-15 |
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
| OQ-12 | Upgrade or downgrade in the middle of a cycle: is the price difference charged? | No proration; new limits at once, new price from the next invoice | developer: default accepted 2026-11-29 |
| OQ-13 | Companies without a subscription: blocked, or unlimited until a plan is assigned? | Unlimited and ignored by the jobs | developer: default accepted 2026-11-29 |
| OQ-14 | Platform invoice: GSTIN, SAC code, GST rate; are plan prices before tax? | Entered in settings by the developer, confirmed with the CA; prices before tax | developer: default accepted 2026-11-29 |
| OQ-15 | When is the renewal invoice issued? | 7 days before the end date | developer: default accepted 2026-11-29 |
| OQ-16 | PDF library | MigraDoc/PDFsharp (MIT); QuestPDF was the earlier candidate, with revenue-based licence terms to check | developer: default accepted 2026-11-29 |
| OQ-17 | Cancelling or correcting an issued subscription invoice | Not in MS-1.2; add with credit notes later | developer: default accepted 2026-11-29 |
| OQ-18 | A suspended company cannot sign in, so it cannot pay online | Super Admin records the payment; online payment works during trial, active and grace | developer: default accepted 2026-11-29 |
| OQ-19 | Offboarding retention period | 90 days, adjustable, at least 30 | developer: default accepted 2026-11-29 |
| OQ-20 | Records kept after offboarding deletion | Platform invoices, payments, platform audit and a bare company row; confirm with the CA | developer: default accepted 2026-11-29 |
| OQ-21 | **Contradiction:** WB-1.3.3 (and milestone acceptance #3) changes the tax of products on the default, but `products` is built in WB-1.4.1 | WB-1.3.3 builds `tax_rate_changes`, the change flow, the port `IProductTaxRates` (no-op until products exist) and the Domain rule `TaxDefaultPolicy`, and proves the acceptance criterion with the unit test BE-T-144; WB-1.4.1 wires the port to `products` and maps `applyTaxDefaultToProducts`; WB-1.4.4 re-runs the criterion end to end. The requirement stays in WB-1.3.3 | developer (G2): default accepted 2026-12-05 |
| OQ-22 | **Contradiction:** "default company tax" is a Master Configuration feature (WB-1.3.1) and also `company_tax_defaults` on the tax settings page (WB-1.3.2) | One store, `company_tax_defaults`. Master Configuration shows a read-only `default_tax` row with the rates and a link to Tax settings (no switch; "not set" until saved) | developer (G2): default accepted 2026-12-05 |
| OQ-23 | **Contradiction:** the acceptance "a row naming an unknown unit" fits no listed master (categories, brands, units, suppliers do not refer to units) | The units import carries `convertsTo` and `factor`; a row whose `convertsTo` is neither saved nor in the file is the error `unknown-unit`. Products (WB-1.4.1) reuse the same check for their unit column | developer (G2): default accepted 2026-12-05 |
| OQ-24 | **Contradiction:** the earlier outline put the tax-inclusive flag in `company_settings`; the contract puts it with the tax defaults | `prices_include_tax` in `company_tax_defaults`, edited on the tax settings page | developer (G2): default accepted 2026-12-05 |
| OQ-25 | May the Company Admin change the company name, currency, timezone and financial-year month? | Name, logo, address and contacts: yes. Currency, timezone and financial-year month: Super Admin only (they drive billing periods and numbering) | developer: default accepted 2026-12-05 |
| OQ-26 | Can a saved company key be removed? (The application role cannot delete `secret_values`, TS-011) | Replace only; switching the feature off stops its use; keys are deleted with the company at offboarding. Masked reads are not logged (nothing is revealed); saves and every server-side use are | developer: default accepted 2026-12-05 |
| OQ-27 | May store features (store Razorpay, COD, custom domain, eCommerce settings) be switched on when the plan has no eCommerce? | No: 422 `ecommerce-not-in-plan` when switching on; already-on features show "not in plan" after a downgrade | developer: default accepted 2026-12-05 |
| OQ-28 | How rich are unit conversions? | One conversion per unit to a base unit; conversion is direct, inverse or through a shared base; no longer chains; no units are seeded (the template's Example sheet holds kg, g, l, ml, pcs, box) | developer: default accepted 2026-12-05 |
| OQ-29 | May a company create sub-categories under a global category, and reuse a global name? | Yes under a global top-level category; no own category with the same name as a global one at the same level | developer: default accepted 2026-12-05 |
| OQ-30 | Supplier identity | GSTIN optional; name unique per company; state required (from the GSTIN when there is one); suppliers are deactivated, never deleted | developer: default accepted 2026-12-05 |
| OQ-31 | Seed content of the tax master: GST rates and HSN codes | Rates 0, 0.25, 3, 5, 12, 18, 28 and 40 % (the September 2025 rationalisation kept 12 and 28 % only for some goods; the CA confirms the list before PH-2 bills). HSN: a curated set of 4-digit headings for food, spices, packaged goods and packaging, with short original descriptions; products are validated by format (4–8 digits), not against the list | CA: default accepted 2026-12-05; still to settle with the CA |
| OQ-32 | Import confirm with invalid rows, and rows that turned invalid after the preview | Valid rows are imported and invalid rows skipped (the wizard says how many); if a row valid at preview is invalid at confirm time, nothing is imported and the job returns to the preview with those rows marked. Existing records matched by natural key are updated (needs `edit`) | developer: default accepted 2026-12-05 |
| OQ-33 | How long are import jobs and their rows kept? | 30 days, then removed by a daily job | developer: default accepted 2026-12-05 |
| OQ-34 | Import and export libraries | ClosedXML (MIT) for xlsx and CsvHelper (MS-PL or Apache-2.0) for CSV; licences and current versions verified when they are added; EPPlus rejected (Polyform Noncommercial), NPOI (Apache-2.0) as fallback | developer: default accepted 2026-12-05 |
| OQ-35 | Union territories without a legislature charge UTGST instead of SGST; `gst_states.is_union_territory` also flags Delhi, Puducherry and Jammu and Kashmir, which use SGST | PH-1 labels intra-state tax as SGST everywhere (amounts are the same); the UTGST label is settled with the CA before PH-2 bills | CA: default accepted 2026-12-05; still to settle with the CA |
| OQ-36 | Defaults of company settings, and what "notification preferences" in REQ-059 means | Invoice template `standard` (A4) or `thermal` (80 mm), prefix `INV`, expiry alerts 30/15/7 days, approval value 5,000 (OQ-T6), RMC basis `average`, idle timeout empty (platform 30 minutes). Notification preferences are the existing per-user email switches (UI-022), linked from the settings page; no company-wide copy | developer: default accepted 2026-12-05 |
| OQ-37 | What is the "renewal date" on the subscription page? | The day after the end date; when the subscription is cancelled at the end or paused, the page shows "Ends on <end date>" or "Paused" instead | developer: default accepted 2026-12-05 |
