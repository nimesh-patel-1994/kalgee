# WB-2.1.4: Purchase returns and supplier payments

**Milestone:** MS-2.1 (Purchasing) | **Phase:** PH-2 | **Day:** 4 | **Status:** DONE 2026-12-16 | **Points planned:** 6 | **Budget:** 90% of the day
**Planned date:** 2026-12-17

## Goal
Goods go back to the supplier with a debit note, payments are recorded, and each supplier's balance and ageing are visible.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| REQ-040, REQ-079, §4.9 | Debit note for a supplier return: stock leaves the original lot or batch, tax reversed at the bill's rate, balance reduced | M |
| REQ-040, §4.9 | Payments: full, partial, advance, with mode; advance set against later bills | M |
| REQ-040, §4.9 | Supplier ledger, payable ageing, bill print and PDF | M |

## Depends on
WB-2.1.3.

## Deliverables
- Database: debit notes and lines, supplier payments and their allocation to bills.
- API: debit note, payments, ledger, ageing, bill PDF.
- Screens: return form, payment form, supplier ledger, ageing list.
- Jobs, integrations: -

## Acceptance criteria
- Given a bill of 10,000 and a partial payment of 4,000, when the supplier ledger opens, then 6,000 is outstanding.
- Given a purchase return of 5 units, when the debit note is saved, then stock falls by 5 and the supplier balance is reduced.
- Given a return larger than what is left in that lot, then it is refused and nothing changes.
- Given an advance payment, when a later bill is settled with it, then both balances are right.

## Tests
- Ledger balance and ageing unit tests; no-negative-stock and concurrency integration tests; cross-tenant cases; PDF snapshot; UI component tests; one E2E journey.

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-2.1.4"` runs at least one test for every backend test ID the specs assign to this batch, with 0 failed and 0 skipped; in `apps/admin`, `npm test -- --run`, `npm run e2e -- --grep @WB-2.1.4` (journey "partial payment, advance and a purchase return"), `npm run lint` and `npm run typecheck` pass with 0 failed; the architecture tests pass. A filter that matches no test counts as a failure. Backend test IDs (each needs at least one test with `[Trait("Batch","WB-2.1.4")]`): BE-T-186, BE-T-187, BE-T-188, BE-T-189, BE-T-190, BE-T-191, BE-T-192, BE-T-193. Admin tests: UI-T-095 to UI-T-097.

## Scope items
TS-028; BE-078, BE-079, BE-080; UI-070, UI-071, UI-072; SEC-BE-023, SEC-BE-024, SEC-BE-025, SEC-UI-010 (parts). Migration: `Ms21PayablesAndReturns`.

## Out of scope (moves to a later batch)
- Bank reconciliation, cash and bank books (Release 2), purchase reports (WB-5.1.3)

## Definition of done
Built, reviewed and tested within the batch budget; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
