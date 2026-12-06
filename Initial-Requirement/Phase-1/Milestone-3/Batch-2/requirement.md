# WB-1.3.2: Catalogue masters, tax master and company tax defaults

**Milestone:** MS-1.3 (Company setup and master data) | **Phase:** PH-1 | **Day:** 2 | **Status:** DONE 2026-12-06 00:03 | **Points planned:** 7 | **Budget:** 90% of the day

## Goal
Categories, brands and suppliers are maintained per company with global categories shared; the tax master and company tax defaults exist.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| §4.2, §9 #19 | Categories and sub-categories: global (Super Admin) and company-own; each with a compliance profile | S |
| §4.2 | Brands | S |
| §4.2, §4.21 | Suppliers/vendors with contact, payment terms and GSTIN (format check, state code) | M |
| §4.2 (#), §11 | Country-aware tax master (India GST now; structure allows other tax systems later) | M |
| §4.17 | Company default CGST, SGST and IGST; tax type per product (taxable, nil-rated, exempt, zero-rated); tax-inclusive or tax-exclusive prices per company | S |

## Depends on
WB-1.2.3 (global categories), WB-1.3.1.

## Deliverables
- Database: `categories`, `brands`, `suppliers`, `tax_systems`, `tax_rates`, `hsn_codes`, `company_tax_defaults`.
- API: CRUD for each master; tax master read; company defaults.
- Screens: Masters screens; tax settings page.
- Jobs, integrations: —

## Acceptance criteria
- Given a global Food category, when a company lists categories, then it sees the global ones and its own, and cannot edit the global ones.
- Given default CGST, SGST and IGST saved by the Company Admin, when the tax settings are reopened, then the same rates are shown.
- Given a supplier with an invalid GSTIN, when it is saved, then it is refused; with a valid GSTIN the state code is taken from it (REQ-020, REQ-085 AC 1).
- Given prices that include tax, when an item priced 112 at 12% is sold within the state, then the taxable value is 100.00 with CGST 6.00 and SGST 6.00 (REQ-062 AC 2).
- Given a new company, when it opens the tax settings, then India GST rates, HSN codes and INR are available; adding a second tax system leaves the GST data unchanged (REQ-021 AC 1, AC 2).
- Given a 12% default rate, when the Company Admin picks it, then CGST 6%, SGST 6% and IGST 12% are filled and saved (REQ-062 AC 1).

## Tests
- Category visibility tests
- Supplier GSTIN tests
- Tax calculation unit tests (inclusive and exclusive)

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-1.3.2"` runs at least one test for each of BE-T-094, BE-T-095, BE-T-097, BE-T-098, BE-T-099, BE-T-140, BE-T-141, BE-T-142, BE-T-143 and BE-T-148 with 0 failed and 0 skipped, and `TaxCalculator` has 100% branch coverage; then, in `apps/admin`, `npm test -- --run` (UI-T-037, UI-T-038, UI-T-040, UI-T-069, UI-T-070, UI-T-071) and `npm run e2e -- --grep @WB-1.3.2` pass with 0 failed; `npm run lint` and `npm run typecheck` pass. A filter that matches no test counts as a failure. Acceptance criteria map: #1 BE-T-094 and UI-T-037; #2 BE-T-143 and UI-T-071; #3 BE-T-097 and UI-T-040; #4 BE-T-099; #5 BE-T-098; #6 BE-T-143 and UI-T-071.

## Out of scope (moves to a later batch)
- Warehouses and locations (Release 2)
- Bill of Supply and reverse charge (Release 2)

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
