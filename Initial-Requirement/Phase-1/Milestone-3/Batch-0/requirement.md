# WB-1.3.0: Slate theme, light and dark, required fields

**Milestone:** MS-1.3 (Company setup and master data) | **Phase:** PH-1 | **Day:** before day 1 | **Status:** DONE 2026-12-05 15:58 | **Points planned:** 7 | **Budget:** 90% of the day

## Goal
The Admin Panel has the Slate look in light and dark, and required fields are clearly marked, before the MS-1.3 screens are built.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| REQ-148 | Slate colours for both themes and the theme switch | M |
| REQ-148 | Shared components, shell and menu restyled | M |
| REQ-149 | Required marks and highlight on existing forms | M |
| REQ-148, REQ-149 | Tests in both themes | S |

## Depends on
MS-1.2.

## Deliverables
- Screens: all existing admin screens in the new theme; theme switch; required-field marks. UI-060 to UI-063.
- Database, API, jobs: none.

## Acceptance criteria
- See REQ-148 and REQ-149.

## Tests
- UI-T-061 to UI-T-066, plus the existing unit and browser suites.

## Done when (automated check)
In `apps/admin`: `npm run lint`, `npm run typecheck`, `npm test -- --run --coverage`, `npm run build` and the Playwright suite pass.

## Out of scope
Dashboard figures, chart and search box shown in the preview; the storefront; the mobile app.

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out. Anything unfinished is CARRIED-OVER with the developer's OK.
