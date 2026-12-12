# WB-1.4.4: Integration: products and stock (milestone demo and phase gate)

**Milestone:** MS-1.4 (Products and the stock engine) | **Phase:** PH-1 | **Day:** 4 | **Status:** DONE 2026-12-12 13:50 | **Points planned:** 6 | **Budget:** 90% of the day

## Goal
Products and stock work as one journey; Phase 1 is demonstrated and accepted at gate G-P; Phase 2 is re-planned with the measured points per batch.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| MS-1.4 | Journey: product setup → opening stock → adjustments with approval → valuation → alerts | M |
| Phase 1 regression | Full regression of Phase 1, cross-tenant suite, Hallmark audit, `/security-audit` scanners | M |
| §4.3, §7 | Barcode and QR generation and printing (labels); moved from WB-1.4.3 at G2 | S |
| calibration | Phase gate: calibration, re-plan Phase 2 in detail | S |

## Depends on
WB-1.4.1 to WB-1.4.3.

## Deliverables
- Database: —
- API: —
- Screens: Demo script `docs/demo/PH-1.md`.
- Jobs, integrations: —

## Acceptance criteria
- Given the Phase 1 demo script, when followed, then every step works and the developer accepts the phase.

## Tests
- Phase regression
- Smoke
- Security scanners

## Scope items (specs approved at G2 2026-12-06; re-size applied)
TS-020 (WB-1.4.4 detail); BE-061, BE-063, BE-070; UI-055, UI-056. Points planned: 6 (BE-061 and UI-055 moved from WB-1.4.3). Demo `docs/demo/PH-1.md`, data `docs/demo/data/PH-1/`.

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln` (whole suite, one run) passes with 0 failed and 0 skipped, including BE-T-122 (journey), BE-T-120 and BE-T-163 (barcodes, label PDF), BE-T-165 (PH-1 gate shortcuts), BE-T-073 (cross-tenant over every route), BE-T-074 (mobile readiness) and BE-T-012 (contract); the oasdiff check BE-T-075 against `docs/api-contract.approved.yaml` (replaced at this G2) reports no breaking change; in `apps/admin`, `npm test -- --run --coverage`, `npm run e2e` (UI-T-056, journey "print a barcode label" in `e2e/barcodes.spec.ts`, J-1 to J-8, including `@WB-1.4.4` J-8 mocked) and one live J-8 run on a throwaway database pass with 0 failed; axe has no serious or critical finding and Hallmark no Floor finding on all PH-1 screens in light and dark at 375 and 1280 px; `run/smoke.ps1` passes; the `/security-audit` scanners (gitleaks full history, Semgrep, osv-scanner, `dotnet list package --vulnerable --include-transitive` (incl. ZXing.Net and its licence, OQ-43), `npm audit --audit-level=high`) report no unaccepted high or critical finding. Acceptance criterion: the developer follows `docs/demo/PH-1.md` and accepts the phase (G-P, manual).

## Out of scope (moves to a later batch)
- New features
- Sweep of unlinked product-image uploads (files uploaded in the product form but never linked because the form was cancelled), shortcut(UI-045) from WB-1.4.1.

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
