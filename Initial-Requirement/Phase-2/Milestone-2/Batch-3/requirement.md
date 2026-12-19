# WB-2.2.3: Payments and receivables

**Milestone:** MS-2.2 (Sales invoicing) | **Phase:** PH-2 | **Day:** 3 | **Status:** DONE 2026-12-18 | **Points planned:** 6 (sized 7 below) | **Budget:** 90% of the day
**Planned date:** 2026-12-21

## Goal
Payments from customers are recorded and set against invoices, each customer's ledger and the receivable ageing are visible, the year's turnover adds up, and a phone can upload invoices made offline.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| REQ-044, §4.10 | Receipts: full, partial or advance with mode (cash, UPI, card, bank, cheque); allocation to open invoices; a cash bill records its receipt automatically (OQ-80) | M |
| REQ-044 | Customer ledger and receivable ageing | M |
| §4.21 (turnover groundwork for REQ-086) | Turnover so far in the financial year, B2B and B2C | S |
| REQ-146, §14.4 | Offline invoice sync endpoint: queue in, accepted, rejected or conflict per invoice, final number on the server, device time kept | M |

## Size
7 points against 6 planned. First carry-over candidate: the turnover read (nothing in MS-2.2 depends on it).

## Depends on
WB-2.2.2. WB-2.2.1: invoices, due dates, `sales_invoices.client_id`/`device_created_at`, the create service (the sync calls it). MS-2.1: payment, allocation and ageing patterns (`SupplierBalance`, `PayableAgeing`).

## Deliverables
- Database: `customer_receipts`, `receipt_allocations` (append-only). Migration `Ms22Receivables`.
- API: receipts (create with allocations, list, view, settle from advance); customer ledger; receivable ageing; sales turnover; `syncSalesInvoices`. Invoice create accepts `payment` for cash bills.
- Screens: receipt form and list (from the invoice view and the customer page), "Settle invoices from advance", customer ledger tab, receivable ageing page, turnover card on the sales list; invoice view shows "Created on device" for synced invoices.
- Jobs, integrations: -

## Acceptance criteria
- Given an invoice of 5,000 and a UPI payment of 2,000, when the customer ledger opens, then 3,000 is outstanding with the payment shown by mode (REQ-044 AC 1).
- Given invoices overdue by 10 and 45 days, when receivable ageing opens, then each falls in its age bucket (1–30 and 31–60) (REQ-044 AC 2).
- Given a cash bill, when it is saved, then a receipt for the full amount exists and nothing is outstanding.
- Given an advance of 3,000, when a later invoice of 2,000 is settled from it, then the invoice is paid and 1,000 advance remains.
- Given a queue of three invoices where one would make stock negative, when it syncs, then two are accepted with final numbers and one is returned as a conflict (REQ-146 AC 1).
- Given the same queued invoice uploaded twice, when both arrive, then one invoice exists (REQ-146 AC 2).
- Given an accepted offline invoice, when viewed, then it shows both the server time and the device time (REQ-146 AC 3).

## Tests
- Balance and ageing unit tests; allocation concurrency and idempotency integration tests; sync tests (order, conflict, replay, device-time limits); cross-tenant cases; UI component tests; one E2E journey.

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-2.2.3"` runs at least one test for every backend test ID the specs assign to this batch, with 0 failed and 0 skipped; in `apps/admin`, `npm test -- --run`, `npm run e2e -- --grep @WB-2.2.3` (journey "part payment, advance and the customer ledger"), `npm run lint` and `npm run typecheck` pass with 0 failed; the architecture tests pass. A filter that matches no test counts as a failure. Backend test IDs (each needs at least one test with `[Trait("Batch","WB-2.2.3")]`): BE-T-210, BE-T-211, BE-T-212, BE-T-213, BE-T-214, BE-T-215, BE-T-216, BE-T-217. Admin tests: UI-T-105, UI-T-106.

## Scope items
TS-032; BE-088, BE-089, BE-090; UI-079, UI-080; SEC-BE-026, SEC-BE-027, SEC-BE-029, SEC-UI-011 (parts). Migration: `Ms22Receivables`.

## Out of scope (moves to a later batch)
- Cash refunds, cheque clearing, bank reconciliation (Release 2); the turnover tracker with brought-forward amounts and popups (WB-3.4.1); the app's offline queue and screens (PH-6); payment reminders to customers (WB-2.3.4).

## Definition of done
Built, reviewed and tested within the batch budget; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
