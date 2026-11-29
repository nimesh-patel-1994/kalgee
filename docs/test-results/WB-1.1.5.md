# Test results: WB-1.1.5 (integration and milestone demo)

Date: 2026-11-29. Independent verification by the tester on the uncommitted work on top of commit 36ee34b. **Verdict: PASS WITH OPEN ITEMS.** No product code, status tag or test was changed (two temporary mutations were reverted, section 6).

## 1. Acceptance criteria
| # | Criterion | Result | Evidence (named tests) |
|---|-----------|--------|------------------------|
| 1 | Every step of `docs/demo/MS-1.1.md` works without manual fixes | PASS (substituted setup, section 4) | Scripted walk of steps 1-28, spare GSTINs and the four DevSeed sign-ins in real Chrome, all ok, no 5xx; live `J-5` (`milestone.live.spec.ts`); mocked `J-5` (`e2e/milestone.spec.ts`) |
| 2 | Company A token with any company B id gets 404 or 403 | PASS (two documented non-404 forms, section 5) | `BE-T-073` `CrossTenantSuite` (6 tests, in the integration run); live `tenant isolation: company B cannot read or change anything of company A, and the reverse (SEC-BE-006)`; spot check; mutation check |
| 3 | Mobile-readiness check passes for every endpoint built so far | PASS | `BE-T-074` `MobileReadinessTests` (in the integration run) |

Batch tests: milestone journey PASS, cross-tenant suite PASS, smoke PASS.

## 2. Runs by the tester
| Check | Result |
|-------|--------|
| admin vitest with coverage | PASS 219/219 in 23 files |
| Playwright, mocked API (`npm run e2e`, builds the app), includes `UI-T-020` axe | PASS 41/41 |
| `dotnet test` with coverage collector | PASS 388: unit 124, architecture 8, integration 256 |
| `dotnet build -warnaserror` after the mutations were reverted | PASS, 0 warnings |
| Live, Chrome: sign-in and session journeys `@journey` | PASS 7/7 |
| Live, Chrome: access, companies, milestone | PASS 17/17 |
| Live, Chrome: `@lockout` (run last) | PASS 1/1 |
| API log of the live runs | no 5xx; no error-level entry in the first stack; test password not found |
| `run/secret-scan.ps1` (before this report was written) | PASS, nothing found |
| `make-run-kit.ps1 -CheckOnly` | PASS: 1 service, 2 apps, 0 warnings, health URLs present |
| `run/start.ps1 -DryRun`, `run/smoke.ps1 -DryRun` | PASS: both apps and the smoke journey listed; nothing started |

## 3. Coverage
| Target | Measured | Status |
|--------|----------|--------|
| `Kalgee.Application` 80% lines | 96.8% (2380/2458), three test projects merged | MET |
| `Kalgee.Domain` 80% lines | 98.1% (634/646) | MET |
| `Gstin`, `PermissionSet` 100% branches | every branch line fully covered in at least one test project | MET |
| `FefoAllocator`, `TaxCalculator` | not built yet | n/a |
| Admin app | lines 97.26%, statements 95.8%, branches 90.35%, functions 94.88% | reported |

## 4. Live stack, smoke, DevSeed, demo script
Own compose project `kalgeewb115t` (PostgreSQL 55432, Mailpit 51025/58025), API 5155, admin 5183, environment variables and generated throwaway passwords. Removed with `down -v`; the `kalgee-dev-*` containers and ports 5000, 5173, 5432 were not used.

| Check | Result |
|-------|--------|
| Smoke with credentials | PASS 1/1 |
| Smoke without credentials | skipped with the SKIPPED message, exit 0 |
| `SMOKE_BASE` remote, `localhost.<domain>` and `localhost@<domain>` | all three refused before any test |
| Wrong password | FAILS with status 401; the next run is refused for 15 minutes; passes again after the marker file is deleted |
| Password in smoke and journey output | not found |
| DevSeed: `Production`, environment unset, remote database host | refused, exit 1, row counts unchanged |
| DevSeed on the migrated database | two companies created; second run: "already there" |
| Demo staff account | permissions are view staff and view roles, as the script says |
| Demo GSTINs | `...Z5` refused with the quoted message; the `...Z8` and both spare numbers accepted |

Demo script against the scripts: ports 5173 and 8025, the DevSeed connection settings, `smoke.cmd` variables and the 15-minute rule match `run/run.json`, `run/smoke.ps1`, the smoke spec and `docker-compose.dev.yml`; the API project has a `UserSecretsId`.

The walk used the builder's `walk.mjs` (read by the tester first; it follows the script's labels and expected texts) on a fresh database. It gives each sign-in its own client address, so the sign-in rate limit was not exercised.

**Not performed from the demo script:** `dotnet user-secrets` (step 1.2), double-click `start.cmd`, `smoke.cmd` and `stop.cmd`, and the PowerShell blocks as typed. These remain for the developer.

## 5. Cross-tenant spot check on the running API
DevSeed company A (Admin and staff tokens) against ids of company B: roles, staff, admin user, session, platform company and admin-role routes, and a staff create with B's role id. Every request on an existing route answered 403 or 404; B's file answered 404 for A and 200 for B. B's session stayed valid; A's lists showed none of B's ids.

As designed and asserted by the suite, but not literally "404 or 403":
- List filters with a B id (`roleId`, `entityId`, `actorUserId`) answer 200 with 0 rows.
- `PATCH /v1/me` with B's file id answers 400 (field error, same as an unknown id).

## 6. Mutation check
| Mutation (reverted; file identical to the saved copy, `git status` unchanged) | `CrossTenantSuite` |
|----------|------------------|
| Global query filter of `StoredFile` opened to every company file | 6/6 passed. Expected on the download route: `FileService.OpenAsync` ignores that filter and has its own company predicate. This mutation does not show whether another path depends on the global filter |
| Company predicate in `FileService.OpenAsync` removed | FAILED: `GET /v1/files/{fileId}` answered 200 for both company A callers |

## 7. Security scans (ship-checks)
| Tool | Result |
|------|--------|
| `dotnet list package --vulnerable --include-transitive` | PASS, all 9 projects |
| `npm audit` (admin), production dependencies | PASS, 0 |
| `npm audit` (admin), including dev dependencies | FINDINGS: 10 moderate (includes `minimatch`); none high or critical, so the CI gate passes |
| `run/secret-scan.ps1` | PASS |
| Hallmark source lint (`sloplint.mjs apps/admin/src apps/admin/index.html --scope app`) | PASS: 0 FAIL, 0 WARN, 6 waived |
| Semgrep | NOT RUN (not installed): `pipx install semgrep`, then `semgrep scan --config auto` |
| osv-scanner | NOT RUN (not installed): `winget install Google.OSVScanner`, then `osv-scanner scan source -r .` |
| gitleaks | NOT RUN locally (runs in CI): `docker run --rm -v "$PWD:/repo" ghcr.io/gitleaks/gitleaks:v8.24.2 detect --source /repo --redact` |

## 8. Backward compatibility (`BE-T-075`)
Image `tufin/oasdiff:v1.11.7` exists and was pulled. With the CI arguments and `--network none`: exit 0, no breaking change. Negative control (path `/v1/roles` renamed in a scratch copy): 2 errors, exit 1. `api-contract.approved.yaml` equals the contract of commit 043b821; the current contract differs from it only by added 403, 404 and 422 responses. The GitHub job itself has not run.

## 9. Open items
1. **BUG-002** (open): the `@idle` live journey fails because the refresh cookie is not expired after the inactivity sign-out. Not re-run by the tester (builder's result; test unchanged by this verification). The session is recorded as revoked in `docs/bugs.md`. `REQ-003 AC-2` therefore has no passing live run in this batch.
2. **BUG-003** (open): sticky table header (DES-040) does not stick.
3. `docs/traceability.md`: the rows REQ-NFR-001, REQ-NFR-004 and REQ-NFR-009 name no tests (`BE-T-073` to `BE-T-075`, `UI-T-020`, `J-5`); the orchestrator should fill them at close-out.
4. 10 moderate npm advisories in dev dependencies.
5. One headless Chrome renderer process started 07:43 with a profile in the session scratchpad (before this verification) is still running; it was left alone.

## 10. Not run
Edge and Firefox live journeys, `@idle`, 30-minute login-as expiry, Hallmark render tier (no tester evidence), `start.cmd`, `smoke.cmd` and a real `run/smoke.ps1` run (it targets ports 5000 and 5173), `dotnet format` and admin lint and typecheck (run by the orchestrator after the last code change), GitHub CI, device, Flutter and Terraform checks (no such layer in this batch).

The smoke test on the developer's app is pending: `start.cmd`, then `smoke.cmd` with `SMOKE_EMAIL` and `SMOKE_PASSWORD`.

## Orchestrator note: review (added at close-out)
Code review round 1 (static, uncommitted changes on 36ee34b): **PASS**, no blocking finding. Major, not blocking: the log filter hid the detail of an unexpected database failure (fixed before this test run) and the `@idle` journey (BUG-002, open). Fixed with it: pinned exemption list, `SMOKE_BASE` limited to localhost, mock reactivate. Not fixed: the toolkit's `run/smoke.ps1` reports PASS when the sign-in is skipped; the sticky header (BUG-003); the contract does not say that login-as logout keeps the cookie; the oasdiff image is pinned by tag, not digest. The leftover renderer process named in the tester's report was stopped.

## Open-point fixes (independent check)
Run 2026-11-29, about 09:55 to 10:10, uncommitted changes. Targeted tests only. .NET ran in the separate source copy (identical `src/` and `tests/` before and after); admin tests ran in `apps/admin`. Every mutation was reverted; the `git diff` and `git status` hashes of the project equal those taken before the first mutation. No status tag changed. This section supersedes "open" for BUG-002 and BUG-003 in sections 9 and 10 only as far as stated here.

| Bug | Named tests | With the fix | Mutation and result | Verdict |
|---|---|---|---|---|
| BUG-002 | `BUG002_*` in `SessionTests.cs` | 6 of 6 pass | Middleware not registered: 3 fail. Cookie expired on any refresh or logout 401: 2 fail | PASS |
| BUG-003 | `DES-040 / BUG-003` in `e2e/companies.spec.ts` (mocked API, Chromium) | 1 of 1 passes | Sticky classes removed from the header: fails (header not in viewport). Committed (36ee34b) `data-table.tsx` put back: **passes** | PASS, with finding 1 |
| BUG-004 | `UI-T-014` in `HistoryButton.test.tsx` | 3 of 3 pass | `sessionId` not hidden: fails. Times not formatted: fails. `At` suffix rule removed: fails. Invalid-date guard removed: 2 fail | PASS, with finding 3 |

Findings (none blocks the verdicts):
1. BUG-003: the test also passes with the committed table component, whose header cells were already `sticky top-0`. So the test guards the header staying in view while the table scrolls, but does not show a difference from commit 36ee34b, and the wording in `docs/bugs.md` ("behaved this way before WB-1.1.5") is not confirmed by it. The reported symptom (header leaving with a page scroll) is not covered: the fix pins the header to the table's scroll container, not to the page. The test's `toBeInViewport` check would also not notice a header hidden under the app's top bar.
2. Missing test cases. BUG-002: only the idle case is tested; removing the `RevokedAt` and `RefreshExpiresAt` conditions from `IsEndedSessionTokenAsync` leaves all 6 tests green (revoked session and expired refresh token untested). The "lookup fails, 401 kept" path is untested. BUG-003: no test for the keyboard scroll padding (`scroll-pt-12`). The `@idle` live journey was not run, so `REQ-003 AC-2` still has no passing live run recorded here.
3. BUG-004: session ids and server times are fixed. From code reading (not run), user history can still show other raw internal ids: `User.CompanyId`, `AdminRoleId` and `PhotoFileId` are audited and the drawer only translates company role ids to names. The test has no `BUG-004` name of its own (comments inside `UI-T-014`).
4. Bookkeeping for the orchestrator: BUG-004 is not yet in `docs/bugs.md`.

Not run: full suites, coverage, lint, live journeys, Edge and Firefox.

## Orchestrator note: open points (2026-11-29 10:14)
| Check | Result |
|-------|--------|
| Browser walk of the demo, steps 1-27, separate test copy, fresh database | PASS; found BUG-004 |
| Phone width 375 px, company list | PASS, no sideways page scroll |
| 30-minute login-as token, real time | PASS: 200 at 03:59Z, 401 after expiry 04:07:56Z |
| Live Chrome and Edge: access, companies, milestone / sign-in / lockout | PASS 17/17, 7/7, 1/1 in each; no 5xx |
| Live Chrome `@idle` | PASS 1/1 (failed before the BUG-002 fix) |
| Smoke sign-in on the developer's running app | PASS 1/1; without credentials it now fails as intended |
| Server tests, from a clean rebuild | 395: 394 passed in the full run, 1 lost its database connection and passed on re-run |
| Admin lint, typecheck, vitest, mocked Playwright | PASS, 219 and 42 |

The tester's temporary changes left a stale build in the separate .NET copy; the clean rebuild removed it. Not run: Firefox, Semgrep, osv-scanner, gitleaks (need downloads), GitHub CI (needs a push).

## Orchestrator note: scanners and Firefox (2026-11-29 10:48)
Downloaded with the developer's OK, stored on D: (Playwright browser in `D:\dev\playwright-browsers`, images in Docker's data folder). Run on copies without local notes or build output.

| Check | Result |
|-------|--------|
| gitleaks v8.24.2, 7 commits and the current files | PASS, no leaks |
| Semgrep (packs default, csharp, typescript, react, secrets, owasp-top-ten; metrics off), 669 files | No finding in product code. 15 warnings, all in the bundled `.claude/skills/hallmark` design tool. 6 parse or timeout notes, among them one line each of `Program.cs` and `CompanyService.cs` that it could not read; 10 files skipped by its ignore rules |
| osv-scanner, npm and NuGet (lock files made in the copy) | 1 medium: GHSA-g3hv-75wg-m249 (CVSS 6.9), `minimatch` 10.2.6, development tooling only (denial of service by a crafted file pattern). No NuGet finding. Not changed: the fix is a new major version under two tool packages; accepted until they move |
| Firefox, mocked Playwright | 40 of 42; 2 stop with "Page crashed" inside the accessibility scan (axe). The journey of one of them passes 3 of 3 with the scan off; the other test is only the scan |
| Firefox, live journeys with the axe scan switched off in the copy | PASS: access, companies, milestone 17/17, sign-in 7/7, lockout 1/1; no 5xx |
| Firefox, live journeys with the scan on | sign-in 7/7 and lockout 1/1 pass; access, companies, milestone stop on the same page crash |

Not covered: the accessibility scan on some screens in Firefox (it passes in Chromium). The cause of the crash is not established. GitHub CI still needs a push.
