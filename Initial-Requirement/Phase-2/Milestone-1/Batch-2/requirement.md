# WB-2.1.2: Goods receipt (GRN)

**Milestone:** MS-2.1 (Purchasing) | **Phase:** PH-2 | **Day:** 2 | **Status:** DONE 2026-12-14 12:30 | **Points planned:** 6 | **Budget:** 90% of the day
**Planned date:** 2026-12-15

## Goal
Goods are received against an approved PO, in full or in part, and become lots or batches in stock.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| REQ-079, §4.20 | GRN against a PO with partial receipts; PO moves to partly received or closed; ordered and received quantities compared | M |
| REQ-079, §4.5, REQ-024, REQ-032 | Receipt creates inventory lots (raw material) and batches (finished goods) with supplier, price, manufacturing and expiry dates, and ledger movements | M |
| REQ-079, §14.4 | Idempotent create; delivery photos; scanned or typed barcode finds the line | M |

## Depends on
WB-2.1.1 (approved PO). PH-1: stock engine (receipt and posting services), file storage, barcodes.

## Deliverables
- Database: goods receipts and lines, linked to PO lines and to the lots and batches created.
- API: create and view GRN, list per PO, attach photos.
- Screens: receive form from the PO view, GRN view, received and open quantities on the PO.
- Jobs, integrations: -

## Acceptance criteria
- Given a PO for 100 units and a receipt of 60, when the GRN is saved, then the PO is partly received with 40 open.
- Given finished goods received, when the GRN is saved, then a batch is created for them.
- Given raw material received, when the GRN is saved, then a lot exists and the ledger shows a purchase movement.
- Given a GRN create sent twice with the same request key, when both arrive, then one GRN exists.
- Given two receipts for the same open quantity at the same time, then stock is never received twice over the PO quantity.

## Tests
- Quantity and status unit tests; concurrency and idempotency integration tests; cross-tenant cases; UI component tests; one E2E journey.

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-2.1.2"` runs at least one test for every backend test ID the specs assign to this batch, with 0 failed and 0 skipped; in `apps/admin`, `npm test -- --run`, `npm run e2e -- --grep @WB-2.1.2` (journey "partial then full receipt of a purchase order"), `npm run lint` and `npm run typecheck` pass with 0 failed; the architecture tests pass. A filter that matches no test counts as a failure. Backend test IDs (each needs at least one test with `[Trait("Batch","WB-2.1.2")]`): BE-T-173, BE-T-174, BE-T-175, BE-T-176, BE-T-177, BE-T-178. Admin tests: UI-T-091, UI-T-092.

## Scope items
TS-026; BE-074, BE-075; UI-068; SEC-BE-023, SEC-BE-025, SEC-UI-010 (parts). Migration: `Ms21GoodsReceipts`.

## Out of scope (moves to a later batch)
- Billed quantity (WB-2.1.3), supplier returns (WB-2.1.4), incoming raw material QC (Release 2), phone screens (PH-6)

## Definition of done
Built, reviewed and tested within the batch budget; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
