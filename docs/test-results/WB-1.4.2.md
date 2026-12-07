# WB-1.4.2 test results: stock engine (lots, batches, ledger, FEFO, no negative stock, opening stock, adjustments with approval)

- Date: 2026-12-07 (runs from about 18:15 to 19:20). Changes uncommitted, after build and review. No app was started (no start.cmd, no live journeys).
- Verdict: **FAIL**. The "Done when" check passes in full, but the full backend regression run has 3 failures caused by this batch (section 5). All acceptance criteria are met by their named tests.

## 1. The "Done when" check
| Check | Result |
|---|---|
| `dotnet build Kalgee.sln -warnaserror --no-incremental` | PASS: 0 warnings, 0 errors |
| `dotnet format Kalgee.sln --verify-no-changes` | PASS: exit 0, no output |
| `dotnet test Kalgee.sln --filter "Batch=WB-1.4.2"` | PASS: 56 run (34 unit, 3 architecture, 19 integration), 0 failed, 0 skipped |
| BE-T-106 to 114, 157, 158, 159 each have a test in that run | PASS, see section 2 |
| BE-T-108 runs 25 iterations, BE-T-110 runs 200 postings | PASS: loops `for (i < 25)` and `for (i < 200)` in `StockEngineTests`, each round asserts the outcome; the 200-posting test also asserts more than 100 ledger rows were written |
| `FefoAllocator` 100 % branch coverage | PASS: coverlet (XPlat Code Coverage) on the unit run: `Kalgee.Domain.Stock.FefoAllocator` line-rate 1, branch-rate 1 |
| `--filter "Scenario=BE-T-148\|Scenario=BE-T-073\|Scenario=BE-T-074\|Scenario=BE-T-012"` | PASS: 17 run, all integration (BE-T-148 offboarding 1, BE-T-012 contract 1, BE-T-073 cross-tenant 6, BE-T-074 mobile readiness 9), 0 failed. Unit and architecture projects report "no match" (expected, they hold none of these scenarios) |
| Architecture tests (whole project) | PASS: 13 of 13 |
| `npm test -- --run` (apps/admin) | PASS: 48 files, 482 tests, 0 failed. UI-T-047, 048, 050, 079, 081, 082 in `src/features/stock/stock.test.tsx`; UI-T-049, 080 in `src/features/approvals/approvals.test.tsx`. Coverage 92.39 % statements, 85.91 % branches, 91.44 % functions, 94.87 % lines (no percentage target in the scope documents); `features/stock` 90.77 / 75.68 / 92.71 / 96.27, `features/approvals` 88.17 / 64.81 / 90.47 / 91.46 |
| `npm run e2e -- --grep @WB-1.4.2` | PASS: 5 of 5 (journey "opening stock and an adjustment with approval"; axe on stock on hand, stock detail, opening stock, adjustments and approvals at light/dark x 375/1280 px) |
| `npm run lint` (ESLint and token contrast) | PASS (30 contrast pairs, WCAG 2.2 AA) |
| `npm run typecheck` | PASS |
| `dotnet list Kalgee.sln package --vulnerable --include-transitive` | PASS: no vulnerable package in any project |
| `npm audit --omit=dev` (apps/admin) | PASS: 0 vulnerabilities |
| Semgrep | NOT RUN: not installed (`pip install semgrep`) |
| `run/secret-scan.ps1` | PASS: nothing found |

## 2. Backend scenarios in the Batch run (test class and method)
| Scenario | Test | Result |
|---|---|---|
| BE-T-106 | StockEngineTests.TheSchema_RefusesNegativeStock_AndAChangedLedgerRow (CHECK on batches and items, ledger update and delete refused) | PASS |
| BE-T-107 | FefoAllocatorTests (11 tests: earliest expiry first, spill to next, no expiry last, ties by received then id, blocked and empty skipped, pin, shortfall, exact quantity, order, invalid quantity) | PASS |
| BE-T-108 | StockEngineTests.TwoReductionsAtOnce_NeverMakeStockNegative (25 rounds) | PASS |
| BE-T-109 | StockEngineTests.PostingsOverTheSameItemsInOppositeOrder_BothComplete | PASS |
| BE-T-110 | StockEngineTests.RandomPostings_KeepTheLedgerInvariants (200 postings) | PASS |
| BE-T-111 | StockEngineTests.AShortIssue_NamesTheItem_AndAHeldLock_IsBusy (422 `insufficient-stock` with item, available, requested, unit; 409 `stock-busy` with Retry-After 1) | PASS |
| BE-T-112 | StockWorkflowTests.OpeningStock_IsOneLotInTheLedger_AndTheSameKeyPostsOnce | PASS |
| BE-T-113 | StockWorkflowTests (2 tests: above-value adjustment waits, needs a reason, fails at approval when stock is gone; an addition that can no longer be posted fails at approval) | PASS |
| BE-T-114 | StockWorkflowTests.TheQueries_ShowBatchesInFefoOrder_AndThePreviewMatchesTheAllocator | PASS |
| BE-T-157 | StockWorkflowTests.Approvals_AreDecidedOnce_ByTheCompanyAdmin | PASS |
| BE-T-158 | StockEngineTests (3 tests: a failed posting leaves nothing and a stale key is taken over; a stalled request whose key was taken over cannot post twice; a posting under a taken-over lease is refused and rolled back) | PASS |
| BE-T-159 | StockEngineTests.TheEngineRules_AreKeptOverTheApi; unit StockPostingTests (23 cases); architecture StockRulesTests (3 tests: quantity setters not public, called only by StockPostingService, the finder sees an outside call) | PASS |

Also in the Batch run: CompanySetupOffboardingTests (export and purge of the new tables) and MobileReadinessTests (list envelope; `Idempotency-Key` required on `postOpeningStock`, `createStockAdjustment`, `approveRequest`), all PASS.

## 3. Acceptance criteria
| AC | Named tests and what they assert | Result |
|---|---|---|
| #1 Batches expiring 10 Jan and 20 Jan, 5 units allocated: the 10 Jan batch is used first | BE-T-107 `TheEarliestExpiryGoesFirst` (holdings 20 Jan and 10 Jan given in that order, 5 requested: one line, 5 from the 10 Jan holding); BE-T-114 over the API (LATE 2027-01-20 x4 and EARLY 2027-01-10 x3 opened in that order; the item lists EARLY then LATE; allocation preview for 5 gives EARLY 3 then LATE 2, value 70; a pinned preview of 5 on LATE is insufficient with 4 available) | PASS |
| #2 3 units on hand, two requests for 2 at the same time: exactly one succeeds | BE-T-108 (two different users released by one gate, 25 rounds: status codes are exactly {201, 422}, the 422 is `insufficient-stock`, on hand is 1, the ledger balances; stock restored to 3 each round) | PASS |
| #3 Adjustment above the approval value: stock changes only after the Admin approves | BE-T-113 (staff reduce 60 x 200 = 12,000 above 5,000: 202 `pending-approval`, on hand stays 100; after approval of a fresh request on hand drops; approval that finds too little stock fails with 422 and the stored 422 is replayed); BE-T-157 (Company Admin posts directly; staff request waits, approve moves stock 140 to 80, decided once, reject leaves stock, Super Admin via 'login as' audited with the impersonation flag); UI-T-049 (inbox lists the request, the menu shows "2 pending", stock is 120 before and 20 after approve, one `Idempotency-Key` sent with the version) | PASS |

Other UI scenarios that ran and passed: UI-T-047, UI-T-048, UI-T-050, UI-T-079, UI-T-080, UI-T-081, UI-T-082.

## 4. Full regression runs
- Backend `dotnet test Kalgee.sln` (18:26 to 19:16): unit 359/359, architecture 13/13, integration 564 run, 560 passed, **4 failed**, 0 skipped.
  Rerun of only the failed classes (22 tests): 19 passed, **3 failed again** (items 1 and 2 of section 5). `AnnouncementTests.ManagingIsForTheSuperAdmin_AndDismissingForCompanyUsers` failed in the full run with an Npgsql "operation has timed out" (known intermittent infrastructure flake) and passed in the rerun.
- Admin e2e, whole suite (`npm run e2e`): PASS, 134 of 134.

## 5. Failures
1. **`PermissionTests.EveryEndpoint_DeclaresTheAuthorisationOfTheContract_AndRefusesAUserLackingExactlyThatAction` (BE-T-045), fails every time.** Message: `GET /v1/approvals: policies [CompanySetup] do not match x-auth company-admin.` The approvals routes use `RequireCompanySetup()` (`src/Kalgee.Api/Endpoints/StockEndpoints.cs` line 109), as SEC-BE-020 states after the CHG-101 correction, but the test's `CompanySetupRoutes` list (`tests/Kalgee.IntegrationTests/Access/PermissionTests.cs` line 23) does not hold `/v1/approvals`, `/v1/approvals/{approvalId}/approve` and `/v1/approvals/{approvalId}/reject`. Cause: the CHG-101 change was not carried into this test (or into the contract's `x-auth`). Fix for the builder: add the three routes to that list, or give the contract a distinct `x-auth` for them; then rerun BE-T-045.
2. **`DevSeedTests` (2 tests: `Run_CreatesTwoCompaniesWhoseAdminAndStaffCanSignIn_AndASecondRunAddsNothing`, `Run_WithoutDevelopmentOrAGoodPassword_WritesNothing(Development, short)`), fail every time.** The DevSeed host does not build: `Unable to resolve service for type 'Kalgee.Application.Common.Idempotency.IIdempotencyContext' while attempting to activate 'Kalgee.Application.Stock.OpeningStockService'` (also `AdjustmentService`, `ApprovalService`). `IIdempotencyContext` is registered only in `src/Kalgee.Api/Program.cs` line 48; `tools/DevSeed/DevSeedApp.cs` calls `AddInfrastructure` and builds with scope validation, so the demo-data seeder cannot run at all. Production defect of this batch (the three services are new). Fix for the builder: register an `IIdempotencyContext` for hosts without the HTTP filter (for example a no-op in Infrastructure, overridden by the API), or keep the stock services out of the DevSeed container.

## 6. Known and accepted for now (not failures)
- Shortcuts BE-053 (`OpeningStockService.cs`), BE-054 (`AdjustmentService.cs`: no approval notifications, contract decision pending), BE-055 (`StockItemNames.cs`, `StockQueryService.cs`), BE-005 (idempotency), BE-050 (labels).
- The contract text does not list the 422 `approval-failed` problem.
- Also marked in the code and recorded in `docs/CHANGELOG.md`, not in the accepted list above: shortcut(UI-046) the lot's supplier choice offers the first 100 active suppliers (`apps/admin/src/features/stock/api.ts`); shortcut(UI-047) in the test mock only, the new batch of a waiting addition is made at once with no stock (`apps/admin/src/test/stock-fixtures.ts`). The orchestrator may want to add them to the accepted list.
- SEC-BE-020 also lists BE-T-161 (wastage); it belongs to WB-1.4.3 and was not expected here.

## 7. Manual checks for the developer
Need a throwaway database (they change data; a sign-in with the local test account is only for a local instance): items 1 to 5. Start with `start.cmd`, then sign in as a Company Admin. Item 6 also needs a staff user with `stock:view` and `stock:edit`.
1. Opening stock (Stock, Opening stock): enter a batch for a finished good with quantity, price, manufacturing and expiry dates; and a lot for a raw material with a supplier; save; Stock on hand shows the quantities and the ledger shows one `opening` row each. Throwaway database.
2. FEFO (AC #1): for one product open two batches expiring 10 Jan and 20 Jan; on the stock detail the 10 Jan batch is listed first; the allocation preview for 5 takes the 10 Jan batch first. Throwaway database.
3. No negative stock: with 3 on hand, reduce by 4; the form shows the shortfall with the available quantity and nothing changes. (Two simultaneous requests are covered by BE-T-108; a manual race is not needed.) Throwaway database.
4. Adjustment with approval (AC #3): sign in as the staff user, reduce stock with a value above the approval value (default 5,000) and a reason; the adjustment shows "waiting for approval" and stock is unchanged; sign in as the Company Admin, the menu shows Approvals with the pending count; approve; stock changes. Repeat and reject; stock stays. Throwaway database.
5. Approval that can no longer be applied: create a waiting reduction, then as the Admin reduce the stock so too little is left, then approve the request; it is marked failed with the reason and stock is unchanged. Throwaway database.
6. Read-only look (no data change): stock on hand, stock detail and the approval inbox at 375 px and in dark theme; a staff user without the approval right does not see Approve or Reject.

## 8. Test-fix round 1 (orchestrator, 2026-12-07 19:05)
- Failure 1 (BE-T-045): the three approval routes added to `CompanySetupRoutes` in `tests/Kalgee.IntegrationTests/Access/PermissionTests.cs` (they are company-admin routes that a 'login as' token may use, TS-017 step 6, SEC-BE-020). Contract unchanged.
- Failure 2 (DevSeedTests): `tools/DevSeed/DevSeedApp.cs` registers a no-key `IIdempotencyContext` (outside a request there is no key, as the interface documents).
- Rerun: `PermissionTests` and `DevSeedTests` 27 of 27 PASS; `dotnet build -warnaserror` 0 errors; `dotnet format --verify-no-changes` clean. The Done-when results above are unaffected (test-list and seed-tool changes only).
- **Verdict after the fix round: PASS.** Not re-run: a second full backend run.
