# WB-1.3.1: Company settings, Master Configuration and units

**Milestone:** MS-1.3 (Company setup and master data) | **Phase:** PH-1 | **Day:** 1 | **Status:** DONE 2026-12-05 20:31 | **Points planned:** 7 | **Budget:** 90% of the day

## Goal
The Company Admin sets up the company, switches modules and channels on and off from one Master Configuration table with keys stored safely, sees the subscription, and keeps units of measure.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| §4.16 | Company profile, logo, tax details, bank details, invoice template choice and numbering settings; alert thresholds and notification preferences; stock rules shown (FEFO fixed, no negative stock); RMC price basis | M |
| §4.16 | Master Configuration table with on/off toggles and key fields: messaging channels, store Razorpay keys, COD, custom domain, Production/RMC module, default company tax, CA contact and monthly CA on/off, salary in CA pack, Payroll on/off, eCommerce settings placeholder; a feature stays inactive until valid keys are saved | M |
| §4.16, §7.1 | Keys encrypted at rest and shown masked; access to them logged | S |
| §4.16 | Subscription view for the company: current plan, usage vs limits, renewal date, invoices | S |
| §4.2 | Units of measure with conversions (kg/g, litre/ml, pcs/box) | S |

## Depends on
WB-1.2.2 (limits, usage, invoices), WB-1.2.3 (secret store).

## Deliverables
- Database: `company_settings`, `master_configuration`, `units`, `unit_conversions`.
- API: Settings, Master Configuration, subscription view, units.
- Screens: Company settings tabs; Master Configuration table; subscription page; units.
- Jobs, integrations: —

## Acceptance criteria
- Given WhatsApp switched on without keys, when the Admin saves, then it stays inactive and says keys are needed.
- Given saved keys, when the settings page is reloaded, then only the last 4 characters are visible.
- Given 1 box = 12 pcs, when 2 boxes are converted, then the result is 24 pcs.
- Given a plan with 5 staff and 3 staff users, when the Company Admin opens the subscription page, then it shows 3 of 5 and the renewal date (REQ-059 AC 2).
- Given a staff user with every permission, when they open Master Configuration, then access is denied (REQ-060 AC 3).
- Given the company settings, when the stock rules are shown, then FEFO and "no negative stock" are visible and cannot be changed (REQ-059 AC 1).
- Given a saved bank account number, when the settings are read, then only its last 4 characters are returned and the stored value is encrypted.

## Tests
- Encryption and masking tests
- Toggle rules tests
- Unit conversion tests

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-1.3.1"` runs at least one test for each of BE-T-091, BE-T-092, BE-T-093, BE-T-096, BE-T-135, BE-T-136, BE-T-137, BE-T-138, BE-T-139 and BE-T-148 with 0 failed and 0 skipped; then, in `apps/admin`, `npm test -- --run` (UI-T-034, UI-T-035, UI-T-036, UI-T-039, UI-T-067, UI-T-068) and `npm run e2e -- --grep @WB-1.3.1` pass with 0 failed; `npm run lint` and `npm run typecheck` pass. A filter that matches no test counts as a failure. Acceptance criteria map: #1 BE-T-092 and UI-T-035; #2 BE-T-092 and UI-T-068; #3 BE-T-096 and UI-T-039; #4 BE-T-093 and UI-T-036; #5 BE-T-092 and UI-T-035; #6 BE-T-091 and UI-T-034; #7 BE-T-136 and UI-T-067.

## Out of scope (moves to a later batch)
- The providers themselves (messaging in Phase 2, store payments in Phase 4)

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
