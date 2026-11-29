# WB-1.2.2: Plan limits, notifications and subscription invoices

**Milestone:** MS-1.2 (Subscriptions and platform administration) | **Phase:** PH-1 | **Day:** 2 | **Status:** DONE 2026-11-29 21:43 | **Points planned:** 8 | **Budget:** 90% of the day

## Goal
Plan limits are enforced and each company's API use is metered and fairly limited; the platform notifies users in-app and by email; the Super Admin issues GST invoices for subscriptions and records manual payments.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| §3.2 | Enforce limits: number of staff, products, orders per month, eCommerce on/off, enabled modules (menu and API) | M |
| §3.3 | API fair-use limits and usage metering per company, so one company cannot slow down the others | S |
| §7, §3.2 | Notification service: in-app notifications (bell, list, read state) and email; subscription expiry reminders to the Company Admin (in-app and email) | M |
| §3.2 | GST tax invoice for subscription fees issued by the Super Admin to each company (with company GSTIN), PDF, numbering | M |
| §3.2 | Record manual payments; payment history per company | S |

## Added after approval (developer, 2026-11-29, CHG-035)
Build with this batch (TS-008 step 5, BE-022; check UI-021 and its mock), each with an automated test:
- A start date after the company's today is refused (400 on startDate).
- The Super Admin may manually suspend a company already suspended by its subscription; renewal or payment then does not lift it.
- Manual reactivation of a company with a paused subscription sets it to active.

## Depends on
WB-1.2.1 (plans, subscriptions, job runner). The invoice uses the platform's own GST settings, created here; company tax setup comes in WB-1.3.2.

## Deliverables
- Database: `usage_counters`, `notifications`, `notification_preferences`, `platform_settings` (billing), `document_sequences`, `subscription_invoices`, `subscription_payments`.
- API: Limit checks as a shared service; rate limiting; notifications; invoices, PDF and manual payments.
- Screens: Notification bell and preferences; limit-reached messages; Super Admin billing (billing settings, invoices, manual payment, history).
- Jobs, integrations: Reminder job (7, 3 and 1 days before expiry); renewal invoice job.

## Acceptance criteria
- Given a plan with 5 staff, when the Company Admin creates the 6th staff user, then it is refused with the limit and an upgrade hint.
- Given a company over its request rate, when it calls again, then it receives 429 while other companies are unaffected.
- Given a subscription expiring in 3 days, when the reminder job runs, then the Company Admin gets an in-app and an email reminder.
- Given an unpaid subscription invoice, when the Super Admin records a manual payment, then the invoice is paid, the subscription is extended to the invoiced period and the payment appears in the company's history.

## Tests
- Limit service tests
- Rate limit test across two companies
- Reminder job test
- Invoice numbering and tax tests
- PDF text test

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-1.2.2"` runs at least one test for each of BE-T-079 to BE-T-082 and BE-T-127 to BE-T-130, with 0 failed and 0 skipped; then, in `apps/admin`, `npm test -- --run` and `npm run e2e -- --grep @WB-1.2.2` pass with 0 failed. A filter that matches no test counts as a failure.

## Out of scope (moves to a later batch)
- SMS and WhatsApp channels (Phase 2)
- Online payment (WB-1.2.3)

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
