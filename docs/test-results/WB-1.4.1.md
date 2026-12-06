# WB-1.4.1 test results: product master and product import

- Date: 2026-12-06 (run about 21:00). Changes uncommitted, after build and review fix round 1. No app was started (no start.cmd, no live journeys).
- Verdict: **PASS**. The "Done when" check passes. Two known items are listed in section 5; neither is a defect of this batch.

## 1. The "Done when" check
| Check | Result |
|---|---|
| `dotnet test Kalgee.sln --filter "Batch=WB-1.4.1"` | PASS: 73 run (54 unit, 19 integration), 0 failed, 0 skipped. Architecture project has no test in the batch (the filter reports "no match" for it, expected). |
| BE-T-105, 121, 150, 151, 152, 153, 154, 155, 156 each have a test in that run | PASS, see section 2 |
| `--filter "Scenario=BE-T-144\|BE-T-148\|BE-T-073\|BE-T-012"` | PASS: 9 run (8 integration: BE-T-148 offboarding 1, BE-T-012 contract 1, BE-T-073 cross-tenant 6; 1 unit: BE-T-144 policy), 0 failed |
| `npm run gen:api` | PASS: `src/api/schema.ts` byte-identical before and after the run (working-tree contract) |
| `npm test -- --run` | PASS: 46 files, 459 tests, 0 failed. Coverage 92.59 % statements, 87.3 % branches, 91.34 % functions, 94.82 % lines (no percentage target is set in the scope documents) |
| `npm run e2e -- --grep @WB-1.4.1` | PASS: 6 of 6 (journey "create a Food product", apply default tax to selected, axe at light/dark x 375/1280 px on list, form and apply dialog) |
| `npm run lint` (ESLint and token contrast) | PASS |
| `npm run typecheck` | PASS |
| `dotnet list Kalgee.sln package --vulnerable --include-transitive` | PASS: no vulnerable package in any project (SkiaSharp 3.119.4 and its Linux native assets included). Licence MIT is recorded in `docs/CHANGELOG.md` and OQ-39 of `docs/tech-spec.md` |
| `npm audit --omit=dev` (apps/admin) | PASS: 0 vulnerabilities |
| Semgrep | NOT RUN: not installed (`pip install semgrep`) |
| `run/secret-scan.ps1` | NOT RUN here; run it before the commit |

## 2. Backend scenarios in the Batch run (test class and method)
| Scenario | Test | Result |
|---|---|---|
| BE-T-105 | ProductTests.APriceAboveTheMrp_ABadHsn_AndAMissingFssaiField_AreRefused_AndOtherNeedsNoCompliance; unit ProductRulesTests, ProductWriteRequestValidatorTests | PASS |
| BE-T-121 | ProductImportTests.APreviewMarksTheBadRows_TheImportCreatesTheGoodOnes_AndASecondFileUpdatesBySku | PASS |
| BE-T-150 | ProductTests (3 tests: default tax and stock row, Food profile and foreign unit/category, permissions and stale version) | PASS |
| BE-T-151 | ProductTests.EachRequiredFieldOfTheProfile_IsRequired_AndAChangeOfCategoryDropsTheOtherProfilesValues; unit ComplianceRulesTests | PASS |
| BE-T-152 | ProductImageTests (4 tests) and unit ImageRenditionServiceTests | PASS |
| BE-T-153 | ProductTaxTests (3 tests: propagation, apply-to-selected, own-rate change) | PASS |
| BE-T-154 | ProductLimitTests (2 tests, including parallel creates at the limit) | PASS |
| BE-T-155 | ProductImportTests (export round trip, plan-limit row and template columns) | PASS |
| BE-T-156 | ProductTests.TheListFiltersAndSorts_FieldsAreAnAllowList_AndOnlyAnUnusedProductIsDeleted | PASS |

## 3. Acceptance criteria
| AC | Named tests | Result |
|---|---|---|
| #1 Food category: FSSAI fields appear and are required | BE-T-151; UI-T-075 "Food shows the FSSAI and Legal Metrology fields as required" and "saving Food with empty required fields marks them and sends nothing"; e2e journey "create a Food product" | PASS |
| #2 MRP 100, selling price 105 refused | BE-T-105 (422 `price-above-mrp`, also for wholesale); UI-T-046 "MRP 100 with selling price 105 is refused on blur and nothing is sent" | PASS |
| #3 3-digit HSN refused | BE-T-105 (`hsnCode` 123 invalid); UI-T-046 (HSN 123 refused) | PASS |
| #4 Import row without HSN is invalid in the preview | BE-T-121 and BE-T-155 (row without HSN gives `required` on `hsnCode`, 3-digit gives `invalid-value`); UI-T-077 "a row without HSN is invalid with the error on the HSN cell" | PASS |
| MS-1.3 AC #1 on real products (propagation, apply-to-selected, OQ-21) | BE-T-153 (ProductTaxTests); UI-T-078 (ApplyDefaultDialog, 5 tests); e2e "apply the default tax to selected products" | PASS |

Other UI scenarios that ran and passed: UI-T-045, UI-T-074, UI-T-076.

## 4. Timing of the earlier full backend run
The full run (trx `full_net10.0_20261206205707.trx`) started 19:32:32 and finished 20:57:07. The last source edits of fix round 1 are `ProductService.cs` (19:22), `CompanyPurger.cs` (19:18); no .cs file under `src` or `tests` changed after 19:30. So that full run used the code after fix round 1. Its result: unit 325/325, architecture 10/10, integration 547 run, 545 passed, 2 failed (section 5). The full suite was not run again.

## 5. Known items (not failures of this batch)
1. `MobileReadinessTests.Lists_UseThePageEnvelopeAndTakePageAndPageSize`: pre-existing. Later-batch operations `getRawMaterialPriceHistory` and `getStockValuation` are in the contract but not yet built (due in WB-1.4.3).
2. `ProductImportTests.ARowOverThePlanLimit_IsInvalid_AndTheFileNeedsTheTemplateColumns`: Npgsql connect timeout in `PostgresFixture.OpenAdminAsync` during the full run (known intermittent infrastructure flake). It passed in a rerun of `ProductImportTests` alone (3 of 3) and again in this run (Batch filter, 19 of 19).

## 6. Manual checks for the developer
Need a throwaway database (they change data; a sign-in with the local test account is only for a local instance): items 1 to 5. Start with `start.cmd`, then sign in as a Company Admin.
1. Create a Food product (Products, New): pick a Food category; the Legal Metrology and FSSAI sections must appear with required marks; save with empty fields, see the marks; fill all and save; the list shows the product. Throwaway database.
2. Wrong prices: MRP 100, selling price 105; the selling price shows the error and nothing is saved. Throwaway database.
3. Wrong HSN: type 123; refused; 1234 is accepted. Throwaway database.
4. Import a CSV: Products, Import; use the template; include one row without HSN and one with a 3-digit HSN; the preview must mark them invalid and import only the good rows; upload a second file with a changed price for an existing SKU and check it updates. Throwaway database.
5. Apply the default to selected: change the company default tax (Tax settings), then Products, Apply default to selected; choose two products, confirm the count; products on the default move, a product with its own rate returns to the default. Throwaway database.
6. Read-only look (no data change): the product list at 375 px and in dark theme; the product form with images (add an image, see the small and large versions load).
