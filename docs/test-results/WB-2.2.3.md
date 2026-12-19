# WB-2.2.3 test results (2026-12-18)

Tree: branch `feature/ms-2.2-sales`, uncommitted WB-2.2.3 work on top of 2c853a5. Verdict: **PASS**. Every Done-when check passes, every testable acceptance criterion passes, and the live journey through the real API and admin passed with the amounts checked to the paisa. No product code and no git state changed; the only file edited besides this one is `apps/admin/e2e-live/sales.live.spec.ts` (extended).

## 1. Runs
| Check | Result |
|-------|--------|
| `dotnet build Kalgee.sln -warnaserror --no-incremental` | PASS: 0 warnings, 0 errors |
| `dotnet format Kalgee.sln --verify-no-changes` | PASS |
| Architecture tests | PASS: 13 |
| Unit tests | PASS: 450 |
| Integration tests, full run | 701 tests: 696 passed, **5 failed**, 0 skipped (1 h 4 min) |
| Rerun of the classes with those failures, alone | PASS: 45 of 45 (OffboardingTests, OffboardingGuardTests, HealthTests, DashboardTests, PurchaseOrderTests), so every test passed at least once |
| `dotnet test Kalgee.sln --filter "Batch=WB-2.2.3"` | PASS: 25 unit + 17 integration, 0 failed, 0 skipped (the architecture project has no test of the batch; the filter matches in the other two) |
| admin `npm run lint`, `npm run typecheck` | PASS (token contrast: 30 pairs) |
| admin `npm test -- --run --coverage` | PASS: 637 of 637 in 57 files |
| admin `npm run e2e` (whole mocked suite) | PASS: 183 of 183, including `@WB-2.2.3 part payment, advance and the customer ledger` light and dark at 375 and 1280 px with axe |
| Live journey, real API and admin (section 3) | PASS: 1 of 1, Chrome (Edge project not run) |

Failures of the full backend run, all passing alone and none in this batch's code: four with "Npgsql: The operation has timed out" while the test database was being created (1 ms into the test: `OffboardingTests.FailedExport_BlocksTheDeletion_UntilItIsCancelledAndStartedAgain`, `OffboardingGuardTests.AChangeDuringOffboarding_IsRefused(invoice-issue)`, `HealthTests.Health_DatabaseUp_Returns200Healthy`, `DashboardTests.FiguresOutsideTheAllowedRanges_AreRefused(revenue)`), and `PurchaseOrderTests.Numbers_AreOneSeriesPerFinancialYear_WithoutDuplicatesOrUseByARollback` (a request answered 504 after 50 s). Same pattern of load timeouts as in earlier batches.

Backend scenarios: BE-T-210 (`ReceivableRulesTests`), BE-T-211, 212, 213 (`CustomerReceiptTests`), BE-T-214, 215 (`ReceivableReadTests`), BE-T-216, 217 (`SalesSyncTests`) all exist with `Batch=WB-2.2.3` and pass. UI-T-105 and UI-T-106 (`receipts.test.tsx`) pass.

## 2. Coverage
| Area | Measured | Target |
|------|----------|--------|
| Admin (no numeric target) | statements 90.86%, branches 83.03%, functions 90.14%, lines 93.87%; `features/sales` 91.95 / 85.15 / 91.28 / 94.76 | - |
| Backend Domain and Application | NOT MEASURED in this run (the hour-long run was not repeated with a collector); last measured 97.2% and 96.2% (WB-2.2.2), targets 80% | - |

Lowest in the batch's UI: `ReceiptPage.tsx` 75.5% statements (lines 35-36, 45, 68, 150: the error branches of "Settle from advance").

## 3. Live journey
`apps/admin/e2e-live/sales.live.spec.ts`, extended (same single test, now also `@WB-2.2.3`). Throwaway compose project `kalgeeverify223` (PostgreSQL port 55433, Mailpit 51026 and 58026), API on 5155, admin dev server on 5183, generated credentials for the Super Admin, passwords, master key and database; the account in `CLAUDE.local.md` was not used. Containers, volume and network of the project were removed, the admin server was stopped, the API was stopped by the spec. `kalgee-dev-*` untouched. A stopped container `heuristic_visvesvaraya` (a PostgreSQL image, exited 4 days ago) was already there and is not mine.

Stock 13 and a price of 100 each with 12% GST at the start of the new steps, so the criteria's 5,000 / 2,000 / 3,000 are scaled down; the same logic is exercised. Checked by hand against what the screens and API returned:

| Step | Hand calculation | Observed |
|------|------------------|----------|
| Customer terms 30 days; credit invoice A, 5 units | 500.00 + IGST 60.00 = 560.00 | INV 3 560.00, outstanding 560.00 |
| Part payment 200.00 by UPI set against A, from the invoice | 560 - 200 = 360.00 | outstanding 360.00; Receipts table shows UPI and 200.00; RCT 2 |
| Cancel A, which has a payment set against it | refused | "A receipt has been set against the invoice, so it cannot be cancelled."; A unchanged |
| Credit invoice B, 2 units | 200 + 24 = 224.00 | INV 4 224.00 |
| Advance 500.00 by bank, no allocation; settle B 224.00 from it | advance 500 - 224 = 276.00 | "Advance after saving: 500.00", then "Advance available: 276.00", set against invoices 224.00, B outstanding 0.00, A still 360.00 |
| Cash bill, 1 unit, paid in cash; same-day cancel from the screen | 100 + 12 = 112.00; stock 6 -> 5 -> 6 | receipt for 112.00, outstanding 0.00; cancel possible from the invoice screen; its receipt (RCT 4) shows Void; stock back to 6 |
| Customer ledger (screen and API) | opening 0; INV 2 cancelled 0; A +560; UPI -200 (360); B +224 (584); bank -500 (84) | rows and running balances exactly these; closing 84.00; mode shown as UPI and Bank |
| Receivable ageing today | A 360.00 not due; unallocated credit 276.00; net 360 - 276 = 84.00 | `[360, 0, 0, 0, 0, 276, 84]` for the customer and the totals row |
| Ageing as of later dates (A due today + 30) | 30 days on: not overdue; +40: 10 days; +75: 45 days; +100: 70 days; +130: 100 days | 360.00 in not due, 1-30, 31-60, 61-90 and over 90 respectively; unallocated 276 and net 84 throughout |
| Turnover without GST, before sync | B2B 500 + 200 = 700; B2C 200 (INV 1); cancelled bills excluded; total 900 | card and API: 700.00, 200.00, 900.00 |
| Sync request 1, stock 6: [c1 2 units, device time 3 days old], [c2 3 units, 1 hour old], [c3 5 units], [c1 again] | c1 224.00, c2 336.00 accepted; c3 over the 1 left; duplicate answers like c1 | accepted INV 6, accepted INV 7, conflict `insufficient-stock` with no number, fourth result names the same invoice and number as the first; device time returned equals the time sent; `createdAt` is the server's |
| Sync request 2: c1 replay, a device time 10 days old, one 10 minutes ahead | replay returns the first result; the other two refused | accepted INV 6 again; both `rejected` with `device-time-out-of-range`; no numbers used |
| Two simultaneous requests for the last unit (clientId c6) | one invoice | one accepted; a later replay returns INV 8 |
| Invoice list through the API | INV 1 to 8 once each; `source` sync on 6, 7, 8 | exactly that |
| Synced invoice INV 6 | grand total 224.00, outstanding 0.00 (cash receipt), device time kept, device reference shown | API and screen ("Created on device", "device reference DEV-...") agree; stock on hand 0 |
| Turnover after sync | B2B 700; B2C 200 + 200 + 300 + 100 = 800; total 1,500 | card and API: 700.00, 800.00, 1,500.00; credit notes 0; the months add up to 1,500 |
| Ledger after sync | unchanged 84.00 | 84 |

axe on the new states (invoice with no payment, payment form with allocation, payment page, invoice with part payment, advance after settling, payment list with a void receipt, customer ledger, receivable ageing, list with turnover and months, synced invoice): 0 violations. No 5xx during the run.

Limits of this run:
- Overdue invoices of 10 and 45 days could not be created in a live company (an online invoice cannot be dated before the series' last one, and sync only accepts a device time up to 7 days old), so the buckets were checked with the ageing endpoint's `asOf` date, which gives the same days past due. The receivable ageing screen has no date picker, so the buckets were not looked at on screen; the screen shows today's buckets (all not due). BE-T-214 covers real 10 and 45 days with a fake clock.
- Receipts through the API with the same idempotency key twice and parallel receipts for the last amount are asserted in BE-T-213 only, not live.
- Chrome only for the live run.

## 4. Acceptance criteria
| Criterion (requirement.md order) | Result | Asserted by |
|----------------------------------|--------|-------------|
| 1 Invoice 5,000, UPI 2,000: 3,000 outstanding, payment shown by mode (REQ-044 AC 1) | PASS | BE-T-211, UI-T-105, e2e, live (560 / 200 / 360) |
| 2 Overdue 10 and 45 days fall in 1-30 and 31-60 (REQ-044 AC 2) | PASS | BE-T-210, BE-T-214, UI-T-106, live (through `asOf`, see limits) |
| 3 A cash bill saved: receipt for the full amount, nothing outstanding | PASS | BE-T-212, UI-T-105, e2e, live; cancel on its day also live |
| 4 Advance 3,000, later invoice 2,000 settled from it: paid, 1,000 left | PASS | BE-T-213, UI-T-105, e2e, live (500 / 224 / 276) |
| 5 Queue of three, one making stock negative: two accepted with final numbers, one conflict (REQ-146 AC 1) | PASS | BE-T-216, live |
| 6 Same queued invoice uploaded twice: one invoice (REQ-146 AC 2) | PASS | BE-T-216, BE-T-217 (25 racing iterations), live (in one request, across requests, and racing) |
| 7 Accepted offline invoice shows server time and device time (REQ-146 AC 3) | PASS | BE-T-216, UI-T-106, live |

## 5. Findings (none blocks)
- The plan must include the module "Customer receipts" for a company to see Customer payments, Receivable ageing and the customer's Ledger tab. The first live run failed on this because the spec's plan left it out; the spec now ticks it. Not a defect (modules are explicit per plan), but worth a line in the client guide or the plan template so a new plan does not hide payments.
- The live spec still asserts the screens only for today's ageing; if the client wants to see the age buckets on screen, an "as of" date on the Receivable ageing page would allow it (API already supports it).

## 6. Security, run kit, smoke
| Check | Result |
|-------|--------|
| `npm audit` and `npm audit --omit=dev` (admin) | PASS: 0 vulnerabilities |
| `dotnet list Kalgee.sln package --vulnerable --include-transitive` | PASS: none |
| `run/secret-scan.ps1` | PASS: nothing found |
| Semgrep | NOT RUN (`pip install semgrep`) |
| osv-scanner | NOT RUN (`winget install Google.OSVScanner`) |
| gitleaks | NOT RUN (`winget install Gitleaks.Gitleaks`) |
| SEC-BE-026, SEC-BE-027, SEC-BE-029, SEC-UI-011 (this batch's parts) | PASS through BE-T-211 to BE-T-217 (cross-tenant cases, permission 403, idempotency, sync access) and the live run |
| Run kit (`make-run-kit.ps1 -CheckOnly`, `start.ps1 -DryRun`), smoke | Not re-run in this check (unchanged since WB-2.2.2; the smoke is pending for the developer: `start.cmd`, then `smoke.cmd`) |
| Terraform, mobile, Flutter | Not applicable |
