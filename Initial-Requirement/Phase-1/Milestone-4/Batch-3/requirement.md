# WB-1.4.3: Raw material, packing and label stock, alerts, valuation and barcodes

**Milestone:** MS-1.4 (Products and the stock engine) | **Phase:** PH-1 | **Day:** 3 | **Status:** PLANNED | **Points planned:** 9 | **Budget:** 90% of the day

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
| §4.3, §7 | Barcode and QR generation and printing (labels) | S |

## Depends on
WB-1.4.2. If this batch overruns, barcodes carry over into WB-1.4.4.

## Deliverables
- Database: `raw_materials`, `packing_items`, `labels`, `price_history`, `alert_rules`, `alerts`.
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
- Browser journey: print a barcode label

## Done when (automated check)
Defined with this batch's specs at the milestone's G2.

## Out of scope (moves to a later batch)
- BOM links (Phase 2 production)
- Reorder to draft PO (Phase 2)

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
