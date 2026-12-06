# WB-1.3.3: Tax default changes, place of supply and import/export

**Milestone:** MS-1.3 (Company setup and master data) | **Phase:** PH-1 | **Day:** 3 | **Status:** DONE 2026-12-06 03:30 | **Points planned:** 7 | **Budget:** 90% of the day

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
- Given suppliers in the company, when they are exported to Excel or CSV, then every supplier is in the file and no cell can run as a formula (REQ-022 AC 3).
- Given a change of the default tax rate, when it is saved, then the old rate, the new rate, who and when are recorded and listed in the rate history (REQ-062 AC 3).
- Note (OQ-21): AC #1 is proven in this batch by the `TaxDefaultPolicy` unit test (no products exist yet); the database update of products and "apply to selected" are wired and tested with products in WB-1.4.1 and re-run in WB-1.4.4.

## Tests
- Place-of-supply tests
- Parser, validation and import tests
- Audit tests

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-1.3.3"` runs at least one test for each of BE-T-100, BE-T-101, BE-T-102, BE-T-103, BE-T-144, BE-T-145, BE-T-146, BE-T-147, BE-T-148 and BE-T-149 with 0 failed and 0 skipped; then, in `apps/admin`, `npm test -- --run` (UI-T-041, UI-T-042, UI-T-043, UI-T-072, UI-T-073) and `npm run e2e -- --grep @WB-1.3.3` pass with 0 failed; `npm run lint` and `npm run typecheck` pass; `dotnet list package --vulnerable --include-transitive` shows nothing high or critical for ClosedXML and CsvHelper and their licences are recorded in the builder report (OQ-34). A filter that matches no test counts as a failure. Acceptance criteria map: #1 BE-T-144 and UI-T-041; #2 BE-T-100; #3 BE-T-101 and UI-T-042; #4 BE-T-101 and UI-T-042; #5 BE-T-102 and UI-T-043; #6 BE-T-145 and UI-T-073.

## Size note
The detailed design is larger than the 7 planned points (import framework with background worker, four definitions, wizard, export, rate changes and place of supply). If the batch overruns, the export (BE-047, UI-042) is the first part to carry over to WB-1.3.4, with the developer's OK.

## Out of scope (moves to a later batch)
- Product, stock, customer and sales imports (later batches reuse this)

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
