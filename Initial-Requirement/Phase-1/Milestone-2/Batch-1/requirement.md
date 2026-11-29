# WB-1.2.1: Database least privilege, plans and subscription lifecycle

**Milestone:** MS-1.2 (Subscriptions and platform administration) | **Phase:** PH-1 | **Day:** 1 | **Status:** DONE 2026-11-29 17:52 | **Points planned:** 8 | **Budget:** 90% of the day

## Goal
The API runs with a database role that cannot change the schema or rewrite the audit trail; the Super Admin defines plans and runs each company's subscription through its whole life, with automatic expiry and suspension.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| SEC-BE-009 | Non-owner database role: the API connects with data rights only, migrations run as the owner; built first, as its own change with its own security review | M |
| §3.2, §9 #24 | Two plan types (Inventory Panel only; Inventory Panel + eCommerce Website), each with weekly, monthly and yearly plans: price, cycle, trial days, limits (staff, products, orders per month, eCommerce on/off, modules) | M |
| §3.2 | Assign, upgrade, downgrade, renew, pause and cancel a company's plan; start and end dates, grace period | M |
| §3.2 | Background jobs: auto-expiry and auto-suspension after the grace period; company status follows | M |

## Depends on
WB-1.1.4 (companies, status).

## Deliverables
- Database: Database roles and grants; `plans`, `plan_cycles`, `subscriptions`, `subscription_events`, `job_runs`.
- API: Plans; subscription actions; subscription history per company.
- Screens: Super Admin: plan list and form, company subscription panel with actions and history.
- Jobs, integrations: In-process job runner with the expiry job.

## Acceptance criteria
- Given a monthly plan ending today with 3 grace days, when the daily job runs on day 4 after the end, then the company becomes Suspended and its users cannot sign in.
- Given an upgrade mid-cycle, when it is saved, then the new limits apply at once and the change is in the history.
- Given the running API's database user, when it tries to create a table, or to update or delete an audit row, then the database refuses.

## Tests
- Database role tests (as the API user)
- Lifecycle state machine unit tests
- Job tests with a fake clock
- Mocked browser journey: assign plan, upgrade, renew

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-1.2.1"` runs at least one test for each of BE-T-076 to BE-T-078 and BE-T-123 to BE-T-126, with 0 failed and 0 skipped; then, in `apps/admin`, `npm test -- --run` and `npm run e2e -- --grep @WB-1.2.1` pass with 0 failed. A filter that matches no test counts as a failure.

## Out of scope (moves to a later batch)
- Coupons on plans (Release 2)
- Invoices (WB-1.2.2), online payment (WB-1.2.3)

## Definition of done
Built, reviewed and tested within the batch budget; the "Done when" check passes; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
