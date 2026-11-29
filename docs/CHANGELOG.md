# Changelog — ERPKalagee

> Append-only. One entry per change set. Newest first. Times in the user's local timezone.

## CHG-002 — 2026-11-14 11:00 — PH-1 specs (MS-1.1 full detail; MS-1.2 to MS-1.4 item level), awaiting gate G2
- tech-spec.md: added TS-001 to TS-020 [NEW] (TS-001 to TS-007 full design for WB-1.1.1 to WB-1.1.5; TS-008 to TS-016, TS-018 to TS-020 item level; TS-017 stock engine full design: data model, ordered `FOR UPDATE` item locks + CHECK constraints, FEFO algorithm, failure cases, tests); MS-1.1 table definitions, index table naming the query each index serves, stock indexes, sequence diagrams, open questions OQ-T1 to OQ-T11 and contradictions C-1 to C-4. Template placeholder TS-001 replaced.
- api-contract.yaml: 48 MS-1.1 `/v1` operations with full schemas, problem responses and `x-permission`/`x-auth` [x-status NEW]; 120 MS-1.2 to MS-1.4 operations as `x-detail: outline` [x-status NEW]; `getHealth` re-stamped (x-implements REQ-NFR-011).
- backend-scope.md: added BE-001 to BE-063 [NEW] (BE-001 to BE-020 full detail, incl. local-dev docker-compose and CI in BE-006), BE-REV-001 to BE-REV-023, BE-T-001 to BE-T-122.
- ui-scope.md (App: admin): added UI-001 to UI-056 [NEW] (UI-001 to UI-019 full detail with states), UI-REV-001 to UI-REV-016, UI-T-001 to UI-T-057, E2E journeys J-1 to J-8; storefront not in PH-1.
- mobile-scope.md: "Not applicable for PH-1; the ERP Mobile App is PH-6", with the PH-1 API commitments the app depends on.
- cloud-scope.md: "Not applicable until the hosting provider is decided (SD-010, needed before MS-5.3)"; local-dev items moved to BE-006.
- security.md: threat model; added SEC-001 to SEC-008, SEC-010 to SEC-015, SEC-020 to SEC-022, SEC-BE-001 to SEC-BE-014, SEC-UI-001 to SEC-UI-006 [NEW]; SEC-MOB and SEC-CL not applicable yet; risks R-1 (no database row-level security) and R-2 (Super Admin without MFA) need a decision. Template placeholders replaced.
- traceability.md: Tech spec, Scope items and Security columns filled for the 38 PH-1 requirements and 7 PH-1 non-functional requirements.
- No REQ status changed.

## CHG-001 — 2026-11-14 10:25 — Requirements imported from FeatureListing v1.5 and the delivery plan
- Added REQ-001 to REQ-147 [NEW]: 128 Release 1 requirements tagged with phase and work batch (PH-1: 38, PH-2: 21, PH-3: 20, PH-4: 22, PH-5: 12, PH-6: 15) and 19 Release 2 requirements tagged `@backlog` with priority Won't now.
- Added REQ-NFR-001 to REQ-NFR-014 [NEW] (tenant isolation, security, responsive UI, audit trail, backups, GST and DPDP compliance, mobile-ready APIs, scale, run kit, mobile qualities and performance, accessibility).
- Kept REQ-DOC-001 unchanged.
- Filled vision, users and roles, out of scope and the assumptions/constraints/open questions table (16 rows).
- traceability.md: one row per REQ, REQ-NFR and REQ-DOC-001 with phase and work batch.

## CHG-000 — 2026-11-14 10:20 — Project initialised
- Created: requirements.md, SystemDesign.md and the document set from templates.

## 2026-11-15: G2 approved (CHG-003)
- G2 approved by the developer; PH-1 set ACTIVE. Suggested decisions kept as written; open questions carried forward (see SystemDesign section 8, tech-spec OQ-T1..T11).

## WB-1.1.1 frontend — 2026-11-15 10:35 — Admin app scaffold, design system, shell and API client (fe-builder)
- UI-001: NEW → IN-PROGRESS (builder started: tokens, shadcn components, responsive shell, empty dashboard, 404, route error, token contrast check, Playwright smoke).
- UI-002: NEW → IN-PROGRESS (builder started: client generated from the contract, QueryClient, problem-details handling, MSW handlers).
- design-brief.md section 2: derived palette and WCAG AA contrast table recorded (replaces "not generated yet").
- Known shortcuts: shortcut(UI-001) company name and user menu are placeholders until the auth session (UI-003); Hallmark lint not available, replaced by eslint-plugin-jsx-a11y plus `scripts/check-tokens.mjs`.
- UI-001 Hallmark carry-over (2026-11-15): sloplint FAILs fixed (10a transition-all named, 20 stamp, 27 motion-reduce, 67 tracking); 7b surfaces tinted to #FBFCFE (contrast table in design-brief.md section 2 re-derived) and on-* labels waived; F16 and F23 done.

## WB-1.1.1 backend — 2026-11-15 10:43 — Solution skeleton, persistence, tenancy, platform plumbing, API conventions, run kit and CI (be-builder)
- BE-001: NEW → IN-PROGRESS (builder started)
- BE-002: NEW → IN-PROGRESS (builder started)
- BE-003: NEW → IN-PROGRESS (builder started)
- BE-004: NEW → IN-PROGRESS (builder started)
- BE-005: NEW → IN-PROGRESS (builder started)
- BE-006: NEW → IN-PROGRESS (builder started)
- Fix round 1 (code review): idempotency loser re-reads with one bounded retry; security headers and CORS re-applied on 500 problems; plain-object results completed as 200, IResult without status fails loudly; fingerprint covers path + query + company; 1 MB limit on keyed requests (413); 5xx logs type and traceId only outside Development; mailpit healthcheck verified.
- Fix round 1 (test): F-1 run/run.json prepare step now sets its own ConnectionStrings__Default (no password) and PGPASSFILE=dev.pgpass (new dev-only pgpass file, same value as the compose default; avoids a password-in-string pattern so secret-scan stays unweakened); F-2 Permissions-Policy header added; G-1 DomainEntityTests (Domain unit coverage 100%); G-4 HstsTests (SEC-002, https request in Production).
- Known shortcuts: shortcut(BE-005) the idempotency record is completed in a write after the endpoint, not in the endpoint's transaction (a crash leaves the key in progress until it expires; upgrade when WB-1.1.3 can pass an ambient transaction); shortcut(BE-005) the key is optional, anonymous requests skip idempotency and the replay does not repeat the Location header (upgrade when WB-1.2.x adds required keys). New: a chunked body over 1 MB (no Content-Length) hits the buffer limit as an IOException, not a 413 (upgrade with a Kestrel MaxRequestBodySize policy); a live second race after the one retry returns 409 in-progress.

## CHG-004 2026-11-15 12:30: WB-1.1.1 close-out (partial, two manual confirmations pending)
- BE-001: IN-PROGRESS → IMPLEMENTED (review round 2 approved, tests pass)
- BE-002: IN-PROGRESS → IMPLEMENTED
- BE-003: IN-PROGRESS → IMPLEMENTED
- BE-004: IN-PROGRESS → IMPLEMENTED
- BE-005: IN-PROGRESS → IMPLEMENTED (known shortcuts recorded above)
- UI-002: IN-PROGRESS → IMPLEMENTED
- TS-001: NEW → IMPLEMENTED
- BE-006 stays IN-PROGRESS: the real start.cmd run (BE-T-020) is a USER-RUN check; see docs/test-results/WB-1.1.1.md section 5.
- UI-001 stays IN-PROGRESS: the Hallmark lint named in its acceptance criterion is not installed; the contrast check and axe scans (0 violations) stand in. Developer decides: accept the stand-in or install Hallmark.
- Test results: docs/test-results/WB-1.1.1.md (verdict PASS (MANUAL PENDING), 88 dotnet tests, 28 vitest tests, 9 Playwright tests incl. axe).
- BE-006: IN-PROGRESS → IMPLEMENTED (2026-11-15 12:40): the developer ran start.cmd and confirmed in chat that the API health check and the admin shell both answered (BE-T-020 / acceptance criterion 1, USER-RUN).
- UI-001: IN-PROGRESS → IMPLEMENTED (2026-11-15 14:05): Hallmark source-tier lint 0 FAIL (6 REFLEX 7b waived on the record: white label text on saturated fills; 3 optional WARN 29 glass overlays left), contrast 15 pairs AA, axe 0 violations, 28 vitest and 9 Playwright tests pass. Caveat: Hallmark's render tier did not run (it needs puppeteer-core, not installed), so render gates F17-F20, 23 and 44 are unverified.

## CHG-005 2026-11-15 14:30: spec defaults accepted
- Developer said "use your defaults" for the open spec questions: OQ-T1 (30 min inactivity, company override), OQ-T2 (15 min lock after 5 failures), OQ-T3 (8-128 chars, no composition rules), OQ-T4, OQ-T6 (5,000 INR approval value), OQ-T7 (600 requests/min), OQ-T9, OQ-T11, and contradictions C-2 (test GSTIN ends in 8), C-3, C-4. OQ-T5 (PAN rule) stays with the CA; OQ-T8 (expired batches in FEFO) is decided for PH-1 only and must be settled with the CA before PH-2 sales; OQ-T10 (row-level security) not built in PH-1, R-1 stays open.
- .gitignore: .idea/ ignored (personal IDE settings).

## WB-1.1.2 frontend: 2026-11-28 18:10: Authentication and sessions in the admin app (fe-builder)
- UI-003, UI-004, UI-005, UI-006, UI-007, UI-008: NEW → IN-PROGRESS (tagged 2026-11-15 13:55 by the first builder run, finished 2026-11-28: session layer, protected routes, login, forgot / reset / set password, change password, active sessions, inactivity timer, signed-in user and sign-out in the shell).
- Fixed while finishing: unit tests timed out on cold lazy imports and the first ESLint load; e2e files failed the node type check (build broken); Zod probed eval under the CSP of SEC-UI-004 (jitless); primary and destructive button hover colours were below 4.5:1; the open user menu failed axe aria-hidden-focus (now non-modal).
- Tests: 107 vitest tests (lines 96.7%), 28 Playwright tests incl. axe and a CSP run on the production build (API mocked), sloplint 0 FAIL (4 WARN). Journey J-2 against the real API and Mailpit is not yet run.
- Follow-up (rate limit on `POST /v1/auth/refresh`): a 429 no longer signs the user out; one retry after `Retry-After` (capped at 5 s), then the request fails and the session stays; API types regenerated; 4 tests added.
- Known shortcuts: shortcut(UI-003) the role-kind route wrappers show an inline denied message until UI-009 adds the 403 page; shortcut(UI-007) one page of 100 sessions, no pager.

## WB-1.1.2 backend: 2026-11-28 18:30: Authentication and sessions API (be-builder)
- BE-007, BE-008, BE-009, BE-010: NEW → IN-PROGRESS (tagged 2026-11-15 13:59 by the first builder run, finished 2026-11-28: users and Argon2id hashing, Super Admin seeder, login, JWT, refresh rotation with reuse detection, web cookie / mobile body, lockout and rate limits, session check with idle timeout, session list and logout, push tokens, forgot / reset / invite / change password, email sender, migration `Authentication`).
- Carried over from WB-1.1.1: a chunked body over 1 MB with an Idempotency-Key returns 413; a failure inside the exception handler is logged.
- New packages: Konscious.Security.Cryptography.Argon2 1.3.1 (MIT), Microsoft.AspNetCore.Authentication.JwtBearer 10.0.15 (MIT), Microsoft.IdentityModel.JsonWebTokens 8.19.2 (MIT).
- Also changed: `GET /health` status is an enum (same JSON, matches the contract); JSON numbers sent as strings are refused; CORS allows credentials for the configured origins; contract test compares request and response properties, types, enums and required.
- Tests: 223 pass (8 architecture, 81 unit, 134 integration).
- Existing development database: apply the new migration with `start.cmd -Reinstall` (the run kit runs the prepare step only once). Super Admin: set `Seed:SuperAdmin:Email` and `Seed:SuperAdmin:Password` with `dotnet user-secrets --project src/Kalgee.Api`.
- Security fix round 1 (2026-11-28 18:57): login and change-password count the attempt before the password check and never clear a lock set by another request; known and unknown identifiers share one failure-decay rule (column `users.last_failed_login_at`, migration `LastFailedLogin`); password reset is one transaction; `POST /v1/auth/refresh` limited to 30 per minute per IP (429 added to the contract); refresh refuses a user who is not active; push-token unique races are retried. Tests: 242 pass (8 architecture, 85 unit, 149 integration).
- Known shortcuts: shortcut(BE-008) security events are in the structured log only until `audit_log` exists (WB-1.1.3); shortcut(BE-008) lockout counters for unknown identifiers and rate limits are in memory of one instance (the 15 s session cache is also per instance); shortcut(BE-010) the email queue is in memory, no retry, plain SMTP without sign-in until WB-1.2.4; shortcut(BE-005) idempotency key optional (unchanged); shortcut(BE-008) refresh reuse detection covers only the immediately previous token; shortcut(BE-010) forgot-password answers a few ms later for known active accounts; shortcut(BE-005) forwarded headers are trusted from loopback proxies only, configure when hosting is decided (SD-010); shortcut(BE-008) more than 5 simultaneous correct logins of one account can get 429.
- Security fix round 2 (2026-11-28): sign-in is refused when the password or status changed between the check and the save (BE-008); change-password is one transaction (BE-010); 409 `conflict-version` declared on login and change-password in the contract.

## CHG-006 2026-11-28 19:00: spec wording after the WB-1.1.2 security review
- SEC-012: NEW → CHANGED: only `refreshToken` is cookie-authenticated; `logout` uses the bearer header (review finding 10).
- BE-T-027 and TS-002 login step: an invited user without a password answers 401 `invalid-credentials`, not 403 (review finding 11, SEC-BE-002).
- WB-1.1.3 note: BE-T-048 ("login before set-password") must follow the same rule.

## CHG-007 2026-11-28 19:49: WB-1.1.2 close-out
- BE-007, BE-008, BE-009, BE-010, UI-003, UI-004, UI-005, UI-006, UI-007, UI-008: IN-PROGRESS → IMPLEMENTED; TS-002: NEW → IMPLEMENTED.
- Security review: 3 rounds, approved. The two last minor findings were fixed (change-password during a rehash; a refresh 5xx keeps the session).
- Independent test: PASS (docs/test-results/WB-1.1.2.md): 250 dotnet, 116 vitest, 28 mocked Playwright tests, live journeys against the real API and Mailpit.
- One cross-tab timer unit test was flaky (delivery order between channels); made deterministic enough with a short real wait, 5 clean runs.
- F-1 (new migrations skipped on an existing dev database) was first carried over; fixed the same day, see CHG-008.

## CHG-008 2026-11-28 20:24: fixes found while checking the running app
- BE-006: database migrations now run on every API start (run/run.json); the unused dev.pgpass file is removed. Verified against a throwaway PostgreSQL: all migrations apply, a second run is a no-op.
- UI-003: the user menu is wider, so "Change password" no longer wraps.
- Test: the forgot-password browser test raced the lazy page load (3 of 25 runs failed); it now waits for the page. 140 of 140 over 5 repeats.
- Docs: CLAUDE.md type-check command for the web apps; apps/admin/DESIGN.md menu rule.
- Checked by hand in the running app: sign in, stay signed in after reload, sessions list and log out one session, change-password screen, sign out. Known: GET /v1/me answers 404 until WB-1.1.3.

## CHG-009 2026-11-29 00:30: WB-1.1.3 backend (roles, permissions, staff, audit trail, profile and files) (be-builder)
- BE-011, BE-012, BE-013, BE-014, BE-015: NEW → IN-PROGRESS (builder started and built; waiting for review and independent test). Build -warnaserror, format check and 287 tests pass (8 architecture, 94 unit, 185 integration).
- Database: migration `AccessAuditAndFiles` (modules, admin_roles, admin_role_permissions, roles, role_permissions, user_roles, audit_log with append-only trigger, files, users.admin_role_id and photo_file_id, companies.permissions_version).
- API: /v1/me (GET, PATCH), /v1/me/permissions, /v1/files, /v1/modules, /v1/roles, /v1/staff, /v1/audit-log, /v1/platform/admin-roles.
- Contract (additions only): createStaff gains 404; updateStaff and deactivateStaff gain 422.
- Security events are now stored in audit_log as well as the log (replaces shortcut(BE-008) log only).
- F-3 fixed on the server: an anonymous endpoint called with a bearer token no longer updates last_activity_at.
- Stricter than the specs, to be confirmed: a caller who is not the Company Admin can only grant, assign and manage within their own permissions; nobody manages their own account through the staff endpoints.
- Known shortcuts: shortcut(BE-013) no staff plan limit until BE-024; shortcut(BE-015) local disk file storage until WB-1.2.4; shortcut(BE-015) company users cannot read a platform company-logo file until WB-1.1.4; shortcut(BE-015) an upload retried with a new multipart boundary under the same Idempotency-Key gets 422.

## CHG-010 2026-11-29 01:00: WB-1.1.3 admin UI (permissions menu, roles, staff, profile, history, Company Admin roles) (fe-builder)
- UI-009, UI-010, UI-011, UI-012, UI-013, UI-014: NEW → IN-PROGRESS (tagged 2026-11-29 00:38; built, waiting for review and independent test).
- API client regenerated from the contract. The shared 403 page replaces shortcut(UI-003).
- Tests: npm run lint, typecheck, build pass; 160 vitest pass (UI-T-010 to UI-T-015 included, line coverage 96.8 %); 33 Playwright tests pass on the mocked API (journey J-3 and axe on the new screens); Hallmark source lint 0 FAIL, 4 WARN. Not run against the real API.
- Known shortcuts: shortcut(UI-011) role pickers and filters offer the first 100 roles; shortcut(UI-011) for a staff caller the grant ceiling is read role by role (at most 100); shortcut(UI-013) record history shows the last 12 months only.

## CHG-011 2026-11-29 01:08: WB-1.1.3 review round 1 fixes (be-builder)
- BE-014: the `kalgee.purge` bypass is removed from the audit_log trigger (migration `AccessAuditAndFiles`, uncommitted, amended in place; recreate a dev database that already applied it). The WB-1.2.4 retention purge must use a separate database role. TS-004 updated.
- BE-011: the system-role refusal code is `system-role`; `permission-not-grantable` carries `refused: [{module, action}]` (admin UI and mock read it); a failed permission-denied audit write no longer turns a 403 into a 500, and repeats are recorded once a minute per user and route.
- BE-015: the Super Admin logged in as a company can set the photo just uploaded (same company rule as upload).
- TS-003 clarification: non-admins grant and manage only within their own permissions and cannot manage themselves.
- Known shortcuts: shortcut(BE-015) no upload rate limit or orphan file clean-up; shortcut(BE-011) foreign keys to roles and users are not composite with company_id; SEC-BE-009 non-owner database role still open (due before the PH-1 gate); a multipart upload retried under the same Idempotency-Key gets 422 (due before PH-6); company logo files not readable by company users (WB-1.1.4); shortcut(UI-011) role pickers limited to 100 roles.

## CHG-012 2026-11-29 01:50: WB-1.1.3 close-out (review approved after round 1 fixes, independent test PASS)
- BE-011: IN-PROGRESS → IMPLEMENTED
- BE-012: IN-PROGRESS → IMPLEMENTED
- BE-013: IN-PROGRESS → IMPLEMENTED
- BE-014: IN-PROGRESS → IMPLEMENTED
- BE-015: IN-PROGRESS → IMPLEMENTED
- UI-009: IN-PROGRESS → IMPLEMENTED
- UI-010: IN-PROGRESS → IMPLEMENTED
- UI-011: IN-PROGRESS → IMPLEMENTED
- UI-012: IN-PROGRESS → IMPLEMENTED
- UI-013: IN-PROGRESS → IMPLEMENTED
- UI-014: IN-PROGRESS → IMPLEMENTED
- TS-003: NEW → IN-PROGRESS → IMPLEMENTED
- TS-004: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-001: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-002: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-003: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-004: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-005: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-012: CHANGED → IN-PROGRESS → IMPLEMENTED
- SEC-UI-001: NEW → IN-PROGRESS → IMPLEMENTED
- REQ-002: NEW → IN-PROGRESS → IMPLEMENTED
- REQ-003: NEW → IN-PROGRESS → IMPLEMENTED
- REQ-001: NEW → IN-PROGRESS
- REQ-004: NEW → IN-PROGRESS
- REQ-NFR-002: NEW → IN-PROGRESS
- REQ-NFR-005: NEW → IN-PROGRESS
- WB-1.1.2 rows left open at its close-out (REQ-002, REQ-003 and their security items) are flipped here.
- REQ-001, REQ-004, REQ-NFR-002 and REQ-NFR-005 stay IN-PROGRESS until the items of later work batches pass.
- The review fixes were checked by the independent tester and the orchestrator; no second reviewer round was run.

## CHG-013 2026-11-29 02:14: WB-1.1.4 backend (companies, Company Admin, 'login as', usage, GST states) (be-builder)
- BE-016, BE-017, BE-018, BE-019: NEW → IN-PROGRESS (builder started and built; waiting for review and independent test). Build -warnaserror, format check and 349 tests pass (8 architecture, 124 unit, 217 integration); Gstin validator 100% branch coverage.
- Database: new migration `CompanyManagement` (companies completed with unique GSTIN and PAN, status `expired`, soft delete; `company_status_history`; seeded `gst_states`). It needs an empty `companies` table (no earlier API could create a company).
- API: /v1/platform/companies (CRUD, status, status-history, admin, reset-credentials, impersonation, usage), /v1/platform/impersonation/end, /v1/reference/gst-states. Contract unchanged.
- Sign-in, refresh and every request of a suspended or deleted company's users are refused (`company-suspended` at sign-in); company users can now read their own company's platform logo file (closes shortcut(BE-015)).
- /v1/me carries `company` and `impersonation` during 'login as'; an audit row without a company written while impersonating gets the impersonated company.
- GSTIN example: tests use `24AAAAA0000A1Z8` (tech spec C-2).
- Known shortcuts: none new.

## CHG-014 2026-11-29 02:34: WB-1.1.4 admin UI (company list, form, detail, login-as banner) (fe-builder)
- UI-015, UI-016, UI-017, UI-018, SEC-UI-006: NEW → IN-PROGRESS (builder started and built; waiting for review and independent test). Lint, typecheck, build, 217 vitest tests (95.8% statements, 90.3% branches) and 36 Playwright tests on the mock API (including J-4 and axe on the new screens) pass.
- While acting as a company the app uses the login-as token (memory only), refreshes the Super Admin session every third of the idle timeout, never retries a refused company request with the own token, clears cached data on start and end, and closes the own profile pages.
- Shared changes: GSTIN rules in `shared/lib/gstin.ts`, `FilterSelect` moved out of the staff list, `PhotoField` takes a purpose (company logo), `useCreateSubmit` passes the created record, the error boundary now sits inside the shell, inactive tab text uses `text-muted-foreground` (contrast), a table without controls can be focused to scroll.
- Known shortcuts: UI-017 (the first 100 admin roles in the Company Admin form); UI-018 (the browser clock decides the client-side expiry of login-as).

## CHG-015 2026-11-29 02:40: WB-1.1.4 review round 1 fixes
- BE-018 (F1): 'login as' tokens are refused (403 `forbidden`) on change password, log out all, session list and delete, PATCH /v1/me and push token register/remove; contract documents the 403, admin schema regenerated, BE-T-070 covers each route. The admin app already hid these screens while acting; the test now covers all of them.
- UI-018 (F5): sign out ends the login-as session first, best effort; failure case now tested.
- tech-spec.md: TS-005 (Admin email change keeps sessions), TS-006 (own account routes refuse `act`; permissions shown versus granted).
- Known shortcuts: UI-018 (F2: the browser clock decides the client-side expiry of login-as); BE-018 (F3: /v1/me/permissions shows everything during login-as while granting stays capped).

## CHG-016 2026-11-29 03:12: WB-1.1.4 close-out (review approved after round 1 fixes, independent test PASS)
- BE-016: IN-PROGRESS → IMPLEMENTED
- BE-017: IN-PROGRESS → IMPLEMENTED
- BE-018: IN-PROGRESS → IMPLEMENTED
- BE-019: IN-PROGRESS → IMPLEMENTED
- UI-015: IN-PROGRESS → IMPLEMENTED
- UI-016: IN-PROGRESS → IMPLEMENTED
- UI-017: IN-PROGRESS → IMPLEMENTED
- UI-018: IN-PROGRESS → IMPLEMENTED
- TS-005: NEW → IN-PROGRESS → IMPLEMENTED
- TS-006: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-006: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-UI-006: IN-PROGRESS → IMPLEMENTED
- REQ-005: NEW → IN-PROGRESS → IMPLEMENTED
- REQ-006: NEW → IN-PROGRESS
- REQ-007: NEW → IN-PROGRESS
- REQ-006 and REQ-007 stay IN-PROGRESS until BE-036 (WB-1.3.1) and BE-033 (WB-1.2.4) pass.
- Open low findings: WB-1.1.4 F-1 (logout accepts a login-as token and expires the Super Admin refresh cookie; the admin app ends login-as first) and F-2 (expected refusals logged at Error).
- The review fixes were checked by the independent tester; no second reviewer round was run.

## CHG-017 2026-11-29 05:40: self-test of WB-1.1.3 and WB-1.1.4
- BUG-001: NEW (oversize photo upload shows the wrong message; found in the running app).
- Added docs/test-results/self-test-2026-11-29.md and docs/bugs.md. No product code changed.

## CHG-018 2026-11-29 05:52: BUG-001 fixed
- BUG-001: NEW → IN-PROGRESS → IMPLEMENTED (size check before upload in PhotoField; regression test added).
- Verified by the orchestrator as a quick one-layer fix: vitest 219, mocked Playwright 36, real Chrome profile and company logo; no separate reviewer or tester run.

## CHG-019 2026-11-29 06:18: full test run on commit 36ee34b
- All automated checks and live journeys passed; results in docs/test-results/self-test-2026-11-29.md section 8. No product code changed.

## CHG-020 2026-11-29 06:23: WB-1.1.5 backend started
- BE-020: NEW → IN-PROGRESS (builder started: cross-tenant suite, mobile-readiness test, oasdiff CI step, DevSeed, findings WB-1.1.4 F-1 and F-2).

## CHG-021 2026-11-29 06:49: WB-1.1.5 admin integration started
- UI-019: NEW → IN-PROGRESS (builder started: J-5 journey, UI-T-020, smoke sign-in, Hallmark audit, demo script, test weaknesses).

## CHG-022 2026-11-29 08:50: WB-1.1.5 closed (integration and milestone demo)
- BE-020, UI-019: IN-PROGRESS → IMPLEMENTED; TS-007: NEW → IMPLEMENTED (tester: PASS WITH OPEN ITEMS, docs/test-results/WB-1.1.5.md).
- REQ-NFR-001, REQ-NFR-004, REQ-NFR-009: NEW → IN-PROGRESS (linked items of later batches, the storefront screens or SEC-BE-010 are still open).
- Review round 1: PASS, no blocking finding. Applied before the test run, with no second review: untranslated database failures log state and constraint (with a test), cross-tenant exemption list pinned, SMOKE_BASE limited to localhost, mock reactivate restores the previous status.
- BUG-002: NEW (refresh cookie stays after the inactivity sign-out; the @idle live journey fails). BUG-003: NEW (table header does not stick, DES-040).
- Waiting for the developer at the milestone gate: PATCH /v1/me with another company's photo id answers 400, and list filters with another company's id answer 200 with no rows (the acceptance text says 404 or 403; nothing is leaked or written); startImpersonation takes no Idempotency-Key (it would mean storing a credential).

## CHG-023 2026-11-29 10:14: open points of WB-1.1.5, after a browser walk of the running code
- BUG-002, BUG-003: NEW → IN-PROGRESS → IMPLEMENTED. BUG-004: NEW → IN-PROGRESS → IMPLEMENTED (docs/bugs.md).
- The smoke sign-in now fails without credentials (SMOKE_SKIP_SIGNIN=1 leaves it out on purpose). The logout description in api-contract.yaml covers login-as and ended sessions. The oasdiff image is pinned by digest.
- Review PASS after one change (typed text shaped like a date crashed the History panel); independent check PASS for the three bugs. Not seen by a second review or the tester: the added test for a session ended from another device.

## CHG-024 2026-11-29 10:48: security scanners and Firefox run
- Results in docs/test-results/WB-1.1.5.md. No product code changed. Open: GHSA-g3hv-75wg-m249 in development tooling (accepted for now); the Firefox page crash during the accessibility scan.

## CHG-025 2026-11-29 11:50: milestone MS-1.1 accepted by the developer
- The developer walked the demo script and replied "accept". MS-1.1: PLANNED → DONE.
- Accepted with it: PATCH /v1/me with another company's photo id answers 400; list filters with another company's id answer 200 with no rows; startImpersonation takes no Idempotency-Key.
- Not yet testable: the milestone criterion about a "Products: view" role waits for the Products module.

## CHG-026 2026-11-29 12:35: GitHub browser-test step
- BUG-005: NEW → IN-PROGRESS (timeout and CI reporter in apps/admin/playwright.config.ts; no assertion changed; waits for a passing GitHub run).

## CHG-027 2026-11-29 13:12: second GitHub run failed; two causes fixed
- BUG-006: NEW → IN-PROGRESS (visible change on phones: long names wrap in the pinned column). Test timing fix in a11y.spec.ts; no assertion weakened.
- Checked by the orchestrator only: lint, typecheck, vitest 219, Playwright 42 on Windows and on Linux (also one slow processor and widened text). No separate review.

## CHG-028 2026-11-29 14:01: GitHub run 8 passed
- BUG-005, BUG-006: IN-PROGRESS → IMPLEMENTED (commit 0add212; jobs backend, admin (42 browser tests), api-contract and secret-scan passed).

## CHG-029 2026-11-29 14:40: MS-1.2 specs and PH-1 re-sizing (planning, no product code)
- Re-sizing approved by the developer: PH-1 remaining batches 15 to 12 (4 per milestone), stock valuation in WB-1.4.3. SEC-BE-009 added to WB-1.2.1, the rest of BUG-004 to WB-1.2.4. WB references moved in requirements, traceability, specs and contract tags; history entries keep the old numbers. Details: Initial-Requirement/README.md "Re-plans".
- MS-1.2 specs written, waiting for gate G2: TS-008 to TS-011 detailed, TS-021 to TS-023 new; BE-064, BE-065, BE-067 and UI-057 new, BE-066, UI-058, UI-059 split out for later batches; SEC-BE-009 and SEC-BE-011 detailed, SEC-BE-015 and SEC-BE-016 new; BE-T-123 to BE-T-134, BE-M-001, UI-T-058 to UI-T-060; open questions OQ-12 to OQ-20.
- API contract: 42 MS-1.2 outline operations detailed, `cancelOffboarding` added. `api-contract.approved.yaml` unchanged: oasdiff reports 20 expected differences (outline operations gaining bodies and parameters) until G2 is approved and the snapshot is replaced.
- Tooling: `.dev-pipeline/redate.mjs` and `delivery.json` accept a batch count per milestone.

## CHG-030 2026-11-29 14:51: gate G2 approved for MS-1.2
- The developer approved the MS-1.2 specs (CHG-029) with the defaults of OQ-12 to OQ-20.
- docs/api-contract.approved.yaml replaced by docs/api-contract.yaml (BE-T-075 baseline).
- Next: WB-1.2.1.

## CHG-031 2026-11-29 15:20: database least privilege (BE-064, WB-1.2.1)
- BE-064: NEW → IN-PROGRESS (builder started; stays IN-PROGRESS until the security review and the tester pass).
- Three database roles: owner (migrations), `kalgee_app` (the running API), `kalgee_purge` (retention job, not read yet). New `ops/db/roles.sql`, one-shot Compose service `db-roles`, migration `LeastPrivilege` (grants only), startup guard `Api/Startup/DatabaseRoleGuard.cs`.
- Changed for developers: `start.cmd` applies the roles before the migrations; `dotnet ef` now needs `ConnectionStrings__Migrations` (owner); the API refuses an owner or superuser in `ConnectionStrings__Default` (a local `.env` or user secret that sets it has to name `kalgee_app`). CI applies roles and migrations to a new database.
- Tests: the integration tests run the API as the application role; test set-up DDL uses an owner connection. BE-T-123 and BE-T-124 added (traits `Batch=WB-1.2.1`).
- Known shortcuts: shortcut(BE-064) `roles.sql` sends the password inside `ALTER ROLE`, so a server logging DDL would record it; upgrade to a pre-hashed SCRAM verifier when hosting is decided (SD-010).
- Security review fixes (M-1, m-1, m-2, m-4): the guard also refuses CREATEROLE, CREATEDB, BYPASSRLS, REPLICATION, membership of any role and CREATE on the database, and checks each connection string on its own; `roles.sql` runs in one transaction and also refuses REPLICATION and any membership; `.env.example` says the three database passwords stay equal for `start.cmd`.
- Constraint: later migrations must run as the same owner role, because the default privileges of `LeastPrivilege` apply only to objects that role creates.
- Due in WB-1.2.3 (BE-067), not fixed here (m-3): the `audit_log` trigger blocks `DELETE` by `kalgee_purge`.
- Accepted, no change (m-5): the database roles may still create temporary tables.

## CHG-032 2026-11-29 16:10: plans, subscription life cycle and job runner (BE-021 to BE-023, WB-1.2.1)
- BE-021, BE-022, BE-023: NEW → IN-PROGRESS (builder started; they stay IN-PROGRESS until the review and the tester pass).
- API: the five plan operations, `getCompanySubscription`, `applySubscriptionAction` and `listSubscriptionEvents`, Super Admin only. The contract is unchanged.
- Database: migration `Subscriptions` (`plans`, `plan_cycles`, `subscriptions`, `subscription_events`, `job_runs`, `company_status_history.source`; `changed_by` may be empty for changes made by a job). `subscription_events` is append-only for `kalgee_app`; `kalgee_purge` may read and delete `subscriptions` and `subscription_events`.
- Jobs: in-process runner (15 minutes, one advisory lock per job, `job_runs`) with the expiry, grace and suspension job.
- Tests: BE-T-076, BE-T-077, BE-T-078, BE-T-125, BE-T-126 (traits `Batch=WB-1.2.1`); the cross-tenant suite, the contract test and the migration test cover the new routes, tables and indexes. Test hosts do not start the job scheduler unless a test asks for it.
- Decisions of the builder where TS-008 is silent: actions per status are upgrade and downgrade on any current subscription; renew on any but paused; pause only while active; cancel on trial, active and grace; a cancelled subscription that reaches its end suspends the company; pausing leaves the company status as it is.
- Review fixes (M1, m1, m2): manual reactivate follows the subscription and is refused when it has ended; a lost race for the current subscription is 409 for every action; pause, upgrade, downgrade and cancel are judged as of today, not on a status the job has not yet advanced. TS-008 records these rules.
- Open (developer decision, not fixed): m3, a future `startDate` is accepted; m4, a company suspended by its subscription cannot also be suspended manually.
- Known shortcuts: none new.

## CHG-033 2026-11-29 16:54: plan screens and company subscription panel (UI-020, UI-021, WB-1.2.1)
- UI-020, UI-021: NEW → IN-PROGRESS (builder started; they stay IN-PROGRESS until the review and the tester pass).
- Admin app: `/platform/plans` list, new and edit form, "Plans" menu entry; "Subscription" tab on company detail with the actions valid for the status and the history. Client types regenerated from `api-contract.yaml` (contract unchanged).
- Mock API: plans, subscriptions and history added; a manual reactivation is refused when the subscription has ended; one dummy company with an expired subscription.
- Tests: UI-T-021, UI-T-022; browser journey and accessibility scans tagged @WB-1.2.1. Run by the builder on Windows: vitest 246, lint, typecheck, build, mocked e2e 47 (5 tagged), 0 failed.
- Review fixes (UI-020, UI-021): the open action dialog keeps the subscription version it opened with, so a retry after a lost response repeats body and Idempotency-Key (a version conflict offers "Reload"); a cancellation after the end date says that it ends now and suspends the company; actions are offered by today's date in the company time zone and the renew message follows the returned status; reactivate text corrected; a failed plan refetch keeps the dialog form; archive moves focus to the list and has its own conflict message; a refused module list focuses its first checkbox. Mock mirrors the dated rules; its expired company now ended five days ago and the journey renews it.
- Tests after the fixes (Windows): vitest 259 in 25 files with `--maxWorkers=3` (with the default workers 10 files did not start: worker start timeout, little free memory), coverage lines 96.87 %; lint, typecheck, build; mocked e2e 47 (5 tagged @WB-1.2.1), 0 failed.
- Known shortcuts: shortcut(UI-021) the plan picker offers the first 100 plans; upgrade to a searchable picker when there are more.

## CHG-034 2026-11-29 17:52: close-out of WB-1.2.1
- Budget: the developer raised this batch's weekly stop from 55% to 95% ("Raise 95%"); used 10 points (46% to 56%).
- Reviews: BE-064 security review approved (round 2); CHG-032 approved (round 2); CHG-033 approved (round 2). Tester: PASS (docs/test-results/WB-1.2.1.md). Tester added one audit-trail test in PlanTests.cs.
- BE-064, BE-021, BE-022, BE-023: IN-PROGRESS → IMPLEMENTED (tested)
- UI-020, UI-021: IN-PROGRESS → IMPLEMENTED (tested)
- TS-021, TS-008: NEW → IMPLEMENTED
- SEC-BE-009: NEW → IN-PROGRESS (stock tables not built; purge-role audit delete due in BE-067)
- REQ-008, REQ-009: NEW → IN-PROGRESS (remaining criteria in WB-1.2.2)
- docs/tech-spec.md TS-008: run-out subscription rule added.
- Incident: during CHG-031 one docker compose exec reached the developer database container and ran read-only SELECTs; nothing written, restarted or removed.
- Open decisions: future start dates (m3); manual suspension over a subscription suspension (m4); a paused subscription keeps the earlier company status on reactivate (review note).
- Client guide unchanged: no requirement became IMPLEMENTED.

## CHG-035 2026-11-29 18:19: subscription behaviour decisions (not built)
- Developer accepted all three: refuse future start dates; allow a manual suspension over a subscription suspension; a paused subscription reactivates to active.
- TS-008: IMPLEMENTED → CHANGED
- BE-022: IMPLEMENTED → CHANGED


## CHG-036 2026-11-29 18:23: build of WB-1.2.2 unit 1 (backend)
- BE-022: CHANGED → IN-PROGRESS (building the CHG-035 decisions)
- BE-024: NEW → IN-PROGRESS (started)

## CHG-037 2026-11-29 19:04: build of WB-1.2.2 unit 2 (backend)
- BE-025: NEW → IN-PROGRESS (built; waiting for review and test)
- BE-026: NEW → IN-PROGRESS (built; waiting for review and test)
- docs/api-contract.yaml: CompanyUsage gains optional maxStaff, maxProducts, maxOrdersPerMonth (additive).
- Migrations: UsageCounters, Notifications.
- Known shortcuts: shortcut(BE-025) rate buckets and request counts are in one instance's memory; counts since the last flush are lost if the process is killed.

## CHG-038 2026-11-29 20:27: build of WB-1.2.2 admin web (UI-022 to UI-024)
- UI-022: NEW → IN-PROGRESS (built; waiting for review and test)
- UI-023: NEW → IN-PROGRESS (built; waiting for review and test)
- UI-024: NEW → IN-PROGRESS (built; waiting for review and test)
- CHG-035 check (UI-021): the browser and test mocks refuse a start date after today and reactivate a company with a paused subscription as active; tests added. No new Suspend button.
- Fix found while testing UI-023: the message of a staff activation or deactivation on the list was lost when the row re-rendered (StaffStatus.tsx).
- Review round 1 fixes: focus moves to the Billing settings tab; the Idempotency-Key is kept on 409 `idempotency-in-progress` and 429; invoice paid date in local time; notification links checked by URL parsing; one staff status change at a time; tests added.
- Backend alignment: history action `payment` labelled; mocks follow the built billing rules (settings start at version 0, state-code place of supply, `periodStart` and `paidOn` field errors); tests added.
- Known shortcuts: shortcut(UI-024) company pickers offer the first 100 companies; the payment date defaults to the Indian date; the browser mock charges a fixed amount.

## CHG-039 2026-11-29 20:52: build of WB-1.2.2 unit 3 (backend)
- BE-027: NEW → IN-PROGRESS (built; waiting for review and test)
- BE-028: NEW → IN-PROGRESS (built; waiting for review and test)
- Migrations: SubscriptionInvoices, SubscriptionPayments.
- New packages: PDFsharp-MigraDoc 6.2.4 (MIT); System.Security.Cryptography.Pkcs 10.0.15 pinned over its vulnerable 8.0.1; PdfPig 0.1.14 (Apache 2.0, tests only). Embedded font: Roboto Regular and Bold, Apache 2.0 (src/Kalgee.Infrastructure/Pdf/Fonts).
- Not in the contract text, for review: issueSubscriptionInvoice answers 400 on periodStart outside the subscription; recordManualPayment answers 400 on a paidOn after today; updatePlatformSettings answers 400 for sections other than billing until BE-032; the company invoice routes refuse login-as tokens (403); subscription history gains the action `payment`.
- Known shortcuts: none new; shortcut(BE-005) narrowed (payments now require Idempotency-Key).
- Review round 1 fixes (2026-11-29): overlapping invoice periods answer 409 `invoice-exists`; purge role reads only invoices and payments; CORS exposes `Retry-After`; `paidAt` description in the contract; BE-027/BE-028 name the company invoice operations.

## CHG-040 2026-11-29 21:43: WB-1.2.2 closed out
- REQ-009: IN-PROGRESS → IMPLEMENTED
- REQ-010: NEW → IN-PROGRESS
- REQ-011: NEW → IN-PROGRESS
- REQ-123: NEW → IN-PROGRESS
- TS-008: CHANGED → IMPLEMENTED
- TS-009: NEW → IMPLEMENTED
- TS-010: NEW → IMPLEMENTED
- BE-022: IN-PROGRESS → IMPLEMENTED
- BE-024: IN-PROGRESS → IMPLEMENTED
- BE-025: IN-PROGRESS → IMPLEMENTED
- BE-026: IN-PROGRESS → IMPLEMENTED
- BE-027: IN-PROGRESS → IMPLEMENTED
- BE-028: IN-PROGRESS → IMPLEMENTED
- UI-022: IN-PROGRESS → IMPLEMENTED
- UI-023: IN-PROGRESS → IMPLEMENTED
- UI-024: IN-PROGRESS → IMPLEMENTED
- SEC-BE-016: NEW → IMPLEMENTED
- Reviews: admin and backend, one fix round each (the fixes were not re-reviewed; checked by the tester's runs). Tester: PASS WITH OPEN ITEMS (docs/test-results/WB-1.2.2.md).
- REQ-010 stays IN-PROGRESS: product and monthly order limits come with those modules (WB-1.4.1, PH-2). REQ-011: Razorpay in WB-1.2.3. REQ-123: low stock, order and payment-due notices come with their modules.
- Not run: live billing journey on the real API, smoke test (developer), Semgrep.
- Open decisions: role save after a downgrade; Suspend button for a subscription-suspended company; Reactivate dialog wording (wrong for a paused subscription); two migrations per build unit against TS 3.5.
- Carried minor findings: shared "latest subscription" query (six copies); BE-065 must handle the nested transaction in SubscriptionService; a manual invoice for part of a period stops the automatic renewal invoice for it; "Place of supply" shows the state code.
- Client guide: REQ-009 added to docs/FEATURE.html.
