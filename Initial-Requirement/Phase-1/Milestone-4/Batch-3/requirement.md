# WB-1.4.3: Raw material, packing and label stock, alerts, valuation and barcodes

**Milestone:** MS-1.4 (Products and the stock engine) | **Phase:** PH-1 | **Day:** 3 | **Status:** DONE 2026-12-12 09:14 | **Points planned:** 8 | **Budget:** 90% of the day

## Goal
Raw material, packing and labels have masters and stock through the same engine; low-stock and expiry alerts, valuation and barcode printing complete the stock foundation.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| §4.4 | Raw material master (name, code, unit, category, supplier, price); price history (latest and average); wastage and spoilage | M |
| §4.7 | Packing items master with price; stock in/out, adjustments, ledger | S |
| §4.8 | Label master (per product, size, language) with price and design reference; stock, ledger; label-wise wastage and misprints | M |
| §4.3, §4.4 | Minimum stock and reorder alerts for every stock type | S |
| §4.5 | Expiry alerts at 30, 15 and 7 days (configurable); batch-wise stock and expiry view | S |
| §4.3 | Stock valuation at cost and at selling price | S |

## Depends on
WB-1.4.2. Barcodes and the label PDF moved to WB-1.4.4 at G2 (2026-12-06).

## Deliverables
- Database: `raw_materials`, `packing_items`, `labels`, `price_history`, `alerts`.
- API: Masters; stock in/out and wastage; alerts; valuation; barcode image and label PDF.
- Screens: Three masters with stock views and wastage; alert list and widgets; valuation view; print labels dialog.
- Jobs, integrations: Daily alert job.

## Acceptance criteria
- Given purchases at 50 and 60, when the price history is shown, then latest is 60 and average follows the quantities.
- Given 20 labels misprinted, when recorded, then label stock falls by 20 and the wastage report lists them.
- Given a minimum of 10 and stock falling to 9, when the alert job runs, then a low-stock alert appears once.

## Tests
- Price history tests
- Engine integration tests per stock type
- Alert job and valuation tests

## Scope items (specs approved at G2 2026-12-06; re-size applied)
TS-018, TS-019 (steps 1 to 7); BE-056, BE-057, BE-058, BE-059, BE-060; UI-050 to UI-054; SEC-BE-019 to SEC-BE-022. Points planned: 8 (BE-061 and UI-055 moved to WB-1.4.4). Migration `Ms14StockMasters`. No `alert_rules` table (C-6).

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-1.4.3"` runs at least one test for each of BE-T-115, BE-T-116, BE-T-117, BE-T-118, BE-T-119, BE-T-160, BE-T-161, BE-T-162 and BE-T-164 with 0 failed and 0 skipped; `dotnet test Kalgee.sln --filter "Scenario=BE-T-148|Scenario=BE-T-073|Scenario=BE-T-012|Scenario=BE-T-110"` passes; then, in `apps/admin`, `npm test -- --run` (UI-T-051 to UI-T-055, UI-T-083 to UI-T-085) and `npm run e2e -- --grep @WB-1.4.3` (journey "record misprinted labels", `e2e/stock-masters.spec.ts`) pass with 0 failed; `npm run lint` and `npm run typecheck` pass; `dotnet list package --vulnerable --include-transitive` shows nothing high or critical. A filter that matches no test counts as a failure. Acceptance criteria map: #1 BE-T-115 and UI-T-051; #2 BE-T-117 and UI-T-053; #3 BE-T-118 and UI-T-054. BE-T-120, BE-T-163, UI-T-056 and the barcode journey moved to WB-1.4.4 with the re-size.

## Size note
Re-size approved at G2 (2026-12-06): barcodes and the label PDF (BE-061, UI-055) moved to WB-1.4.4; this batch is 8 points.

## Out of scope (moves to a later batch)
- BOM links (Phase 2 production)
- Reorder to draft PO (Phase 2)

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
