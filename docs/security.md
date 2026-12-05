# Security Guidelines — ERPKalagee

> Per-layer security requirements. Written AFTER backend, UI, mobile and cloud scopes exist, and feeds
> review criteria back into them. Owned by `security-guidelines` skill.
> Scope: PH-1 (MS-1.1 in full; MS-1.2 to MS-1.4 items that already shape the design). Stack: .NET API (JWT, EF Core, Npgsql), PostgreSQL, React admin app (`apps/admin`). Mobile (PH-6) and cloud (SD-010) are not applicable yet.

## 1. Threat model summary
**Assets:** user credentials and sessions (refresh tokens, reset/invite links); tenant business data (one company must never see another's); company identity (GSTIN, PAN); staff personal data (name, email, mobile, photo; bank and salary from PH-3); provider and payment keys (platform settings, Master Configuration, from MS-1.2/MS-1.3); integrity of the stock ledger and the audit trail; Super Admin powers (full access to every company, decision #1).

**Trust boundaries:** browser ↔ API (public internet); future mobile app ↔ API (PH-6, same contract); API ↔ PostgreSQL; API ↔ SMTP (Mailpit in dev), Razorpay (MS-1.2), later messaging and bank-verification providers; Super Admin ↔ company tenant (impersonation); company A ↔ company B (shared database, SD-105); anonymous ↔ signed-in (login, forgot, reset, webhooks).

**Main threats (STRIDE):**
| Threat | Example in this design | Main controls |
|--------|------------------------|---------------|
| Spoofing | credential stuffing on `/v1/auth/login`; stolen refresh token; forged Razorpay webhook | Argon2id, lockout and IP rate limits (SEC-BE-001/002), refresh rotation with reuse detection (SEC-BE-004), HMAC signature (SEC-BE-011) |
| Tampering | editing another company's row by id; changing GSTIN as Company Admin; rewriting audit or ledger rows; mass assignment | tenant filter + guard (SEC-003), Super-Admin-only correction (SEC-BE-006), append-only triggers (SEC-005, SEC-BE-009), DTO binding (SEC-BE-007) |
| Repudiation | Super Admin changes company data while impersonating; disputed stock adjustment | audit with actor, impersonation flag, old/new values in the same transaction (SEC-005, SEC-008) |
| Information disclosure | IDOR across tenants; account enumeration via login/forgot; keys or tokens in logs; verbose errors | 404 for foreign ids (SEC-003), uniform responses (SEC-BE-002), redaction (SEC-006), problem details without internals (SEC-BE-008) |
| Denial of service | login lockout abuse; huge uploads/imports; one company flooding the API | lock window bounded (15 min), size/row caps (SEC-014, SEC-BE-014), per-company fair use (SEC-013) |
| Elevation of privilege | Company Admin granting staff more than they hold; staff calling platform endpoints; impersonation token used on platform endpoints | grant ceiling at grant and at evaluation (SEC-BE-006), fallback-authenticated + explicit policies, `act` tokens refused on platform routes (SEC-008) |

**Risks the design does not fully mitigate (need the developer's decision):**
- R-1: Tenant isolation relies on the application layer only (EF filter + guard + tests). PostgreSQL row-level security, the `stack-postgresql` default for multi-tenant data, is not part of SD-105 (OQ-T10). Recommendation: add RLS on tenant tables with `company_id = current_setting('kalgee.company_id')` as a second layer before PH-2 data volumes grow. Decide at G2.
- R-2: The Super Admin account can read and change every company's data (decision #1), and two-factor authentication is Release 2 (REQ-127). A stolen Super Admin password is a platform-wide breach. Recommendation: bring forward MFA (TOTP) for the Super Admin only, or at minimum restrict Super Admin sign-in by IP allow-list when hosting is decided. Decide at G2.

## 2. Cross-cutting
- SEC-001 [NEW 2026-11-14 11:00] @PH-1 Secrets never in source control, appsettings, logs, error text, client bundles or git history. Locally: `dotnet user-secrets` (JWT signing key, encryption master key, seed Super Admin password) and git-ignored `.env` for docker-compose dev values; `.env.example` holds dummy values only. Deployed: the provider's secret store (decided with SD-010). Verified by: gitleaks in CI and `run/secret-scan.ps1` before each commit (SEC-021), review BE-REV-017, UI-REV-014.
- SEC-002 [NEW 2026-11-14 11:00] @PH-1 All traffic over HTTPS (TLS 1.2+) outside local development: HTTPS redirection and HSTS (max-age 1 year) in non-Development environments; PostgreSQL connections with `SSL Mode=Require` (or stricter) outside Development. Verified by: integration test of the pipeline in Production mode (HSTS header present), config review.
- SEC-003 [NEW 2026-11-14 11:00] @PH-1 Tenant isolation (REQ-NFR-001, SD-105): every tenant table has `company_id`; convention-based EF global filter; fail-closed tenant context; cross-tenant write guard; `IgnoreQueryFilters` only in `[AllowCrossTenantQuery]` classes; ids of another company return 404. Verified by: BE-T-005 to BE-T-008, BE-T-073 (all endpoints), architecture test, BE-REV-006.
- SEC-004 [NEW 2026-11-14 11:00] @PH-1 Database row-level security as a second tenant guard: **open decision (R-1, OQ-T10)**; until decided, not built. Verified by: decision recorded at G2; if accepted, an RLS integration test (connection without `kalgee.company_id` sees no tenant rows).
- SEC-005 [NEW 2026-11-14 11:00] @PH-1 Audit and security logging (REQ-004, REQ-NFR-002, REQ-NFR-005): every create/edit of audited entities and every security event (login, failed login, lockout, logout, logout-all, refresh reuse, password reset/change, deactivate, suspend, impersonation start/end, permission denied on admin routes, secret reveal/update from MS-1.2) recorded with actor, time, company, IP and trace id, in the same transaction; append-only (trigger); sensitive values masked. Verified by: BE-T-030, BE-T-051 to BE-T-054, BE-T-068, BE-REV-016.
- SEC-006 [NEW 2026-11-14 11:00] @PH-1 Logging hygiene: Serilog redaction policy masks properties named like password, token, secret, key, otp, authorization, cookie; email and mobile logged masked (`a***@d***.com`, `+91******0000`); no request/response bodies of auth, file, settings or (later) bank/salary endpoints. Verified by: unit test of the redaction policy with a sample DTO, BE-T-030, BE-REV-017.
- SEC-007 [NEW 2026-11-14 11:00] @PH-1 Privacy of staff and bank data (REQ-NFR-008, listing §7.1): staff personal data visible only with `staff:view` in the own company (and to the Super Admin, audited); profile endpoints return only the caller's data; keys (MS-1.2/1.3) and bank details (PH-3) encrypted with AES-256-GCM through the shared secret store, shown masked (last 4), decrypted only for use, every reveal/update logged; no bank or salary data in exports, logs or the CA pack (PH-3). Verified by: BE-T-087, BE-T-092 (MS-1.2/1.3), BE-T-056, review BE-REV-018.
- SEC-008 [NEW 2026-11-14 11:00] @PH-1 Super Admin impersonation ('login as', REQ-007): requires a reason, issues a 30-minute access-only token with `act` claim, refused by every platform endpoint, ends on request or expiry, every change audited with the Super Admin as actor and the company as tenant; the UI shows a permanent banner. Verified by: BE-T-068 to BE-T-070, UI-T-019, BE-REV-022, UI-REV-015.

## 3. Backend
- SEC-BE-001 [IMPLEMENTED 2026-11-29 01:50] @PH-1 Password storage (REQ-NFR-002): Argon2id (m = 19 MiB, t = 2, p = 1, 16-byte salt, PHC string), re-hash on parameter change; policy 8–128 characters, not equal to own email/mobile (OQ-T3); passwords never logged or returned. Verified by: BE-T-021, BE-REV-015.
- SEC-BE-002 [IMPLEMENTED 2026-11-29 01:50] @PH-1 Login and recovery abuse: 5 failed attempts → 15-minute lock (also for unknown identifiers via an in-memory counter, so lockout does not reveal accounts), IP rate limits (`login` 10/min, `forgot` 3/h per identifier and 10/h per IP, `reset` 10/h per IP, `refresh` 30/min per IP) returning 429 with `Retry-After`; uniform 401 body and timing (dummy hash) for wrong password and unknown user; `forgot` always 202. Verified by: BE-T-025, BE-T-026, BE-T-037.
- SEC-BE-003 [IMPLEMENTED 2026-11-29 01:50] @PH-1 JWT access tokens: HS256 only (algorithm pinned, `none` and others refused), key ≥ 256 bits from the secret store with `kid`, issuer and audience validated, 10-minute lifetime, 30 s clock skew, minimal claims (`sub`, `sid`, `cid`, `rk`, `act`), no permissions or personal data in the token; every request also checks the session (revoked/idle). Verified by: unit tests for token validation (wrong alg, wrong audience, expired, tampered), BE-T-036, BE-REV-015.
- SEC-BE-004 [IMPLEMENTED 2026-11-29 01:50] @PH-1 Refresh tokens and sessions (REQ-003): 32 random bytes from a CSPRNG, stored only as SHA-256, rotated on every use with reuse detection (session revoked), absolute 30-day lifetime, server-side idle timeout (default 30 min); revoked on logout, logout-all, password change (other sessions), password reset (all), deactivation, company suspension/deletion, credential reset by the Super Admin. Web: only in `__Secure-kalgee_rt` (HttpOnly, Secure, SameSite=Strict, Path=/v1/auth). Verified by: BE-T-028, BE-T-029, BE-T-031, BE-T-032, BE-T-038, BE-T-040, BE-T-049, BE-T-062, BE-T-067.
- SEC-BE-005 [IMPLEMENTED 2026-11-29 01:50] @PH-1 Reset and invite tokens: 32 random bytes, stored hashed, single use, 30 minutes (reset) / 72 hours (invite), earlier unused tokens invalidated on a new request, link built from a configured admin base URL (never from the request `Host` header). Verified by: BE-T-037 to BE-T-039, review.
- SEC-BE-006 [IMPLEMENTED 2026-11-29 03:12] @PH-1 Authorization on every operation (REQ-001): fallback policy = authenticated; each endpoint declares `RequirePermission(module, action)`, `RequireCompanyAdmin`, `RequireSuperAdmin` or anonymous with a rate-limit policy, matching `x-permission`/`x-auth` in the contract; grant ceiling enforced when roles are saved **and** when permissions are evaluated (staff ∩ Company Admin ∩ plan modules); GSTIN/PAN changeable only on the Super Admin endpoint; Company Admin cannot change own role kind, role or status; Master Configuration, approvals and settings are Company-Admin-only. Verified by: BE-T-041 to BE-T-047, BE-T-050, BE-T-063, BE-T-092, BE-REV-014.
- SEC-BE-007 [NEW 2026-11-14 11:00] @PH-1 Input validation and injection: FluentValidation on every request DTO (types, lengths, ranges, enums, GSTIN/PAN/pincode patterns); binding to DTOs only (no entity binding, no mass assignment of `companyId`, `status`, `roleKind`); raw SQL only parameterised (stock lock query); sort and filter fields from whitelists; no OS command execution. Verified by: BE-T-011, BE-T-014, BE-T-015, BE-T-007, BE-REV-003, BE-REV-004.
- SEC-BE-008 [NEW 2026-11-14 11:00] @PH-1 Data exposure: responses are DTO allow-lists; no password hash, token hash, secret value or internal id of another tenant in any response; problem details carry `code`, `title`, `traceId` and validation messages only (no stack traces, SQL or exception messages outside Development). Verified by: BE-T-010, contract test BE-T-012 (no extra fields), BE-REV-018.
- SEC-BE-009 [IN-PROGRESS 2026-11-29 17:52] @PH-1 @WB-1.2.1 Database least privilege and integrity (TS-021): the API connects as `kalgee_app` with data rights only and refuses to start as an owner or superuser; migrations run as the owner; `audit_log` and `stock_movements` are append-only by grant and trigger, with `DELETE` for the purge role alone; CHECK constraints for non-negative stock; unique indexes as the final guard for GSTIN, PAN, one Company Admin, idempotency keys. Verified by: BE-T-053, BE-T-066, BE-T-106, BE-T-123, BE-T-124, separate security review in WB-1.2.1, BE-REV-021.
- SEC-BE-010 [NEW 2026-11-14 11:00] @PH-1 Idempotency keys scoped per user (a key never replays another user's response), request hash compared, stored responses expire after 7 days, stored bodies contain only what the original response contained. Verified by: BE-T-016 to BE-T-019.
- SEC-BE-011 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Razorpay (TS-022): HMAC-SHA256 over the raw body with the webhook secret, constant-time comparison, body ≤ 64 KB, per-IP limit, duplicate event ids processed once, order id, amount and currency matched to the stored row, order amount computed server-side, the browser callback never marks anything paid, rejections logged without the body. Verified by: BE-T-083, BE-T-131, BE-T-132.
- SEC-BE-012 [IN-PROGRESS 2026-11-30 07:46] @PH-1 @WB-1.2.3 @WB-1.3.1 Secret store: AES-256-GCM with a random 96-bit nonce per value, master key from the secret store (never in the database), key version stored for rotation, `last4` stored separately so masked display never decrypts, write-only API fields, every reveal/use logged. Verified by: BE-T-087, BE-T-092.
- SEC-BE-013 [NEW 2026-11-14 11:00] @PH-1 File uploads (REQ-126): type detected from magic bytes (PNG/JPEG/WebP in MS-1.1), size limit per purpose (2 MB images) enforced before buffering the whole body, random storage key outside the web root, original name stored as data only, downloads tenant-checked with `Content-Disposition: attachment` (inline only for images), `X-Content-Type-Options: nosniff`, no execution or server-side rendering of uploads; image resizing (WB-1.4.1) with decoder limits on pixel count. Verified by: BE-T-055, BE-T-056, BE-REV-019.
- SEC-BE-014 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.3 Imports and exports: file ≤ 5 MB and ≤ 5,000 rows, xlsx opened with zip-bomb limits (entry count and uncompressed size), CSV/Excel export cells starting with `= + - @` prefixed (formula injection), imports run under the uploader's tenant and permissions (re-checked at confirm time). Verified by: BE-T-101, BE-T-102 (detailed at MS-1.3 G2).
- SEC-BE-015 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Offboarding: Super Admin only (login-as refused), typed company name to start, export without password hashes, token hashes or secrets, formula-safe CSV, download audited, export files removed with the company data, deletion only after the retention date through the purge role in one transaction, scoped to one company. Verified by: BE-T-089, BE-T-133.
- SEC-BE-016 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.2 Platform jobs, notifications and limits: cross-tenant access only in reasoned allow-listed services; notification and preference routes act on the caller’s own rows; notification text is built from templates; plan limits are checked under a company lock so parallel requests cannot pass them. Verified by: BE-T-126 to BE-T-128, BE-REV-024.

## 4. Frontend
- SEC-UI-001 [IMPLEMENTED 2026-11-29 01:50] @PH-1 Tokens in the admin app: access token in memory only, refresh only via the HttpOnly cookie, nothing in `localStorage`/`sessionStorage`/IndexedDB or URLs; query cache cleared on logout, idle timeout and refresh failure; reset/invite tokens removed from the address bar after load and the page served with `Referrer-Policy: no-referrer`. Verified by: UI-T-004, UI-T-006, UI-REV-012.
- SEC-UI-002 [NEW 2026-11-14 11:00] @PH-1 Output encoding: React escaping only; no `dangerouslySetInnerHTML`; announcements (MS-1.2) are plain text; audit values rendered as text. Verified by: ESLint `react/no-danger` as error, UI-REV-013.
- SEC-UI-003 [NEW 2026-11-14 11:00] @PH-1 Route guards and hidden controls are UX only; every action is authorised by the API (SEC-BE-006); the UI never decides access from role names. Verified by: BE-T-041/045 (server), UI-T-010, UI-REV-008.
- SEC-UI-004 [NEW 2026-11-14 11:00] @PH-1 Content Security Policy for the admin app (served by the hosting chosen later; the header set is fixed now): `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; connect-src 'self' <API origin>; frame-ancestors 'none'; base-uri 'self'; form-action 'self'`; from WB-1.2.3 add `https://checkout.razorpay.com` to `script-src`, `frame-src https://checkout.razorpay.com https://api.razorpay.com`, and `https://api.razorpay.com https://lumberjack.razorpay.com` to `connect-src`. No inline scripts in `index.html`. Verified by: Playwright run against a production build with the CSP header (no violations in console), UI-REV-016.
- SEC-UI-005 [NEW 2026-11-14 11:00] @PH-1 Bundle hygiene: only `VITE_API_URL` (public) in `VITE_*` variables; no keys in the bundle; source maps not published in production. Verified by: build output grep in CI for key patterns (gitleaks on `dist/`), UI-REV-014.
- SEC-UI-006 [IMPLEMENTED 2026-11-29 03:12] @PH-1 Impersonation UX: impersonation token held in memory only, separate from the Super Admin session, never persisted; banner on every route; End and expiry return to the Super Admin view. Verified by: UI-T-019, UI-REV-015.
- SEC-UI-007 [IMPLEMENTED 2026-12-05 15:58] @PH-1 The only value the admin app keeps in web storage is the theme preference (`kalgee.theme`, `light` or `dark`): not a secret, not personal data, validated on read. SEC-UI-001 is unchanged for tokens. Verified by: UI-T-062 and the existing storage assertions.

## 5. Mobile (only if `mobile` is set in the SystemDesign header; MASVS categories as checklist)
Not applicable yet: the ERP Mobile App is PH-6. `SEC-MOB` items (secure token storage, no secrets in the binary, minimal permissions, validated push payloads, encrypted offline queue, screen protection, rooted-device warning) are written at the start of PH-6. The PH-1 API already supports them: refresh token in the body for mobile, device sessions, push-token removal on logout (SEC-BE-004).

## 6. Cloud
Not applicable yet: hosting is not decided (SD-010, needed before MS-5.3). `SEC-CL` items (least-privilege identities, private database endpoint, managed secret store, TLS termination, backups) are written with the cloud scope.

## 6b. Platform and abuse controls
- SEC-010 [NEW 2026-11-14 11:00] @PH-1 Security headers on API responses: `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `X-Frame-Options: DENY` (+ CSP `frame-ancestors 'none'` on the admin app, SEC-UI-004), `Permissions-Policy: camera=(), microphone=(), geolocation=()`, `Cache-Control: no-store` on auth and profile responses; HSTS as SEC-002. Verified by: integration test asserting headers on a sample of endpoints, BE-REV-020.
- SEC-011 [NEW 2026-11-14 11:00] @PH-1 CORS: explicit allow-list of admin (and from PH-4 storefront) origins from configuration, credentials allowed only for those origins, never `*`; development uses the Vite proxy (same origin). Verified by: integration test (foreign origin gets no CORS headers), BE-REV-020.
- SEC-012 [IMPLEMENTED 2026-11-29 01:50] @PH-1 CSRF: the only cookie-authenticated operation is `refreshToken` (cookie path `/v1/auth`); it requires `X-Requested-With: kalgee-admin` (forces a CORS preflight) and relies on SameSite=Strict. `logout` and all other operations require the bearer header, which a cross-site form cannot set. Verified by: BE-T-029.
- SEC-013 [NEW 2026-11-14 11:00] @PH-1 Rate limits and fair use: auth limits as SEC-BE-002; per-company token bucket from WB-1.2.2 (REQ-010) returning 429 with `Retry-After`; per-IP limit on anonymous endpoints; paging capped at 100; date ranges on logs capped at 366 days. Verified by: BE-T-026, BE-T-014, BE-T-054, BE-T-080.
- SEC-014 [NEW 2026-11-14 11:00] @PH-1 Request size and timeouts: Kestrel max request body 1 MB by default, raised per endpoint only for uploads (2 MB images, 5 MB imports); JSON max depth 32; request timeout 30 s (stock lock timeout 5 s); outbound HTTP calls with timeouts and retries via `Microsoft.Extensions.Http.Resilience`. Verified by: integration test (oversized JSON → 413), BE-T-055, config review.
- SEC-015 [NEW 2026-11-14 11:00] @PH-1 Outbound requests (SSRF): the API calls only configured provider hosts (SMTP, Razorpay, later messaging and bank verification) through named `HttpClient`s with fixed base addresses; no endpoint fetches a user-supplied URL (custom domains are stored, never fetched in PH-1); provider "test connection" hooks (WB-1.3.1) use the fixed host per provider. Verified by: review of new `HttpClient` registrations (BE-REV-023).

## 6c. Supply chain and delivery
- SEC-020 [NEW 2026-11-14 11:00] @PH-1 Lockfiles committed (`packages.lock.json` via `RestorePackagesWithLockFile`, `package-lock.json`); `dotnet list package --vulnerable --include-transitive` and `npm audit --audit-level=high` pass in CI with no unaccepted high or critical finding (`ship-checks`); each new dependency (Argon2 library, PDF/barcode/Excel libraries, NetArchTest) checked for maintenance, licence and look-alike names and reported by the builder. Verified by: CI steps, builder reports.
- SEC-021 [NEW 2026-11-14 11:00] @PH-1 Git history free of secrets: gitleaks on every CI run and in `run/secret-scan.ps1` before commits; full-history scan before the first push. Verified by: CI step and the pre-push check.
- SEC-022 [NEW 2026-11-14 11:00] @PH-1 CI workflows: `permissions: contents: read` at workflow level, actions pinned to commit SHAs, no secrets exposed to pull-request jobs from forks, no untrusted input interpolated in `run:` steps, no deploy job (gates G3/G4); Testcontainers images pinned by tag (`postgres:17-alpine`). Verified by: review of `.github/workflows/ci.yml` (BE-006).

## 7. Data protection and compliance
- **Personal data in PH-1:** users (name, email, mobile, photo, IP addresses and device names in sessions), company contacts, GSTIN and PAN (business identifiers, public in nature but treated as restricted), audit entries containing old/new values of the above. Bank details and salary data arrive in PH-3 and reuse SEC-007/SEC-BE-012.
- **Minimisation:** sessions keep IP and user agent for security only; revoked sessions older than 90 days and expired idempotency keys and reset tokens are purged by daily jobs (retention values to confirm with the developer; legal retention of tax records applies from PH-2).
- **Encryption at rest:** application-level AES-256-GCM for keys (and later bank data); disk-level encryption depends on the hosting decision (SD-010).
- **DPDP (listing §7.1, Release 1):** consent notice and consent records apply to storefront customers (PH-4); staff data access is restricted (SEC-007); each company is the data owner and the platform the processor (agreement in the technical document, not in code).
- **Audit:** append-only, masked sensitive values, Super Admin actions attributed (SEC-005, SEC-008).

## 8. Verification
| SEC item | Review check | Automated test / scan |
|----------|--------------|-----------------------|
| SEC-001 | BE-REV-017, UI-REV-014 | gitleaks (CI), `run/secret-scan.ps1` |
| SEC-002 | config review | pipeline integration test (HSTS in Production mode) |
| SEC-003 | BE-REV-006 | BE-T-005 to BE-T-008, BE-T-073, architecture test |
| SEC-004 | decision at G2 | RLS test if accepted |
| SEC-005 | BE-REV-016 | BE-T-030, BE-T-051 to BE-T-054, BE-T-068 |
| SEC-006 | BE-REV-017 | redaction unit test, BE-T-030 |
| SEC-007 | BE-REV-018 | BE-T-056, BE-T-087, BE-T-092 |
| SEC-008 | BE-REV-022, UI-REV-015 | BE-T-068 to BE-T-070, UI-T-019 |
| SEC-BE-001 | BE-REV-015 | BE-T-021 |
| SEC-BE-002 | BE-REV-015 | BE-T-025, BE-T-026, BE-T-037 |
| SEC-BE-003 | BE-REV-015 | token validation unit tests, BE-T-036 |
| SEC-BE-004 | BE-REV-015 | BE-T-028, BE-T-029, BE-T-031, BE-T-032, BE-T-038, BE-T-040, BE-T-049, BE-T-062, BE-T-067 |
| SEC-BE-005 | BE-REV-015 | BE-T-037 to BE-T-039 |
| SEC-BE-006 | BE-REV-014 | BE-T-041 to BE-T-047, BE-T-050, BE-T-063, BE-T-092 |
| SEC-BE-007 | BE-REV-003, BE-REV-004 | BE-T-007, BE-T-011, BE-T-014, BE-T-015 |
| SEC-BE-008 | BE-REV-018 | BE-T-010, BE-T-012 |
| SEC-BE-009 | BE-REV-021 | BE-T-053, BE-T-066, BE-T-106, BE-T-123, BE-T-124 |
| SEC-BE-010 | BE-REV-007 | BE-T-016 to BE-T-019 |
| SEC-BE-011 | BE-REV-023 | BE-T-083, BE-T-131, BE-T-132 |
| SEC-BE-012 | BE-REV-023 | BE-T-087, BE-T-092 |
| SEC-BE-013 | BE-REV-019 | BE-T-055, BE-T-056 |
| SEC-BE-014 | BE-REV-023 | BE-T-101, BE-T-102 |
| SEC-BE-015 | BE-REV-024 | BE-T-089, BE-T-133 |
| SEC-BE-016 | BE-REV-024 | BE-T-126 to BE-T-128 |
| SEC-UI-001 | UI-REV-012 | UI-T-004, UI-T-006 |
| SEC-UI-002 | UI-REV-013 | ESLint `react/no-danger` |
| SEC-UI-003 | UI-REV-008 | UI-T-010 (+ server BE-T-041, BE-T-045) |
| SEC-UI-004 | UI-REV-016 | Playwright CSP run on the production build |
| SEC-UI-005 | UI-REV-014 | gitleaks on `dist/` |
| SEC-UI-006 | UI-REV-015 | UI-T-019 |
| SEC-UI-007 | UI-REV-012 | UI-T-062 |
| SEC-010 | BE-REV-020 | header integration test |
| SEC-011 | BE-REV-020 | CORS integration test |
| SEC-012 | BE-REV-020 | BE-T-029 |
| SEC-013 | BE-REV-020 | BE-T-014, BE-T-026, BE-T-054, BE-T-080 |
| SEC-014 | BE-REV-020 | oversized-body integration test, BE-T-055 |
| SEC-015 | BE-REV-023 | review only |
| SEC-020 | builder report | CI vulnerability scans |
| SEC-021 | pre-push check | gitleaks full history |
| SEC-022 | workflow review | CI run |
