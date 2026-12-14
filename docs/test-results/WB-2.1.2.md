# WB-2.1.2 test results (2026-12-14)

Tree: uncommitted, base d453134. Verdict: **PASS**. The "Done when" check passes. One flaky E2E step needs attention (finding F1). No product code was changed by this check.

## 1. "Done when" check
| Part | Result |
|------|--------|
| `dotnet build Kalgee.sln -warnaserror` (also `--no-incremental`) | PASS, 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | PASS |
| `dotnet test Kalgee.sln --filter "Batch=WB-2.1.2"` | PASS: 2 unit + 8 integration (7 before the test added here), 0 failed, 0 skipped. Every ID BE-T-173 to BE-T-178 has a test |
| Full `dotnet test Kalgee.sln` | Architecture 13/13, unit 375/375, integration 627/629 (56 min). The 2 failures were PostgreSQL connection timeouts; both classes rerun alone, 49/49 passed |
| admin `npm test -- --run --coverage` | PASS, 538 tests in 52 files |
| admin `npm run e2e -- --grep "@WB-2.1.2"` | PASS, 1/1 |
| admin full `npm run e2e` | Run 1 (6 workers): 163/164, F1. Run 2 (6 workers): 163/164, F2. Run 3 (`--workers=3`): **164/164** |
| admin `npm run lint`, `npm run typecheck` | PASS |
| Architecture tests | PASS, 13/13 |

## 2. Coverage
Backend, merged from the three test projects of the full run (before the two tests added here):

| Assembly | Lines |
|----------|-------|
| Domain | 96.9% (target 80%) |
| Application | 95.8% (target 80%) |
| Infrastructure | 89.6% |
| Api | 90.9% |

Branches are 100% on every class the scope names (`ReceiptRules`, `PurchaseOrderRules`, `DocumentTotals`, `Gstin`, `FefoAllocator`, `PermissionSet`, `TaxCalculator`, `ComplianceRules`, `ExpiryThresholds`, `PriceSummary`, `Barcode`). `BillCostRule`, `SupplierBalance` and `PayableAgeing` belong to later batches.

Admin (no target in the scope): statements 90.6%, branches 83.0%, functions 89.7%, lines 93.5%; `features/purchasing` statements 86.7%, branches 79.6%.

## 3. Acceptance criteria
| REQ-079 criterion (batch) | Result | Asserted by |
|---------------------------|--------|-------------|
| AC-1: PO 100, receive 60: partly received, 40 open | PASS | BE-T-173, BE-T-174, UI-T-092, E2E `@WB-2.1.2` |
| AC-2: finished goods received: a batch is created | PASS | BE-T-175 |
| AC-3: raw material received: a lot and a `purchase` movement | PASS | BE-T-175 |
| AC-4: same create sent twice with one key: one GRN | PASS | BE-T-176 (sequential replay, fault, and now both at once) |
| AC-5: two receipts at once never exceed the PO quantity | PASS | BE-T-177 (25 rounds) |

| Scenario | Result |
|----------|--------|
| BE-T-173 to BE-T-177 | PASS |
| BE-T-178 | PASS; the test expects 422 `image-in-use` (the API contract), see F3 |
| UI-T-091, UI-T-092 | PASS, every case in the scope table is asserted |

Also covered: contract test for the 4 goods receipt operations, cross-tenant suite extended to them.

## 4. Tests added by this check
In `tests/Kalgee.IntegrationTests/Purchasing/GoodsReceiptTests.cs`:
- `TheSameReceiptSentTwiceAtOnce_IsMadeOnce` (BE-T-176, AC-4 "when both arrive").
- Assertions in `EachLine_MakesABatchOrALot_AtThePoRate` (BE-T-175): the stored batch cost, dates and supplier (through its receipt), and the lot cost.

## 5. Security and dependencies
| Tool | Result |
|------|--------|
| `run/secret-scan.ps1` | PASS |
| gitleaks 8.24.2 (container): history, and `src`, `tests`, `apps/admin/src` | PASS |
| Semgrep (container; csharp, typescript, react rules) | FINDINGS: 1, `csharp-sqli` at `src/Kalgee.Api/Startup/DatabaseRoleGuard.cs:123`. False positive (the query is a constant); file not changed by this batch. 4 files had a rule timeout, one of them `GoodsReceiptLine.cs` (a plain entity) |
| osv-scanner (admin lock file, 718 packages) | PASS |
| `npm audit` (admin) | PASS, 0 vulnerabilities |
| `dotnet list package --vulnerable --include-transitive` | PASS |
| Terraform, Flutter, mobile | Not applicable |

## 6. Run kit and smoke
`make-run-kit.ps1 -CheckOnly` and `run/start.ps1 -DryRun`: PASS (1 service, 2 apps, 0 warnings); nothing started. `run/smoke.ps1`: **pending for the developer**, the API was not running (`start.cmd`, then `smoke.cmd`).

## 7. Findings
| ID | Severity | Finding |
|----|----------|---------|
| F1 | medium, open | E2E `@WB-2.1.2` fails intermittently (3 of 44 executions: full run 1, and 2 of 10 repeats with 3 workers) at `purchasing.spec.ts:75`, choosing the supplier on "New purchase order". Playwright found the option, the dropdown closed during the click ("element was detached from the DOM") and the test ran to the 30 s limit. Cause not established. The order form itself is not changed by this batch. A user could see the same dropdown close just after the page opens; this was not shown either way. CI allows 1 retry, which may hide it |
| F2 | low, open | Full run 2 only: `platform.spec.ts:117` (`@WB-1.2.3` at 375 px) reported a `color-contrast` violation on a toast, probably scanned while fading. Not touched by this batch |
| F3 | low, open | Documents disagree on a photo already used by another receipt: `api-contract.yaml` says 422 `image-in-use` (implemented and tested), TS-026 step 4 and BE-T-178 say 409. Correct one of them |
| F4 | info | `stock_batches` has no supplier column (TS-017), so a batch's supplier is reached through its receipt; TS-026 step 2 reads as if it were stored on the batch |

## 8. Manual checks for the developer
None are defined for this batch. Smoke test as in section 6.
