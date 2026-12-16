# WB-2.1.4 test results (2026-12-16)

Tree: uncommitted (with WB-2.1.3 and earlier), base 214221c. Verdict: **PASS**. The "Done when" check passes. No product code was changed by this check; no test was added (none was missing).

## 1. "Done when" check
| Part | Result |
|------|--------|
| `dotnet test Kalgee.sln --filter "Batch=WB-2.1.4"` | PASS: 18 unit + 16 integration, 0 failed, 0 skipped. The architecture project has no test with this trait (expected, it holds only rules) |
| Test IDs BE-T-186 to BE-T-193 | Each has at least one test: 186 (unit `PayablesRulesTests`), 187/190/191 (`SupplierPaymentTests`), 188/189 (`DebitNoteTests`), 192/193 (`PayableReadTests`) |
| Architecture tests | PASS, 13/13 |
| `dotnet format Kalgee.sln --verify-no-changes` | PASS |
| admin `npm test -- --run` | PASS, 568 tests in 54 files |
| admin `npm run e2e -- --grep @WB-2.1.4` | PASS, 1/1 ("partial payment, advance and a purchase return", `e2e/purchasing.spec.ts`) |
| admin `npm run lint`, `npm run typecheck` | PASS |
| UI-T-095, UI-T-096, UI-T-097 | Exist in `src/features/purchasing/payables.test.tsx` and pass |
| Regression `Batch=WB-2.1.3` + `Batch=WB-2.1.2` (one combined run) | PASS: 7 unit + 17 integration, 0 failed, 0 skipped |

Not run here: the full `dotnet test Kalgee.sln` and the full E2E suite (only the batch-scoped runs asked for).

## 2. Acceptance criteria (batch WB-2.1.4)
| Criterion | Result | Asserted by |
|-----------|--------|-------------|
| AC-1: bill 10,000, payment 4,000, ledger shows 6,000 outstanding | PASS | BE-T-187/190 `APartialPayment_LeavesTheRestOutstanding_OnTheBillAndInTheLedger`, UI-T-096 (4,000 on 10,000 leaves 6,000), E2E `@WB-2.1.4` |
| AC-2: return of 5 units: stock falls by 5, supplier balance reduced | PASS | BE-T-188 `AReturn_TakesStockFromTheBilledLot_ReversesTheTaxAtTheBillsRates_AndReducesTheBalance`, UI-T-095, E2E |
| AC-3: return larger than the lot is refused, nothing changes | PASS | BE-T-189 `AReturnLargerThanWhatIsLeftInTheLot_IsRefused_AndNothingChanges`, UI-T-095 (line error, nothing saved) |
| AC-4: advance set against a later bill, both balances right | PASS | BE-T-191 `AnAdvance_IsSetAgainstALaterBill_AndWhatIsLeftIsTheSuppliersCredit`, UI-T-096 (bill 0, 2,000 advance left), E2E |

Also covered: concurrency (`TwoReturnsOfTheLastStockOfALot_GiveExactlyOne_AndTheStockIsNeverNegative`, `TwoPaymentsForTheLastOfABill_GiveExactlyOne`), ageing buckets and ledger opening balance and paging (BE-T-192/193), bill PDF (`TheBillPdf_ShowsTheStoredFigures_PerSupply_AsAnAttachment`), contract test `PayableOperations_MatchTheContract`, cross-tenant suite and offboarding export/purge extended to the new tables, UI-T-097 (ledger, 367-day range refused).

## 3. WB-2.1.3 leftovers
| Item | Result |
|------|--------|
| F2: BE-T-183 "PDF the bill" assertion | CLOSED: `ASavedBill_KeepsItsRates_WhenTheProductChanges` now reads the bill PDF and asserts "6% 6.00 + 6% 6.00", 112.00, HSN 2106 and no "9%" (passes in the WB-2.1.3 regression run) |
| F4: billed quantity on the PO and GRN views has a UI test | CLOSED: UI-T-094 in `bills.test.tsx` asserts the Billed column (40 ordered and received, 15 billed) |

## 4. Not run, not in scope of this check
Coverage numbers, security scans (secret scan, Semgrep, osv, npm audit, dotnet vulnerable packages), run kit and smoke were not part of this request. They are pending for the batch close-out. Smoke: pending for the developer (`start.cmd`, then `smoke.cmd`).

## 5. Findings
None new. No defect logged.

## 6. Manual checks for the developer
None are defined for this batch.
