# WB-1.3.3: Tax default changes, place of supply and import/export

**Milestone:** MS-1.3 (Company setup and master data) | **Phase:** PH-1 | **Day:** 3 | **Status:** PLANNED | **Points planned:** 7 | **Budget:** 90% of the day

## Goal
Tax default changes reach only the right products, place of supply is decided from state codes, and one import and export flow serves the masters.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| §4.17 | Changing the default updates only products still on the default; option to apply the new default to selected products; audit of every tax rate change | S |
| §4.21 | Place-of-supply service: same state → CGST + SGST, other state → IGST, from GSTIN state codes | S |
| §4.2, §7 | Import framework: template download, upload, preview with row-level errors, fix and re-validate, confirm; idempotent and audited | M |
| §4.2, §7 | Export of masters to Excel and CSV | S |
| §4.2 | Applied to categories, brands, units and suppliers | M |

## Depends on
WB-1.3.1, WB-1.3.2.

## Deliverables
- Database: `tax_rate_changes`, `import_jobs`, `import_rows`.
- API: Apply-to-selected; place of supply; template, upload, preview, confirm, export.
- Screens: Default change dialog; import wizard; export buttons.
- Jobs, integrations: Background import processing for large files.

## Acceptance criteria
- Given default 6% + 6% and a product overridden to 2.5% + 2.5%, when the default becomes 9% + 9%, then only products on the default change.
- Given seller in Gujarat (24) and buyer in Maharashtra (27), when tax is calculated, then IGST applies.
- Given a file with one row naming an unknown unit, when it is previewed, then that row is marked with the error and the others are valid.
- Given a confirmed import, when it is confirmed again, then nothing is imported twice.

## Tests
- Place-of-supply tests
- Parser, validation and import tests
- Audit tests

## Done when (automated check)
Defined with this batch's specs at the milestone's G2.

## Out of scope (moves to a later batch)
- Product, stock, customer and sales imports (later batches reuse this)

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
