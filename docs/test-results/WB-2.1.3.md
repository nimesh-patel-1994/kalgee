# WB-2.1.3 test results (2026-12-14)

Tree: uncommitted (with WB-2.1.2), base d453134. Verdict: **PASS**. The "Done when" check passes. No product code was changed by this check.

## 1. "Done when" check
| Part | Result |
|------|--------|
| `dotnet build Kalgee.sln -warnaserror` | PASS, 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | PASS |
| `dotnet test Kalgee.sln --filter "Batch=WB-2.1.3"` | PASS: 5 unit + 9 integration (8 before the test added here), 0 failed, 0 skipped. Every ID BE-T-179 to BE-T-185 has a test |
| Full `dotnet test Kalgee.sln` | Architecture 13/13, unit 380/380, integration 632/638 (1 h 2 min). The 6 failures were timeouts (finding F1); the 4 classes rerun alone, 63/63 passed. The full run was made before the test added here |
| admin `npm test -- --run --coverage` | PASS, 552 tests in 53 files; `bills.test.tsx` rerun after the assertion added here, 14/14 |
| admin `npm run e2e -- --grep "@WB-2.1.3" --repeat-each=5` | PASS, 5/5 |
| admin full `npm run e2e -- --workers=3` | PASS, 165/165 |
| admin `npm run lint`, `npm run typecheck` | PASS |
| Architecture tests | PASS, 13/13 |

## 2. Coverage
Backend, merged from the three test projects of the full run (before the test added here):

| Assembly | Lines | Branches |
|----------|-------|----------|
| Domain | 97.0% (target 80%) | 90.1% |
| Application | 95.9% (target 80%) | 85.8% |
| Infrastructure | 89.4% | 80.3% |
| Api | 91.1% | 63.2% |

Lines and branches are 100% on the classes the scope names that exist so far (`BillCostRule`, `ReceiptRules`, `PurchaseOrderRules`, `DocumentTotals`, `Gstin`, `FefoAllocator`, `PermissionSet`, `TaxCalculator`, `ComplianceRules`, `ExpiryThresholds`, `PriceSummary`, `Barcode`) and on `BillTotals`. `SupplierBalance` and `PayableAgeing` belong to WB-2.1.4.

Admin (no target in the scope): statements 90.6%, branches 82.9%, functions 89.8%, lines 93.6%.

## 3. Acceptance criteria (REQ-039, batch WB-2.1.3)
| Criterion | Result | Asserted by |
|-----------|--------|-------------|
| AC-1: 100 kg raw material billed without a GRN: new lot of 100 kg at the bill rate, `purchase` movement | PASS | BE-T-180 |
| AC-2: bill on a GRN: stock unchanged, billed quantity recorded | PASS | BE-T-181, E2E `@WB-2.1.3` (form and note) |
| AC-3: supplier in another state: IGST per line as input tax | PASS | BE-T-182, BE-T-179, UI-T-093 |
| AC-4: product tax rate changes later: the bill keeps its rate | PASS | BE-T-183, UI-T-094 |
| AC-5: same supplier bill number twice: the second is refused | PASS | BE-T-184 (also in another case and two at once), UI-T-093 |

| Scenario | Result |
|----------|--------|
| BE-T-179 to BE-T-182, BE-T-184, BE-T-185 | PASS |
| BE-T-183 | PASS for reading the bill; the "PDF the bill" part cannot run yet (F2) |
| UI-T-093, UI-T-094 | PASS, every case in the scope table is asserted |

Also covered: contract test for the 5 purchase bill operations, cross-tenant suite extended to them, axe and sideways-scroll check on each screen of the journey.

## 4. Tests added by this check
- `AnInactiveSupplier_IsBilledOnlyForGoodsAlreadyReceived` in `tests/Kalgee.IntegrationTests/Purchasing/PurchaseBillTests.cs` (BE-T-181, TS-027 step 1; no test covered it).
- In `apps/admin/src/features/purchasing/bills.test.tsx`: the image preview's object URL is revoked on leaving the view (SEC-UI-010).

## 5. Security and dependencies
| Tool | Result |
|------|--------|
| `run/secret-scan.ps1` | PASS |
| gitleaks 8.24.2 (container): history (33 commits), and `src`, `tests`, `apps/admin/src`, `apps/admin/e2e`, `docs` | PASS |
| Semgrep (container; csharp, typescript, react rules), tracked files | FINDINGS: 1, `csharp-sqli` at `src/Kalgee.Api/Startup/DatabaseRoleGuard.cs:123`. False positive (constant query); file not changed by this batch. 5 admin files had a rule timeout |
| Semgrep, the 65 new or changed `src` and `apps/admin/src` code files (migrations left out) | PASS, 0 findings. The default run skips untracked files |
| osv-scanner (admin lock file, 718 packages) | PASS |
| `npm audit` (admin) | PASS, 0 vulnerabilities |
| `dotnet list package --vulnerable --include-transitive` | PASS |
| Terraform, Flutter, mobile | Not applicable |

## 6. Run kit and smoke
`make-run-kit.ps1 -CheckOnly` and `run/start.ps1 -DryRun`: PASS (1 service, 2 apps, 0 warnings; the kit is still the PH-1 one, renewed at phase close-out); nothing started. `run/smoke.ps1`: **pending for the developer**, the apps were not running (`start.cmd`, then `smoke.cmd`).

## 7. Findings
| ID | Severity | Finding |
|----|----------|---------|
| F1 | low, open | Full backend run: 6 timeouts on this machine in classes this batch does not change (`CompanyAdminTests` one 504 instead of 409; `ImportDefinitionTests`, `DatabaseRoleTests`, `ErrorHandlingTests` PostgreSQL timeouts). All pass alone. Same pattern as WB-2.1.2 |
| F2 | low, open | BE-T-183 says "read and PDF the bill", but the bill PDF is built in WB-2.1.4 (TS-028 step 7). Add the PDF assertion there |
| F3 | info | `ui-scope.md` names the journey files `e2e/purchase-bills.spec.ts` (and others per batch); the journeys are in `e2e/purchasing.spec.ts` |
| F4 | info | The billed quantity shown on the PO view and the GRN view has no UI test assertion (the stored values are asserted by BE-T-181) |

## 8. Manual checks for the developer
None are defined for this batch. Smoke test as in section 6.
