# WB-1.4.1: Finished goods product master and product import

**Milestone:** MS-1.4 (Products and the stock engine) | **Phase:** PH-1 | **Day:** 1 | **Status:** DONE 2026-12-06 21:40 | **Points planned:** 8 | **Budget:** 90% of the day

## Goal
Products are complete (identity, prices, tax, HSN, compliance fields) and can be imported in bulk.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| §4.3 | Product master: name, SKU, barcode, category, unit, images, description, visible on website flag | M |
| §4.3, §13 | Prices: cost, MRP, selling, wholesale; selling price above MRP blocked | S |
| §4.17, §4.21 | Tax pre-filled from the company default, editable; HSN mandatory (at least 4 digits) | S |
| §4.21 | Compliance fields by category profile: Legal Metrology (manufacturer or packer, generic name, net quantity, consumer care, origin) and FSSAI (veg/non-veg, ingredients, nutrition per 100 g/ml, allergens, storage) | M |
| §4.17, §4.21 | Bulk product import with HSN and tax rates, through the import framework | M |

## Depends on
WB-1.3.2, WB-1.3.3, file storage from WB-1.2.3.

## Deliverables
- Database: `products`, `product_images`, `product_compliance`.
- API: Products with images and compliance fields; product import.
- Screens: Product list and form with dynamic compliance section; product import.
- Jobs, integrations: Image resizing.

## Acceptance criteria
- Given a Food category product, when the form opens, then the FSSAI fields appear and are required as specified.
- Given MRP 100 and selling price 105, when saved, then it is refused.
- Given a 3-digit HSN, when saved, then it is refused.
- Given an import row without HSN, when previewed, then it is marked invalid.

## Tests
- Validation unit tests
- Product import tests
- Browser journey: create a Food product

## Scope items (specs written 2026-12-06, waiting for G2)
TS-016, TS-019 (step 8); BE-050, BE-069, BE-068, BE-062; UI-044, UI-045, UI-059, UI-064; SEC-BE-021, SEC-UI-009. Points planned: 8. Migration `Ms14Products` + `Ms14ComplianceSeed`. Also closes the MS-1.3 carry-over OQ-21 (propagation and apply-to-selected on real products).

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-1.4.1"` runs at least one test for each of BE-T-105, BE-T-121, BE-T-150, BE-T-151, BE-T-152, BE-T-153, BE-T-154, BE-T-155 and BE-T-156 with 0 failed and 0 skipped; `dotnet test Kalgee.sln --filter "Scenario=BE-T-144|Scenario=BE-T-148|Scenario=BE-T-073|Scenario=BE-T-012"` passes (policy test, offboarding coverage of the new tables, cross-tenant suite over the new routes, contract test); then, in `apps/admin`, `npm run gen:api` leaves no diff in `src/api/schema.ts`, `npm test -- --run` (UI-T-045, UI-T-046, UI-T-074 to UI-T-078) and `npm run e2e -- --grep @WB-1.4.1` (journey "create a Food product", `e2e/products.spec.ts`) pass with 0 failed; `npm run lint` and `npm run typecheck` pass; `dotnet list package --vulnerable --include-transitive` shows nothing high or critical for SkiaSharp and its licence is in the builder report (OQ-39). A filter that matches no test counts as a failure. Acceptance criteria map: #1 BE-T-151 and UI-T-075 + journey; #2 BE-T-105 and UI-T-046; #3 BE-T-105 and UI-T-046; #4 BE-T-121 and UI-T-077; MS-1.3 AC #1 on real products BE-T-153.

## Size note
The detailed design fills the 8 points (rolling average 8.3): product master with compliance, images with renditions, tax propagation and apply-to-selected (OQ-21), plan limit, import. No re-size proposed. If the batch overruns, the product import (BE-062, UI-059) is the first part to carry over (to WB-1.4.2), with the developer's OK.

## Out of scope (moves to a later batch)
- Variants (Release 2)
- Stock (WB-1.4.2)

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
