# WB-2.1.3: Purchase bills

**Milestone:** MS-2.1 (Purchasing) | **Phase:** PH-2 | **Day:** 3 | **Status:** DONE 2026-12-14 15:45 | **Points planned:** 6 | **Budget:** 90% of the day
**Planned date:** 2026-12-16

## Goal
A supplier bill is entered with input GST per line, against a GRN or directly, and stock, price history and the amount payable are right.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| REQ-039, §4.9 | Bill with supplier, date, items of any stock type, quantity, rate, discount, freight, other charges and an attached image or PDF; billed quantity compared with ordered and received | M |
| REQ-039, §4.17 | CGST + SGST or IGST per line from the supplier's GSTIN and state; rates stored on the bill | M |
| REQ-039, REQ-031 | A bill without a GRN creates lots or batches; a bill on a GRN adds no stock again; purchase price history updated | M |

## Depends on
WB-2.1.2. PH-1: tax master, place of supply, stock engine, attachments.

## Deliverables
- Database: purchase bills and lines with stored tax rates and amounts.
- API: create (idempotent), view, list, attach file; prefill from a GRN.
- Screens: bill list, bill form, bill view.
- Jobs, integrations: -

## Acceptance criteria
- Given a purchase bill for 100 kg of raw material without a GRN, when saved, then a new lot of 100 kg at the bill rate exists and the ledger shows a purchase movement.
- Given a bill for goods already received by GRN, when saved, then stock does not change and the billed quantity is recorded.
- Given a supplier in another state, when the bill is entered, then IGST is captured per line as input tax.
- Given a saved bill, when the product's tax rate later changes, then the bill keeps the original rate.
- Given the same supplier bill number entered twice for one supplier, then the second is refused.

## Tests
- Tax, rounding and total unit tests; stock and idempotency integration tests; cross-tenant cases; UI component tests; one E2E journey.

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-2.1.3"` runs at least one test for every backend test ID the specs assign to this batch, with 0 failed and 0 skipped; in `apps/admin`, `npm test -- --run`, `npm run e2e -- --grep @WB-2.1.3` (journey "bill on a receipt and a direct bill"), `npm run lint` and `npm run typecheck` pass with 0 failed; the architecture tests pass. A filter that matches no test counts as a failure. Backend test IDs (each needs at least one test with `[Trait("Batch","WB-2.1.3")]`): BE-T-179, BE-T-180, BE-T-181, BE-T-182, BE-T-183, BE-T-184, BE-T-185. Admin tests: UI-T-093, UI-T-094.

## Scope items
TS-027; BE-076, BE-077; UI-069; SEC-BE-023, SEC-BE-024, SEC-BE-025, SEC-UI-010 (parts). Migration: `Ms21PurchaseBills`.

## Open point for G2 (settled 2026-12-13)
When the bill rate differs from the PO rate on goods already received, the lot takes the bill rate (decision D-1 (4), TS-027 step 4): remaining stock is valued at the bill rate, movements already posted keep their cost, price history records the bill rate (OQ-62).

## Out of scope (moves to a later batch)
- Payments and returns (WB-2.1.4), GST ledger (WB-3.4.1), reverse charge (Release 2)

## Definition of done
Built, reviewed and tested within the batch budget; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
