# Test results: WB-1.1.1 (PH-1, MS-1.1), round 2 of 3

Date: 2026-11-15. Verifier: tester agent (independent). **Round 2 verdict: PASS (MANUAL PENDING)**: F-1 and F-2 fixed, G-1 and G-4 closed. Round 1 text follows in sections 1 to 9 as history.

## Round 2 results
| Check | Result |
|-------|--------|
| `dotnet build -warnaserror`, `dotnet format --verify-no-changes` | PASS (0 warnings; format exit 0) |
| `dotnet test` with coverage | PASS: Architecture 8, Unit 30, Integration 50 = 88 pass, 0 fail, 0 skipped |
| admin `npm ci`, `npm run lint` (eslint + token contrast), `npx tsc --noEmit`, `npm run build` | PASS |
| admin `vitest --run --coverage` | PASS 28/28 (stmts 89.7, branches 91.6, funcs 87.8, lines 91.4). One earlier run during heavy machine load showed 3 failures in 1 file; 3 reruns were green. Not reproduced; watch for a timing-sensitive test (not a criterion issue) |
| Playwright (build + preview, incl. 5 axe specs, `@smoke`) | PASS 9/9, 0 axe violations |
| `npm audit --audit-level=high` | PASS (no high or critical) |
| `run/secret-scan.ps1` (after this file was written) | PASS: nothing found |
| `dotnet list package --vulnerable --include-transitive` | PASS, 8 projects, none vulnerable |
| F-1 reproduction (below) | PASS |
| F-2 | PASS: live `/health` now returns `Permissions-Policy: camera=(), microphone=(), geolocation=()` plus the other four headers; `SecurityHeadersTests` pass |
| G-4 | CLOSED: `HstsTests` (SEC-002, Production HTTPS response carries Strict-Transport-Security) passes |

### F-1 reproduction (start.cmd steps simulated, start.cmd not invoked)
- Own compose project `kalgeeverify2` with its own volume (developer volume `kalgee-dev_kalgee-pg-data` untouched), `up -d --wait`: postgres and mailpit healthy.
- Ran the exact `prepare` line from `run/run.json` with start.ps1's own mechanics (`Push-Location` to the app dir, `cmd.exe /c <line>`): `%CD%` expands in cmd, so PGPASSFILE points at `dev.pgpass`; `dotnet ef database update` applied `InitialCreate`, exit 0. No ambient PGPASSWORD was set, so the pgpass route is what authenticated.
- Started API and admin with the start commands and env exactly as start.ps1 builds them (`set "k=v" && ...`): `GET /health` 200 `healthy` (database healthy) after about 2 s; admin `http://localhost:5173/` 200.
- Clean-checkout variant: copied the sources to a folder whose path has spaces (`sp ace\ERP Kalagee`), restored, ran prepare again from there: exit 0 (database already up to date, authentication succeeded). Quoting works because the whole `set "PGPASSFILE=..."` is inside quotes and cmd (not PowerShell) expands `%CD%`; The file was found in both layouts.
- Teardown: `down -v` on `kalgeeverify2` only; `kalgee-dev_kalgee-pg-data` still present; the API process (Kalgee.Api.exe, PID 23100, orphaned by `dotnet run`) and the cmd/vite tree were killed by PID; final check: no Kalgee.Api process, ports 5000, 5173, 5432 not listening, no leftover containers, temp copy deleted.
- Caveat for the developer: start.ps1 marks an app as prepared in `run\.first-run-done`; if prepare ever fails the marker is not written, so a rerun retries. Fine.

### `dev.pgpass` check
Content: two comment lines and one `localhost:5432:kalgee_dev:kalgee:<dev default>` entry, ASCII, LF only (no CR), no other secrets. The login equals the documented default in `docker-compose.dev.yml` and `run/run.json` (dev-only, 127.0.0.1-bound). Its header says it is not a secret. It could be flagged by a scanner or mistaken for a real secret by a new reader, but the comment explains it, the same value already sits in run.json, and the secret scan passes (see verdict). Risk accepted: PASS. Note for the developer: if `.gitattributes`/autocrlf ever converts it to CRLF, Npgsql may fail to match; it is LF here and the clean-copy test passed. It does not apply when POSTGRES_PASSWORD or POSTGRES_PORT is overridden in `.env` (the prepare line has fixed port 5432 and the default login), which is the same limit as run.json env.

### Coverage per assembly (unit + architecture + integration merged, line)
| Assembly | Target | Measured | Status |
|----------|--------|----------|--------|
| Kalgee.Application | 80% | 91.0% (81/89) | MET |
| Kalgee.Domain | 80% | 100% (22/22) | MET (G-1 closed) |
| Infrastructure 86.6%, Api 61.2%, Migrations 95.4% | no target | info | |
Branch-100% classes (Gstin, FefoAllocator, PermissionSet, TaxCalculator) are not built yet.

### Remaining gaps, judged
- G-2 (contract test ignores `required` and `enum`): acceptable for this batch; the generated schema is stricter than the contract and the admin types match. Fix when the first real endpoints arrive (WB-1.1.2 onward).
- G-3 (tests not named `REQ-nnn AC-n`, no test names in `traceability.md`): acceptable now, does not block an acceptance criterion; the mapping in section 3 is the evidence. The orchestrator should copy section 3 into the Tests column of `docs/traceability.md` before close-out.
- G-5 (Hallmark not installed): NOT RUN; install `npx skills@1.7.4 add nutlope/hallmark -g`; the contrast stand-in and axe pass. Developer or the phase gate to run.
- G-6 (paging and idempotency proven on test-only endpoints): acceptable; the batch defines the mechanism and real endpoints follow in Phase 2.
- Still NOT RUN here: gitleaks, Semgrep, `dotnet list package --vulnerable`, CI on a pull request, the real `start.cmd` double-click (BE-T-020 / AC 1: MANUAL PENDING, steps in section 5; the simulated chain above passes).

---
Round 1 (history):

## 1. Commands and results
| Command | Result |
|---------|--------|
| `dotnet build Kalgee.sln -warnaserror` | PASS, 0 warnings, 0 errors |
| `dotnet test Kalgee.sln` (before verifier additions) | PASS: Unit 22, Architecture 8, Integration 47 (Testcontainers PostgreSQL), 0 failed, 0 skipped |
| `dotnet test` with coverlet (`XPlat Code Coverage`) | see section 6 |
| `dotnet test` after verifier additions | 77 pass, **3 fail** (the new tests that expose the two findings) |
| admin `npm ci` | PASS (npm audit notes 12 moderate/low, 0 high) |
| admin `npm run lint` (eslint + `check-tokens.mjs`) | PASS, 15 contrast pairs meet WCAG 2.2 AA |
| admin `npx tsc --noEmit` | PASS |
| admin `npm test -- --run --coverage` | PASS, 6 files, 28 tests |
| admin `npm run build` | PASS (chunk-size warning only, not an error) |
| admin `npm run e2e` (Playwright, chromium, build + preview) | PASS, 9 of 9 (4 existing, 5 new axe tests) |
| `npm audit --audit-level=high` | PASS (no high or critical; 10 moderate, 2 low in dev tooling) |
| `run/start.ps1 -DryRun` | runs; plan lists db, API (5000), admin (5173) in the right order, no secrets, no cloud commands. See finding F-1 |
| Live API check (section 4) | PASS except F-2 |
| Hallmark lint | NOT RUN: Hallmark is not installed. `check-tokens.mjs` is a stand-in (contrast only). Install: `npx skills@1.7.4 add nutlope/hallmark -g`, then `node ~/.claude/skills/hallmark/scripts/sloplint.mjs --url http://localhost:5173/ --scope app --render` |
| `dotnet format --verify-no-changes`, gitleaks, `dotnet list package --vulnerable`, Semgrep, CI workflow on a pull request | NOT RUN in this round (CI is green-on-PR evidence for the developer; run the first three locally before the commit) |

## 2. Findings (failing items)
- **F-1 (blocker, BE-006 / BE-T-020 / AC 1): `start.cmd` stops at the database step.** `run/run.json` gives the API app `env` (connection string and PGPASSWORD), but `run/start.ps1` applies `env` only to the `start` command, not to `prepare`. The `prepare` command `dotnet ef database update ...` therefore runs with no connection string; `DesignTimeDbContextFactory` falls back to `Host=localhost;Database=kalgee_design_time`, and Npgsql fails with "No password has been provided but the backend requires one". start.ps1 then calls `Fail` (exit 1) before the API or the admin app start. Reproduced against the compose PostgreSQL. Verified fix: the same command with `set ConnectionStrings__Default=Host=localhost;Port=5432;Database=kalgee_dev;Username=kalgee;(dev password omitted) && dotnet ef ...` in the `prepare` entry applies the migration (exit 0). Options: put that `set ... &&` prefix in the `prepare` entry of `run/run.json`, or give `DesignTimeDbContextFactory` the dev defaults when `ASPNETCORE_ENVIRONMENT` is Development. Guard test added: `RunKitManifestTests.Prepare_DatabaseMigration_CarriesItsOwnConnectionString` (fails now).
- **F-2 (low to medium, SEC-010 / BE-REV-020): `Permissions-Policy: camera=(), microphone=(), geolocation=()` is missing** on API responses (live `/health` and the 404 problem response). Present: `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, CSP `default-src 'none'; frame-ancestors 'none'`. The existing header test asserts only 2 of the listed headers. Added `SecurityHeadersTests.Get_Response_CarriesEverySec010Header` (2 cases, fail now on Permissions-Policy; Referrer-Policy assertion is covered by it too).

## 3. Acceptance criteria and scenarios to tests
Test project paths are under `tests/`; names are the xUnit method names (the `Scenario` trait carries the BE-T id). Names do not follow the `REQ-nnn AC-n` pattern of the skill and `docs/traceability.md` has no test column filled: gap G-3.

| Criterion / scenario | Test(s) | Result |
|----------------------|---------|--------|
| AC 1: fresh clone, `start.cmd`, health and shell answer within 2 minutes (BE-T-020) | static: `RunKitManifestTests.Apps_ListApiOnPort5000AndAdminOnPort5173WithHealthUrls`; `Prepare_DatabaseMigration_CarriesItsOwnConnectionString` | static part PASS and FAIL (F-1); full run is MANUAL (USER-RUN), section 5 |
| AC 2: two companies' rows, query as A returns no B row (BE-T-005) | `TenantIsolationTests.Query_AsCompanyA_ReturnsNoCompanyBRows`, `Get_ListAsCompanyA_ReturnsNoCompanyBRows` | PASS |
| AC 3: design tokens, Hallmark lint, no Floor finding (UI-001) | `design-system.test.ts` "meets WCAG AA for every required pair", `check-tokens.mjs`; axe scans (new) | PASS for stand-in; real Hallmark NOT RUN |
| AC 4: list without paging params returns bounded first page with paging fields (BE-T-013) | `PagingTests.Get_ListWithoutPagingParameters_ReturnsBoundedFirstPageWithPagingFields`, `Get_SecondPage_ReturnsTheRestWithoutNextPage`; unit `Create_NoParameters_ReturnsFirstPageOf25` | PASS (runs on a test endpoint; no real list endpoint exists yet) |
| AC 5: same idempotency key twice gives one record and the first result (BE-T-016) | `IdempotencyTests.Post_SameKeyTwice_CreatesOneRecordAndReplaysTheFirstResult`, `SharedHelper_CreateEndpoint_IsIdempotent` (shared helper `IdempotencyAssertions`) | PASS |
| BE-T-001 layers, no MediatR | `LayerRulesTests` (6 tests) | PASS |
| BE-T-002 migrations snake_case | `MigrationTests.Migrate_EmptyDatabase_CreatesSnakeCaseSchemaWithoutPendingModelChanges` | PASS |
| BE-T-003 audit stamping | `AuditAndConcurrencyTests.Create_ClientSendsCreatedAt_ServerStampsFromClockAndUser`, `Update_LaterSave_ChangesUpdatedStampOnly` | PASS |
| BE-T-004 stale version 409 | `Patch_StaleVersion_Returns409ConflictVersionAndKeepsRow` | PASS |
| BE-T-006 cross-tenant write throws | `Save_ModifyingCompanyBRow...`, `Save_DeletingCompanyBRow...`; unit `TenantGuardTests` | PASS |
| BE-T-007 company id forced to tenant | `Save_AddedRowCarryingCompanyB_IsStoredForTheCurrentTenant`; unit `Apply_AddedEntityWithOtherCompanyId_SetsTenantCompany` | PASS |
| BE-T-008 no tenant fails closed | `Query_WithNoTenant_ThrowsInsteadOfReturningRows`, `Get_AnonymousListOfTenantTable_Returns500ProblemNotData` | PASS |
| BE-T-009 /health 200 / 503 | `HealthTests.Health_DatabaseUp_Returns200Healthy`, `Health_DatabaseUnreachable_Returns503Unhealthy` | PASS |
| BE-T-010 500 problem+json without internals | `ErrorHandlingTests.Get_UnexpectedException_Returns500ProblemWithoutInternals` (Production) | PASS |
| BE-T-011 validation 400 with field errors | `Post_InvalidBody_Returns400ValidationFailedWithFieldErrors`, `Post_MalformedJson_Returns400MalformedRequest` | PASS |
| BE-T-012 OpenAPI vs contract | `OpenApiContractTests.GeneratedDocument_ImplementedOperations_MatchTheContract` | PASS (weak: see G-2) |
| BE-T-014 / 015 paging limits, sort whitelist | unit `PagingTests` (page 0, size 101, bad sort), integration `Get_PagingOutOfRange_Returns400`, `Get_SortFieldNotWhitelisted_Returns400` | PASS |
| BE-T-017 different body, same key: 422 | `Post_SameKeyDifferentBody_Returns422KeyReused` | PASS |
| BE-T-018 concurrent same key | `Post_TwoConcurrentRequestsWithOneKey_CreateOneRecord` | PASS |
| BE-T-019 two users, same key | `Post_SameKeyByTwoUsers_CreatesTwoIndependentRecords` | PASS |
| SEC-003 / architecture: IgnoreQueryFilters only in allow-list | `TenantRulesTests` (2 tests) | PASS |
| SEC-BE-010 idempotency per user, 7-day expiry | BE-T-019 test, `Cleanup_ExpiredKeys_AreDeletedAndFreshOnesKept`, `Post_SameKeyAfterRetentionExpired_StartsANewRequest` | PASS |
| SEC-006 log redaction | `RedactionPolicyTests`, `Get_UnexpectedException_Production_LogsTypeAndTraceIdButNotTheMessage` | PASS |
| SEC-010 security headers | `Get_AnyResponse_CarriesSecurityHeaders` (2 headers); new `SecurityHeadersTests` | PASS partial, FAIL new (F-2) |
| SEC-002 HSTS in Production | no test found | GAP G-4 (verify with BE-REV; may belong to a later batch) |
| UI-T-001 shell at 375/768/1280, menu sheet below 768 | `AppShell.test.tsx` (side menu 768/1280, sheet at 375, collapse, 404, retry, banner); e2e `shell is usable at 375px / 768px` | PASS |
| UI-T-002 lint rule rejects `#ff0000` / `px` literal | `design-system.test.ts` "rejects hex colour and px literals in a component className" | PASS |
| UI-T-003 toProblem / field errors | `problem.test.ts` (400 gstin field error, 403, body-less 500) | PASS |
| UI-002 no `fetch` outside `src/api` | `design-system.test.ts` "forbids fetch outside src/api" | PASS |
| Playwright smoke "shell loads" | `shell.spec.ts` "shell loads on desktop @smoke" (verifier added the `@smoke` tag) | PASS |
| Accessibility (axe, WCAG 2.2 A/AA) on shell states | new `e2e/a11y.spec.ts`: dashboard at 375/768/1280, mobile menu sheet open, 404 page | PASS, 0 violations |
| CI green | `.github/workflows/ci.yml` exists; not runnable here | PENDING (developer, on a pull request) |
| UI-T-004 | belongs to UI-003 (WB-1.1.2), out of this batch | n/a |

## 4. Live API and contract check
Stack: compose project `kalgeeverify` (own volume, separate from `kalgee-dev_kalgee-pg-data`), migration applied with the fix from F-1, `dotnet run` of `Kalgee.Api` on port 5000 with the run.json env. Stopped and removed afterwards (`down -v` on the `kalgeeverify` project only; ports 5000 and 5432 are free again; the developer's volume is untouched).
- `GET /health`: 200 `{"status":"healthy","checks":{"database":"healthy"},"serverTime":...}`.
- Unknown route: 404 `application/problem+json` with `code` and `traceId`.
- Headers: see F-2.
- OpenAPI `/openapi/v1.json` (3.0.4): only `GET /health`, operationId `getHealth`, responses 200 and 503 both `Health`; matches `docs/api-contract.yaml`. Regenerating `src/api/schema.ts` from the contract with `openapi-typescript` gives no difference from the committed file, so the admin client types equal the contract.
- Minor drift (G-2): generated `Health` lists `checks` and `serverTime` as required and `status` without the enum `healthy|unhealthy`; the contract requires only `status`. The generated document is stricter, so the client stays valid. The contract test compares property names, types and formats only, not `required` or `enum`.

## 5. Manual (USER-RUN) check: BE-T-020 / AC 1
Not run by the verifier. Do after F-1 is fixed:
1. Start Docker Desktop and wait until it reports running.
2. In a clean clone (or after `stop.cmd` and with ports 5432, 5000, 5173 free) double-click `start.cmd`. No `.env` is needed.
3. Within 2 minutes the console must print OK for the API (`http://localhost:5000/health`) and the admin panel (`http://localhost:5173/`), and the browser opens the admin shell with the Dashboard heading.
4. `smoke.cmd` should then print SMOKE PASS (`run/smoke-report.md`). Note: `run/run.json` has no `smoke` section, so smoke checks the two health URLs only; add `"smoke": {"dir": "apps/admin", "journey": "npx playwright test --grep @smoke"}` if the journey should run too.
5. `stop.cmd` and confirm both windows close. Record the result (date, time to ready) in this file.
Script logic check (done): dependency order db, API, admin; health URLs `http://localhost:5000/health` and `http://localhost:5173/` are correct and accepted when the status is below 500; timeout 120 s each (note: the two waits are sequential, so the total can exceed 2 minutes only if each is slow; first-run `dotnet restore` and `npm ci` time is not counted in the wait but is part of the user's 2 minutes on a fresh clone).

## 6. Coverage against targets
| Target (backend-scope.md) | Measured (unit + architecture + integration merged, line) | Status |
|---------------------------|----------------------------------------------------------|--------|
| `Kalgee.Application` 80% lines | 91.0% (81/89) | MET |
| `Kalgee.Domain` 80% lines | 68.2% (15/22) | **BELOW** (small assembly; 7 uncovered lines, mainly `Company` and the base entities) |
| 100% branch on Gstin, FefoAllocator, PermissionSet, TaxCalculator | classes not built yet | n/a |
| Info: Infrastructure 86.6%, Api 61.2%, Migrations 95.4% | no target | |

Admin (`ui-scope.md` has no numeric target): statements 89.7%, branches 91.6%, functions 87.8%, lines 91.4%. `App.tsx` 0% (bootstrap only).

## 7. Gaps and weak tests
- G-1: Domain line coverage 68% vs 80% target (add a unit test for `Company` and the audited base entity).
- G-2: contract test ignores `required` and `enum`; generated `Health.status` has no enum.
- G-3: tests do not carry `REQ-nnn AC-n` names and `docs/traceability.md` lists no test names; the table in section 3 can be copied in.
- G-4: SEC-002 (HSTS in Production, TLS to PostgreSQL) has no test in this batch; confirm whether it is deferred.
- G-5: Hallmark not installed; the stand-in only checks contrast.
- G-6: the paging and idempotency criteria are proven on test-only endpoints (`TestEndpoints.cs`); the batch file says real endpoints follow from Phase 2.

## 8. Verifier changes (test files only, no product code)
- Added `apps/admin/e2e/a11y.spec.ts`; added dev dependency `@axe-core/playwright` (`apps/admin/package.json` and `package-lock.json` changed; no product change needed).
- Tagged the desktop shell test `@smoke` in `apps/admin/e2e/shell.spec.ts`.
- Added `tests/Kalgee.IntegrationTests/Platform/SecurityHeadersTests.cs` (fails on F-2) and `tests/Kalgee.UnitTests/RunKit/RunKitManifestTests.cs` (one test passes, one fails on F-1).

## 9. Verdict: FAIL
Failing items: F-1 (start.cmd cannot reach the API: BE-006 / AC 1 / BE-T-020) and F-2 (Permissions-Policy header missing: SEC-010). Everything else in the batch passes. After the fix, the three new tests must pass and the manual start.cmd check in section 5 remains PENDING for the developer.
