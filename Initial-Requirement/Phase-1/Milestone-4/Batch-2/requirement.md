# WB-1.4.2: Stock engine: lots, batches, ledger, FEFO and no negative stock

**Milestone:** MS-1.4 (Products and the stock engine) | **Phase:** PH-1 | **Day:** 2 | **Status:** DONE 2026-12-07 19:15 | **Points planned:** 7 | **Budget:** 90% of the day

## Goal
One stock engine for every stock type: lots and batches, a movement ledger, FEFO allocation and a concurrency-safe no-negative-stock rule, with opening stock and adjustments.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| §4.4, §4.5, §4.18 | Inventory lots (raw material) and batches (finished goods) with quantity, price per unit, supplier, manufacturing and expiry dates | M |
| §4.3, §4.5 | Stock movement ledger with source (purchase, sale, production, return, adjustment, issue); FEFO allocation service | M |
| §4.3, §9 #8 | Negative stock never allowed, safe under concurrent requests | M |
| §4.3, §4.20 | Opening stock entry; adjustments with reason; adjustments above a set value need Company Admin approval | S |

## Depends on
WB-1.4.1.

## Deliverables
- Database: `stock_items`, `inventory_lots`, `stock_batches`, `stock_movements`, `stock_adjustments`, `approval_requests`.
- API: Opening stock, adjustments with approval, stock on hand per item and batch, allocation preview (FEFO).
- Screens: Opening stock entry, adjustment form, approval inbox, stock on hand by batch.
- Jobs, integrations: —

## Acceptance criteria
- Given batches expiring 10 Jan and 20 Jan, when 5 units are allocated, then the 10 Jan batch is used first.
- Given 3 units on hand, when two requests for 2 units arrive at the same time, then exactly one succeeds.
- Given an adjustment above the approval value, when it is saved, then stock changes only after the Admin approves it.

## Tests
- FEFO and allocation unit tests
- Concurrency integration test
- Ledger balance property test

## Scope items (specs written 2026-12-06, waiting for G2)
TS-017 (design and MS-1.4 detail); BE-051, BE-052, BE-053, BE-054, BE-055; UI-046, UI-047, UI-048, UI-049; SEC-BE-019, SEC-BE-020, SEC-UI-009. Points planned: 7. Migration `Ms14StockEngine` (`stock_items` already exists from WB-1.4.1, C-5).

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-1.4.2"` runs at least one test for each of BE-T-106, BE-T-107, BE-T-108, BE-T-109, BE-T-110, BE-T-111, BE-T-112, BE-T-113, BE-T-114, BE-T-157, BE-T-158 and BE-T-159 with 0 failed and 0 skipped; the concurrency test BE-T-108 runs its 25 iterations and BE-T-110 its 200 postings; `FefoAllocator` has 100% branch coverage; `dotnet test Kalgee.sln --filter "Scenario=BE-T-148|Scenario=BE-T-073|Scenario=BE-T-074|Scenario=BE-T-012"` passes; the architecture tests pass; then, in `apps/admin`, `npm test -- --run` (UI-T-047 to UI-T-050, UI-T-079 to UI-T-082) and `npm run e2e -- --grep @WB-1.4.2` (journey "opening stock and an adjustment with approval", `e2e/stock.spec.ts`) pass with 0 failed; `npm run lint` and `npm run typecheck` pass. A filter that matches no test counts as a failure. Acceptance criteria map: #1 BE-T-107 and BE-T-114; #2 BE-T-108; #3 BE-T-113, BE-T-157 and UI-T-049.

## Size note
Fits the 7 points; the engine design was fixed at the PH-1 G2.

## Follow-up after DONE (CHG-103, 2026-12-07 19:30, G2 approved 2026-12-07, CHG-104)
Approval notifications (closes shortcut(BE-054); REQ-026 AC 3): about 2 points, run as its own small item before WB-1.4.3; this batch stays DONE. Scope: BE-054 (stays IN-PROGRESS), UI-022 and UI-047 (CHANGED), TS-017 MS-1.4 steps 6a and 9, TS-009 step 5, SEC-BE-020; contract `NotificationType` and the 422 `approval-failed` text. Done when: `dotnet test Kalgee.sln --filter "Scenario=BE-T-157|Scenario=BE-T-113|Scenario=BE-T-081|Scenario=BE-T-128|Scenario=BE-T-012"` passes with 0 failed and 0 skipped (BE-T-157 includes the notification cases); in `apps/admin` `npm test -- --run` (UI-T-023, UI-T-086, UI-T-048), `npm run lint` and `npm run typecheck` pass.

## Out of scope (moves to a later batch)
- Purchases, sales and production postings (Phase 2)

## Definition of done
Built, reviewed and tested within the batch budget; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
