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
