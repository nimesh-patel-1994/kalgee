# WB-1.3.2: Catalogue masters, tax master and company tax defaults

**Milestone:** MS-1.3 (Company setup and master data) | **Phase:** PH-1 | **Day:** 2 | **Status:** PLANNED | **Points planned:** 7 | **Budget:** 90% of the day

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

## Tests
- Category visibility tests
- Supplier GSTIN tests
- Tax calculation unit tests (inclusive and exclusive)

## Done when (automated check)
Defined with this batch's specs at the milestone's G2.

## Out of scope (moves to a later batch)
- Warehouses and locations (Release 2)
- Bill of Supply and reverse charge (Release 2)

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
