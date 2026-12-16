# WB-2.1.5: Integration: purchasing

**Milestone:** MS-2.1 (Purchasing) | **Phase:** PH-2 | **Day:** 5 | **Status:** DONE 2026-12-16 | **Points planned:** 5 (integration) | **Budget:** 90% of the day
**Planned date:** 2026-12-18

## Goal
The whole purchase flow works end to end, earlier milestones still work, and the milestone can be demonstrated.

## Requirements in this batch
No new features: end-to-end journey, regression, fixes, demo script (REQ-038, REQ-039, REQ-040, REQ-079).

## Depends on
WB-2.1.1 to WB-2.1.4.

## Deliverables
- Journey PO, approval, partial GRN, bill, payment, return; `docs/demo/MS-2.1.md`; sample purchasing data in the seed; FEATURE.html and run kit updated.

## Acceptance criteria
- Given the milestone demo script, when the developer follows it, then every step works without manual fixes.
- Given the finished journey, then stock on hand, the ledger and the supplier balance reconcile.
- Given two companies, then neither sees the other's purchase records.

## Tests
- E2E journey `@MS-2.1`; full backend and admin suites; cross-tenant regression.

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln` and, in `apps/admin`, `npm test -- --run --coverage`, `npm run e2e`, `npm run lint` and `npm run typecheck` pass with 0 failed; BE-T-194 is among the tests run.

## Out of scope (moves to a later batch)
- Sales (MS-2.2)

## Definition of done
Built, reviewed and tested within the batch budget; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
