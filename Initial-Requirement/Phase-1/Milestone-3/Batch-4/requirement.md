# WB-1.3.4: Integration: company setup and masters (milestone demo)

**Milestone:** MS-1.3 (Company setup and master data) | **Phase:** PH-1 | **Day:** 4 | **Status:** DONE 2026-12-06 09:10 | **Points planned:** 5 | **Budget:** 90% of the day

## Goal
A new company is fully set up from zero (settings, Master Configuration, tax, masters by import); regression and demo.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| MS-1.3 | End-to-end company setup journey including imports | M |
| regression | Regression of MS-1.1 and MS-1.2; fixes | M |
| calibration | Milestone-end recalibration | S |

## Depends on
WB-1.3.1 to WB-1.3.3.

## Deliverables
- Database: —
- API: —
- Screens: Demo script `docs/demo/MS-1.3.md`.
- Jobs, integrations: —

## Acceptance criteria
- Given the demo script, when followed, then every step works without manual fixes.

## Tests
- End-to-end milestone journey
- Regression suite
- Smoke

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln` passes with 0 failed and 0 skipped, including BE-T-104, BE-T-148 over every MS-1.3 table and the cross-tenant suite BE-T-073 to BE-T-075 over the new routes; in `apps/admin`, `npm test -- --run --coverage`, `npm run lint`, `npm run typecheck` and `npm run e2e` (all tags, including UI-T-044 `@WB-1.3.4`) pass with 0 failed, with no serious or critical axe finding on the MS-1.3 screens in light and dark at 375 and 1280 px; the live J-7 journey and `run/smoke.ps1` pass on a throwaway database; every step of `docs/demo/MS-1.3.md` is covered by a step of BE-T-104 or J-7 (AC #1). Then `make-plan.ps1 -Action close` and `node .dev-pipeline/redate.mjs` run for the recalibration.

## Out of scope (moves to a later batch)
- New features

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
