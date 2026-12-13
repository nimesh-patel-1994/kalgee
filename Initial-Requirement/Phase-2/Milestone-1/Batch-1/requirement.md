# WB-2.1.1: Purchase orders with approval

**Milestone:** MS-2.1 (Purchasing) | **Phase:** PH-2 | **Day:** 1 | **Status:** DONE 2026-12-13 15:11 | **Points planned:** 6 | **Budget:** 90% of the day
**Planned date:** 2026-12-14

## Goal
A company raises a purchase order to a supplier, gets it approved when it is above the set value, and can create a draft PO from a low-stock alert.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| REQ-038, §4.9 | PO with supplier, items of any stock type, quantity, rate, tax and expected date; draft, approved, partly received, closed; cancel a PO with nothing received | L |
| REQ-038, §13 | A PO above the company's approval value stays in draft until the Company Admin approves it | S |
| REQ-038, §4.20 | Low-stock alert to draft PO in one click (item and supplier filled) | S |

## Depends on
PH-1: suppliers, stock items, stock alerts, approval requests and notifications, permissions, idempotency.

## Deliverables
- Database: purchase orders and lines; a number series per company; the PO approval value setting.
- API: create, edit a draft, submit, approve or reject, cancel, list and view; draft from an alert. Create is idempotent.
- Screens: PO list, PO form, PO view; approval in the existing inbox; "create PO" on stock alerts.
- Jobs, integrations: approval notifications (existing types).

## Acceptance criteria
- Given a PO above the approval value, when it is submitted, then it stays in draft until the Admin approves it.
- Given a PO at or below the value, when it is submitted, then it is approved.
- Given a low-stock alert, when the user clicks "create PO", then a draft PO for that item and supplier is created.
- Given a create sent twice with the same request key, then one PO exists.
- Given another company's user, when the PO is requested, then it is not found.

## Tests
- Status transition unit tests; approval and idempotency integration tests; cross-tenant cases; UI component tests; one E2E journey.

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-2.1.1"` runs at least one test for every backend test ID the specs assign to this batch, with 0 failed and 0 skipped; in `apps/admin`, `npm test -- --run`, `npm run e2e -- --grep @WB-2.1.1` (journey "low-stock alert to approved purchase order"), `npm run lint` and `npm run typecheck` pass with 0 failed; the architecture tests pass. A filter that matches no test counts as a failure. Backend test IDs (each needs at least one test with `[Trait("Batch","WB-2.1.1")]`): BE-T-166, BE-T-167, BE-T-168, BE-T-169, BE-T-170, BE-T-171, BE-T-172. Admin tests: UI-T-087 to UI-T-090.

## Scope items
TS-025; BE-071, BE-072, BE-073; UI-065, UI-066, UI-067; SEC-BE-023, SEC-UI-010 (parts). Migration: `Ms21PurchaseOrders`.

## Out of scope (moves to a later batch)
- Receiving goods (WB-2.1.2), bills (WB-2.1.3), PO PDF and sending to the supplier

## Definition of done
Built, reviewed and tested within the batch budget; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
