# WB-1.2.3: Razorpay payments and platform administration

**Milestone:** MS-1.2 (Subscriptions and platform administration) | **Phase:** PH-1 | **Day:** 3 | **Status:** DONE 2026-11-30 07:47 | **Points planned:** 8 | **Budget:** 90% of the day

## Goal
Companies pay subscriptions online through the platform's own Razorpay; the Super Admin has the platform dashboard and reports, announcements, global categories, settings, activity log and company offboarding.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| §3.2, §9 #25 | Online subscription payment through the Super Admin's Razorpay: order, checkout, webhook with signature check, retry of failed payments, renewal on success | M |
| §3.3 | Platform dashboard (total companies, active vs expired, revenue by plan, new signups, expiring soon); platform reports (revenue, churn, plan distribution) | M |
| §3.3 | Global announcements and maintenance notices shown to all companies | S |
| §3.3, §4.2 | Global category master with compliance profile (Food: FSSAI fields; Packaged: Legal Metrology fields; Other) | S |
| §3.3 | Platform settings: email, SMS and WhatsApp providers, storage, default tax templates, bank verification API settings; keys encrypted and masked | S |
| §3.3 | Super Admin activity log view; company offboarding: export all company data, delete after the agreed retention period | S |

## Depends on
WB-1.2.2 (invoices, payments, platform settings table), WB-1.2.1 (database roles), WB-1.1.3 (audit log).

## Deliverables
- Database: `webhook_events`, `secret_values`, `announcements`, `announcement_dismissals`, `compliance_profiles`, `global_categories`, `offboarding_requests`.
- API: Razorpay order and webhook; dashboard and reports; announcements; global categories; settings; activity log; offboarding.
- Screens: Company Admin pay-now and invoices; Super Admin dashboard, announcements, global categories, settings, activity log, offboarding.
- Jobs, integrations: Data export job (zip of CSV and files); deletion after retention.

## Acceptance criteria
- Given a renewal, when payment succeeds and the webhook arrives with a valid signature, then the invoice is marked paid and the subscription is extended.
- Given a webhook with a wrong signature, when it arrives, then it is rejected and logged.
- Given a maintenance notice, when any Company Admin signs in, then it is shown until dismissed.
- Given a company marked for offboarding, when the export finishes, then the Super Admin can download it, and deletion happens only after the retention date.

## Tests
- Webhook signature, replay and amount tests
- Dashboard query tests
- Secret store tests
- Offboarding export and purge tests with a fake clock

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-1.2.3"` runs at least one test for each of BE-T-083 to BE-T-089 and BE-T-131 to BE-T-133, with 0 failed and 0 skipped; then, in `apps/admin`, `npm test -- --run` and `npm run e2e -- --grep @WB-1.2.3` pass with 0 failed. A filter that matches no test counts as a failure. The Razorpay test-mode checkout is a separate manual check (BE-M-001) and is never reported as passed by automation.

## Out of scope (moves to a later batch)
- Store payments for customers (Phase 4)
- Support tickets (Release 2)

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
