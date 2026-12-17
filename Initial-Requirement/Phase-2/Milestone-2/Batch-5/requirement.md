# WB-2.2.5: Integration: sales

**Milestone:** MS-2.2 (Sales invoicing) | **Phase:** PH-2 | **Day:** 5 | **Status:** PLANNED | **Points planned:** 5 (integration) | **Budget:** 90% of the day
**Planned date:** 2026-12-23

## Goal
The whole sales flow works end to end, earlier milestones still work, the screens pass the accessibility check, and the milestone can be demonstrated by hand.

## Requirements in this batch
No new features: end-to-end journey, regression, accessibility, sample data, fixes, demo script (REQ-041 to REQ-045, REQ-088, REQ-146, REQ-NFR-007).

## Depends on
WB-2.2.1 to WB-2.2.4.

## Deliverables
- Journey test (API and browser): FEFO cash bill → B2B credit invoice (IGST) → PDF and share link → partial UPI payment and advance → offline sync of three invoices (one conflict) → credit note → delivery challan invoiced in part and closed → ledger, ageing, tax summary and turnover reconcile.
- Sample seed data: a sales set for the demo company (customers, invoices of each bill type, a receipt, a credit note, an open challan), original dummy data, skipped when the company already has invoices.
- Accessibility check: axe over every sales screen in light and dark at 375 and 1280 px.
- Manual demo script `docs/demo/MS-2.2.md` (steps, expected numbers, final reconciliation table) with its files in `docs/demo/data/MS-2.2/`; FEATURE.html and the run kit updated.

## Acceptance criteria
- Given the milestone demo script, when the developer follows it, then every step works without manual fixes.
- Given the finished journey, then stock on hand equals the ledger per item, each customer balance equals invoices − receipts − credit notes, ageing net equals outstanding − unallocated credit, and turnover equals invoice taxable − credit-note taxable.
- Given two companies, then neither sees the other's customers, invoices, receipts, credit notes, challans or share links, and a share token of one company never opens another's invoice.
- Given every sales screen, when axe runs in light and dark at 375 and 1280 px, then no serious or critical finding remains.

## Tests
- E2E journey `@MS-2.2` (mocked, plus one live run on a throwaway database); API journey BE-T-225; full backend and admin suites; cross-tenant regression; contract backward-compatibility check against the contract approved at this G2; axe sweep.

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln` and, in `apps/admin`, `npm test -- --run --coverage`, `npm run e2e`, `npm run lint` and `npm run typecheck` pass with 0 failed; BE-T-225 and UI-T-110 are among the tests run; the axe spec `e2e/sales-a11y.spec.ts` reports 0 serious or critical findings. The demo script run by hand is the developer's step (not automated).

## Scope items
TS-034; BE-094; UI-084; SEC-BE-026 to SEC-BE-029, SEC-UI-011 (regression).

## Out of scope (moves to a later batch)
- Customers, offers, coupons and channels (MS-2.3); production (MS-2.4).

## Definition of done
Built, reviewed and tested within the batch budget; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
