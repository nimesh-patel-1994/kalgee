# WB-2.1.5 test results (2026-12-16)

Tree: uncommitted (with WB-2.1.4 and earlier), base 214221c. Verdict: **FAIL** on one item: `npm run lint` reports 1 error (D1 below, a one-line lint fix in a test file). Everything else in the "Done when" check passes. No product code was changed by this check; no test was added (none was missing).

## 1. "Done when" check
| Part | Result |
|------|--------|
| `dotnet test Kalgee.sln` (full, Docker running) | PASS: 398 unit + 13 architecture + 655 integration = 1,066 passed, 0 failed, 0 skipped (integration 32 m 59 s). No DB timeout occurred, so no individual rerun was needed |
| BE-T-194 ran | PASS: in the full run (trx lists `PurchasingJourneyTests.Journey_AnOrderIsApproved_Received_Billed_Paid_Returned_AndTheBooksReconcile`, Passed) and alone with `--filter "Batch=WB-2.1.5"` (1 passed) |
| `dotnet format Kalgee.sln --verify-no-changes` | PASS (no output) |
| `dotnet build Kalgee.sln -warnaserror` | PASS: 0 warnings, 0 errors |
| admin `npm test -- --run --coverage` | PASS: 569 tests in 54 files. Coverage: statements 90.67%, branches 82.63%, functions 89.89%, lines 93.74% |
| admin `npm run e2e` (whole mocked suite) | PASS: 171 passed, 0 failed (5.4 min). Includes the `@MS-2.1` tests: `journey-purchasing.spec.ts` (J-9) and `purchasing-a11y.spec.ts` (axe, light/dark at 375 and 1280 px), plus the other a11y specs |
| admin `npm run typecheck` | PASS |
| admin `npm run lint` | **FAIL**: 1 error, see D1 |
| Live e2e | Not run (done earlier, as instructed) |

## 2. Acceptance criteria (batch WB-2.1.5)
| Criterion | Result | Asserted by |
|-----------|--------|-------------|
| AC-1: the demo script can be followed without manual fixes | PASS (automated parts), MANUAL PENDING (the hand run) | `docs/demo/MS-2.1.md` exists (86 steps, 18 sections, covers alert, order, approval, reject and cancel, two receipts, scan and photo, bill and direct bill, payments, return, ledger, ageing, PDF, rights, second company, sample data, "if something fails"). Its flow is run by BE-T-194 (HTTP) and `@MS-2.1` J-9 (mocked UI); the live J-9 run was done earlier. Following it by hand is the developer's check (section 4) |
| AC-2: stock on hand, ledger and supplier balance reconcile | PASS | BE-T-194 `ReadTheBooksAsync`: on hand equals the sum of movements and the stock ledger for both items, supplier balance 5,465 - 4,000 - 288.75, ledger closing balance and last row, bill outstanding, ageing net = outstanding - unallocated credit |
| AC-3: two companies, neither sees the other's purchase records | PASS | BE-T-194 `CompanyBSeesNothingAsync` (every purchasing list empty for company B, ageing empty, 404 on A's order, receipt, bill-draft, bill, PDF and ledger, A still sees its own); cross-tenant suite BE-T-073..075 inside the full run (all passed) |

## 3. Demo script numbers against `PurchasingJourneyTests.cs`
All match: PO 100 kg at 50 = 5,000; receipts 60 and 40 (`GRN/2627/00001`, `00002`), on hand 61 then 101; bill `PB/2627/00001` 60 x 55 = 3,300, 5% = 165, total 3,465, lot cost 55, latest price 55; direct bill `PB/2627/00002` 2,000 and sugar 20; payments 1,000 and 3,000 with 2,000 settled from the advance (1,000 left); debit note `DN/2627/00001` 275 + 13.75 = 288.75; flour 96, sugar 20; sums 5,465 / 4,000 / 288.75; supplier balance 1,176.25; bill one outstanding 2,176.25; bill two 0; ageing at +45 days: not due 0, 1 to 30 days 2,176.25, unallocated credit 1,000, net 1,176.25; ledger has 5 rows (2 bills, 2 payments, 1 debit note), opening 0; PDF holds `PB/2627/00001` and `3465.00`. Document numbers use `2627`. No difference found.

## 4. Findings
| ID | Severity | Finding |
|----|----------|---------|
| D1 | Low (blocks the "Done when") | `npm run lint` fails: `apps/admin/e2e-live/purchasing.live.spec.ts` line 86, `no-empty-pattern` (`test.afterEach(async ({}, info) => ...)`). The file is new and untracked. Fix: use `async (_fixtures, info)` or add the file's allowed disable. The builder must fix it; lint, then rerun. Nothing else is affected |

No other defect. Numbers in the demo script all agree with the journey test.

## 5. Manual checks for the developer
1. Follow `docs/demo/MS-2.1.md` by hand (`start.cmd`, the sample-data tool of section 2 step 4, then steps 1 to 86); fill the table in section 18.
2. CA review of the bill PDF layout (step 66) and of the debit note tax reversal at the bill's rate. Still open.
3. Device checks: none (no mobile app in this milestone; a keyboard-style scanner is typed with Enter).
4. Smoke (`start.cmd`, then `smoke.cmd`) is pending for the developer.

## 6. Not run, not in scope of this check
Security scans, secret scan, run kit check and the live e2e were not part of this request.

## 7. Re-check after the verdict (orchestrator, 2026-12-16)
- D1 fixed: `e2e-live/purchasing.live.spec.ts` line 86 now `async (_fixtures, info)`. `npm run lint` and `npm run typecheck` pass again. Final verdict: **PASS** (all of "Done when"). The hand run of the demo and the CA review stay with the developer.
