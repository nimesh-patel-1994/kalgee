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
