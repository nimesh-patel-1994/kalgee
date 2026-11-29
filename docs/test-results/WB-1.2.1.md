# Test results: WB-1.2.1 (database least privilege, plans and subscription lifecycle)

Date: 2026-11-29, about 17:17 to 17:52. Independent verification by the tester of the uncommitted work on commit 073641b (BE-064 CHG-031, BE-021 to BE-023 CHG-032, UI-020, UI-021 CHG-033). **Verdict: PASS.** No product code or status tag was changed. One test was added (section 4). A code review of `apps/admin` ran in parallel and is not part of this report.

## 1. "Done when" check
| Command | Result |
|---------|--------|
| `dotnet test Kalgee.sln --filter "Batch=WB-1.2.1"` | PASS: unit 40, integration 75, 0 failed, 0 skipped (architecture: no test has the trait). Re-run after the added test: unit 40, integration 76, 0 failed, 0 skipped |
| `npm test -- --run --maxWorkers=3` (`apps/admin`) | PASS 259/259 in 25 files |
| `npm run e2e -- --grep @WB-1.2.1 --workers=3` | PASS 5/5 |

Tests per scenario (`--list-tests` with `Scenario=...`, before the added test):

| Scenario | Unit | Integration |
|----------|------|-------------|
| BE-T-076 | 0 | 9 |
| BE-T-077 | 1 | 11 |
| BE-T-078 | 0 | 1 |
| BE-T-123 | 0 | 25 |
| BE-T-124 | 0 | 16 |
| BE-T-125 | 35 | 0 |
| BE-T-126 | 4 | 13 |

`--maxWorkers=3` and `--workers=3` were added because of low free memory.

## 2. Regression
| Check | Result |
|-------|--------|
| `dotnet build Kalgee.sln -warnaserror` | PASS, 0 warnings (repeated after the added test) |
| `dotnet test Kalgee.sln` with coverage collector (before the added test) | PASS 510: unit 164, architecture 8, integration 338, 0 failed, 0 skipped. Includes the contract, migration and cross-tenant suites. Not repeated in full after the added test |
| `dotnet format Kalgee.sln --verify-no-changes` | PASS (repeated after the added test) |
| admin `npm run lint`, `npm run typecheck`, `npm run build` | PASS |
| admin `npm test -- --run --coverage --maxWorkers=3` | PASS 259/259 |
| admin `npm run e2e -- --workers=3` (mocked API, Chromium) | PASS 47/47 |
| `src/api/schema.ts` regenerated into a scratch file | identical (line endings ignored) |
| oasdiff v1.11.7 (digest as in CI, `--network none`) `breaking --fail-on ERR` | PASS; the contract is identical to the approved one |
| `apps/storefront` | no change, not run |

### Coverage
| Target | Measured | Status |
|--------|----------|--------|
| `Kalgee.Application` 80% lines | 97.2% (2839/2922), three test projects merged | MET |
| `Kalgee.Domain` 80% lines | 96.4% (955/991) | MET |
| `Gstin`, `PermissionSet` 100% branches | no partially covered branch line in the best single run | MET |
| `FefoAllocator`, `TaxCalculator` | not built yet | n/a |
| `Kalgee.Api`, `Kalgee.Infrastructure` | 67.3%, 79.0% lines | no target |
| Admin app | lines 96.87%, statements 95.56%, branches 91.17%, functions 94.51% | reported |
| `features/subscriptions` | lines 95.03%, branches 93.92% | reported |

## 3. Acceptance criteria and scenarios
| Criterion | Result | Named evidence |
|-----------|--------|----------------|
| WB-1.2.1 #1 = REQ-009 AC-1: monthly plan ending today, 3 grace days, job on day 4: Suspended, users cannot sign in | PASS (fake clock) | `BE-T-078` `ExpiryJobTests.MonthlyPlanEndingToday_WithThreeGraceDays_SuspendsTheCompanyOnDayFour` (sign-in 403 `company-suspended`, open session revoked); `BE-T-125`, `BE-T-126`; `JobSchedulerTests.Start_RunsTheExpiryJobAsTheApplicationRole` |
| WB-1.2.1 #2 = REQ-009 AC-2: upgrade mid-cycle: new limits at once, change in history | PASS | `BE-T-077` `SubscriptionTests.Upgrade_MidCycle_AppliesTheNewTermsAtOnceAndKeepsTheDates`, `SubscriptionApiTests.Upgrade_MidCycle_AppliesTheNewLimitsAtOnceAndIsInTheHistory`; `UI-T-022`; `@WB-1.2.1` journey; live journey (section 5) |
| WB-1.2.1 #3 (SEC-BE-009): the API's database user cannot create a table or update or delete an audit row | PASS | `BE-T-123` `DatabaseRoleTests.ApplicationRole_SchemaAndHistoryChanges_AreRefusedByTheDatabase`; `BE-T-124` `DatabaseRoleGuardTests.Start_WithTheOwnerConnection_RefusesWithAClearMessage`; throwaway stack (section 5) |
| REQ-008 AC-1: weekly, monthly and yearly cycles, each with price, trial days and limits | PASS | `BE-T-076` `PlanTests.Create_WithThreeCycles_KeepsPriceTrialAndLimitsOfEach`; `UI-T-021` (valid payload, missing price); `@WB-1.2.1` journey |
| REQ-008 AC-2: eCommerce settings and storefront API unavailable on an Inventory-only plan | NOT RUN (not built in this batch) | Only the plan rule is covered: `Ecommerce_OnAnInventoryPlan_IsRefused`, `UI-T-021` eCommerce disabled. Module gating is BE-024 (WB-1.2.2); the storefront is later |
| REQ-009 AC-3: reminder three days before expiry | NOT RUN (WB-1.2.2) | - |
| REQ-NFR-005 AC-1: price change shows old and new price, user and time, no edit control | PARTIAL | Recording of plan price changes: `PlanTests.Update_OfAPrice_IsInTheAuditTrailWithOldAndNewValueAndActor` (added). No edit control: `UI-T-014` (WB-1.1.3). A screen showing platform (plan) audit entries is WB-1.2.4 |

UI scenarios: `UI-T-021` in `plans.test.tsx` and `UI-T-022` in `subscription.test.tsx`, all pass. Accessibility: `@WB-1.2.1 axe` tests at 375 and 1280 px for the plan list, form, archive confirmation, subscription panel, dialogs and history, no violation.

SEC-BE-009 is only partly covered by this batch: the `stock_movements` grants and non-negative stock constraints come with the stock tables, and `DELETE` on `audit_log` by the purge role is still blocked by the trigger (CHG-031 m-3, due in BE-067, WB-1.2.3). `BE-T-053` and `BE-T-066` ran in the full suite; `BE-T-106` is not built yet.

## 4. Test added by the tester
`tests/Kalgee.IntegrationTests/Subscriptions/PlanTests.cs`: `Update_OfAPrice_IsInTheAuditTrailWithOldAndNewValueAndActor`. It inherits the class traits, so the batch filter now runs 76 integration tests.

## 5. BE-064 on a throwaway stack
Own compose project `kalgee-wb121-check` (PostgreSQL 55521, Mailpit 51521 and 58521, own env file), API 5000 and admin 5173 (both free before). Removed with `down -v`; `kalgee-dev` was not touched.

| Step | Result |
|------|--------|
| `make-run-kit.ps1 -CheckOnly` | PASS: 1 service, 2 apps, 0 warnings, browser chrome |
| `run/start.ps1 -DryRun` | PASS: API and admin listed; nothing started |
| Old volume: migrations of 073641b applied as owner, 073641b API run, Super Admin seeded, one company created | PASS |
| New `run.json` steps on that volume: `db-roles`, `dotnet ef database update` as owner, API as `kalgee_app` | PASS: `LeastPrivilege` and `Subscriptions` applied, company kept, `kalgee_app` and `kalgee_purge` without server rights |
| `run/smoke.ps1` with the throwaway account | First run FAIL because it was started while the API was still building; second run PASS (both health URLs, sign-in journey 1/1) |
| `run/smoke-report.md` | restored, same hash as before |
| API started with the owner connection (port 5055) | refused to start, message names the role and the reasons; never listened |
| `psql` as `kalgee_app`: create table; update, delete, truncate `audit_log` | all four "permission denied"; select works |
| Live journey in Chrome, real UI and API (temporary script, not in the repository): create two plans, assign, upgrade, renew, reload, axe on two screens | PASS: 3 actions answered 200, limits 2 to 25, end date 28 Dec 2026 to 28 Jan 2027, 3 history rows. Only 4xx: `POST /v1/auth/refresh` 401 (before sign-in) |
| API log of the run | no 5xx, no error or fatal entry, database and sign-in passwords not found |
| Expiry job on the real stack | ran at start with 0 due; suspension itself verified only with the fake clock |

## 6. Security scans (ship-checks)
Scans ran on a copy of tracked and new files, without `.env` or local notes.

| Tool | Result |
|------|--------|
| `dotnet list package --vulnerable --include-transitive` | PASS, 9 projects |
| `npm audit --omit=dev` (admin) | PASS, 0 |
| `npm audit` (admin, with dev) | FINDINGS: 10 moderate; `--audit-level=high` passes. No package file changed |
| osv-scanner (admin lock file) | FINDINGS: 1 medium, GHSA-g3hv-75wg-m249 `minimatch` (development only, accepted earlier). NuGet not scanned with it (no lock files) |
| Semgrep (default, csharp, typescript, react, secrets, owasp-top-ten; metrics off), 556 files | FINDINGS: 1 `csharp-sqli` (tool severity ERROR) at `DatabaseRoleGuard.cs:123`; assessed false positive, the command text is the constant `RoleQuery`. Partial parsing of `Program.cs`, `CompanyService.cs`, `ModuleCatalogue.cs` |
| gitleaks v8.24.2, current files and 11 commits | PASS, no leaks |
| `run/secret-scan.ps1` | PASS (repeated after this report was written) |

## 7. Not verified
- GitHub CI, including the new "Database roles and migrations on a new database" step (needs a push).
- `start.cmd` itself and the developer's own database volume, `.env` and user secrets.
- Edge and Firefox; the existing live journeys in `e2e-live` (sign-in, access, companies, milestone) against this code. There is no committed live journey for subscriptions.
- A live day-4 suspension on a real clock.
- Terraform, mobile and Flutter checks: no such layer in this batch.
- Open developer decisions from CHG-032: a future `startDate` is accepted (m3); a company suspended by its subscription cannot also be suspended manually (m4).

## 8. Manual items for the developer
1. Run `stop.cmd`, then `start.cmd` on the existing database: the API window must show the roles step, the two new migrations and a normal start.
2. If `.env` or user secrets set a database connection, `ConnectionStrings__Default` must name `kalgee_app`, and the three database passwords stay equal for `start.cmd` (see `.env.example`).
3. Run `smoke.cmd` with `SMOKE_EMAIL` and `SMOKE_PASSWORD`.
4. In the admin panel: create a plan, assign it to a test company, upgrade and renew.
5. Decide m3 and m4 (CHG-032).

No `MOB-M-*` check belongs to this batch; `BE-M-001` belongs to WB-1.2.3.
