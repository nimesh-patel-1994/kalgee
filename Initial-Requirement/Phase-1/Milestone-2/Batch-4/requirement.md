# WB-1.2.4: Integration: subscriptions and platform (milestone demo)

**Milestone:** MS-1.2 (Subscriptions and platform administration) | **Phase:** PH-1 | **Day:** 4 | **Status:** DONE 2026-11-30 09:40 | **Points planned:** 6 | **Budget:** 90% of the day

## Goal
Trial → active → expiring → expired → suspended works with jobs, limits block correctly, payments renew subscriptions, the History panel names every id, and the demo is ready.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| MS-1.2 | End-to-end subscription journey with a fake clock; payment renewal; limit enforcement across modules built so far | M |
| MS-1.1 regression | Regression of the access milestone; fixes from review | M |
| calibration | Milestone-end recalibration and re-size of the batches not yet started | S |
| BUG-004 | History panel: name the company, admin-role and photo ids that still appear unnamed | S |

## Depends on
WB-1.2.1 to WB-1.2.3.

## Deliverables
- Database: —
- API: Audit entries carry names for referenced ids.
- Screens: Demo script `docs/demo/MS-1.2.md`; names in the History panel.
- Jobs, integrations: —

## Acceptance criteria
- Given the demo script, when followed, then every step works without manual fixes.
- Given a history entry that refers to a company, admin role or photo, when the panel opens, then a name is shown, not an id.

## Tests
- End-to-end milestone journey
- Regression suite
- Smoke

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln` and, in `apps/admin`, `npm test -- --run` and `npm run e2e` pass with 0 failed (BE-T-090, BE-T-134 and journey J-6 among them); the live J-6 journey and `run/smoke.ps1` pass on a throwaway database.

## Out of scope (moves to a later batch)
- New features

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
