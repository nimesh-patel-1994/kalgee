# WB-2.2.4 test results (2026-12-18)

Tree: branch `feature/ms-2.2-sales`, uncommitted WB-2.2.3 and WB-2.2.4 work on top of 2c853a5. Verdict: **PASS**. Every Done-when check passes, every acceptance criterion passes (tests and a live run through the real API and admin with every amount checked by hand), and the failures of the full backend run were environment failures that pass when rerun alone. Three low findings (section 5) do not block. No product code and no git state changed; the files written are this one and the new live spec `apps/admin/e2e-live/sales-returns.live.spec.ts`.

## 1. Runs
| Check | Result |
|-------|--------|
| `dotnet build Kalgee.sln -warnaserror --no-incremental` | PASS: 0 warnings, 0 errors |
| `dotnet format Kalgee.sln --verify-no-changes` | PASS |
| Architecture tests | PASS: 13 |
| Unit tests | PASS: 463 |
| Integration tests, full run (1 h 19 min) | 727 tests: 681 passed, **46 failed**, 0 skipped. All 46 are environment failures, see below |
| Rerun of every class with a failure, alone (ImportLifecycle, DatabaseRole, SecretStore, RequestLimit, all Subscriptions, TenantIsolation) | 166 of 167 passed; the one failure (`InvoiceApiTests.Renew_IssuesTheInvoiceOfTheRenewedPeriod...`, a PostgreSQL connection timeout 1 ms into the test) passed alone: 1 of 1. So every test passed at least once and none is in this batch's code |
| `dotnet test Kalgee.sln --filter "Batch=WB-2.2.4"` | PASS: 13 unit + 27 integration, 0 failed, 0 skipped (the architecture project has no test of the batch; the filter matches in the other two) |
| admin `npm run lint`, `npm run typecheck` | PASS (token contrast: 30 pairs); `eslint e2e-live` clean |
| admin `npm test -- --run --coverage` | PASS: 670 of 670 in 58 files |
| admin `npm run e2e` (whole mocked suite) | PASS: 187 of 187, including `@WB-2.2.4 credit note and a challan invoiced in part` light and dark at 375 and 1280 px with axe |
| Live journey, real API and admin (section 3) | PASS: 1 of 1, Chrome (Edge project not run), 1.7 min |

Failures of the full backend run: the first, `ImportLifecycleTests.AJobLeftRunning_IsTakenUpAtTheNextStart` ("The job did not become previewed", 51 s), and `DatabaseRoleTests.RolesScript_WithAnUnsafeRole...` (1 m 20 s) are load timeouts; after that the PostgreSQL container of the test fixture went into crash recovery (`57P03: the database system is in recovery mode`, `Npgsql: The operation has timed out`, a request body connection forcibly closed) and every test that needed a database after it failed in 1 ms: SecretStoreTests, RequestLimitTests, MilestoneJourneyTests, ManualPaymentTests, InvoiceApiTests, JobSchedulerTests, ExpiryJobTests, CompanyRateLimitTests, TenantIsolationTests (all outside this batch). Same pattern as the earlier batches' reports (WB-2.2.3: 5 load timeouts); this time the machine was also running the admin suites, the throwaway stack and the earlier live attempts. The suite takes 1 h 19 min on this machine and the fixture is fragile under load; worth giving the container more memory or running the sales and subscription groups apart.

Backend scenarios of the batch: BE-T-218 (`ReturnRulesTests`, `CreditNoteTests`), BE-T-219, BE-T-220 (`CreditNoteTests`), BE-T-221, BE-T-222 (`ChallanTests`), BE-T-223, BE-T-224 (`TaxSummaryTests`, `ReturnRulesTests`) all exist with `Batch=WB-2.2.4` and pass. UI-T-107, UI-T-108, UI-T-109 (`returns.test.tsx`) exist and pass. Architecture tests pass.

## 2. Coverage
| Area | Measured | Target |
|------|----------|--------|
| Admin (no numeric target) | statements 90.97%, branches 82.87%, functions 90.2%, lines 93.96%; `features/sales` 92.11 / 83.6 / 91.17 / 94.99 | - |
| Backend Domain and Application | NOT MEASURED (the hour-long run was not repeated with a collector); last measured 97.2% and 96.2% (WB-2.2.2), targets 80% | - |

## 3. Live journey
`apps/admin/e2e-live/sales-returns.live.spec.ts` (new, tag `@WB-2.2.4`), config `playwright.live.config.ts`. Throwaway compose project `kalgeeverify224` (PostgreSQL 55434, Mailpit 51027 and 58027), API on 5156, admin dev server on 5184, generated credentials for the Super Admin, the two company admins, the master key and the database; the account in `CLAUDE.local.md` was not used. The plan has the modules Customer receipts, Sales returns and Delivery challans besides the sales ones. Containers, volumes and networks of the project were removed, the dev server and the API were stopped (checked: no container, volume, network, port left); `kalgee-dev-*` untouched; the stopped container `heuristic_visvesvaraya` was already there and is not mine. Earlier attempts of the same spec failed on spec mistakes only (a tax-rate switch, a batch with zero stock not listed, line order, the final challan code) and were corrected; the run below is the one that passed in full.

Data: customer in Maharashtra (company in Gujarat, so IGST; payment terms 30 days); P1 "Masala Mix 300 g" 12 % at 33.33 with batches MM-E 6 and MM-L 6; P2 "Detergent 1 kg" 18 % at 125.50 with batches DT-E 8 and DT-L 8.

Invoice INV-1 (credit, B2B): 3 of P1 from MM-E and 4 of P2 from DT-E with a discount of 2.50 on the second line.

| Step | Hand calculation | Observed |
|------|------------------|----------|
| INV-1 line 1 | 3 x 33.33 = 99.99; IGST 12 % = 11.9988 -> 12.00; line 111.99 | batch MM-E, rate 33.33, taxable 99.99, IGST 12.00, line 111.99 |
| INV-1 line 2 | 4 x 125.50 = 502.00 less 2.50 = 499.50; IGST 18 % = 89.91; line 589.41 | batch DT-E, taxable 499.50, IGST 89.91, line 589.41 |
| INV-1 totals | taxable 599.49, IGST 101.91, sum 701.40, round-off -0.40, total 701.00 | exactly these; B2B, inter-state |
| Credit note 1 through the screen: 1 of each | L1 taxable 99.99/3 = 33.33, IGST 3.9996 -> 4.00; L2 taxable 499.50/4 = 124.875 -> 124.88, IGST 22.4784 -> 22.48; taxable 158.21, IGST 26.48, sum 184.69, round-off +0.31, total 185.00 | screen estimate 158.21 and 26.48; saved note B2B, inter-state, 158.21, 26.48, +0.31, 185; stock MM-E 3 -> 4, DT-E 4 -> 5 (the same batches, not MM-L or DT-L); invoice lines show returned 1 and 1 |
| Return of 3 of L1 when 2 are left | refused | 422 `return-exceeds-sold`; still 1 note, stock and returned quantities unchanged |
| Cancel an invoice with a credit note | refused | 422 `invoice-not-cancellable`: "A credit note has been raised against the invoice, so it cannot be cancelled."; the screen shows no Cancel button (finding F-1: no explanation) |
| Credit note 2 (API): 1 of L1 restocked, 1 of L2 damaged | same figures as note 1 | 158.21, 26.48, +0.31, 185; lines restocked true and false; MM-E 5, DT-E stays 5 |
| Credit note 3 through the screen takes the remainder: L1 1, L2 2 | L1 taxable 99.99 - 33.33 - 33.33 = 33.33, IGST 12.00 - 4.00 - 4.00 = 4.00; L2 taxable 499.50 - 124.88 - 124.88 = 249.74, IGST 89.91 - 22.48 - 22.48 = 44.95; taxable 283.07, IGST 48.95, sum 332.02, round-off -0.02, total 332.00 | saved note exactly these (lines 33.33 / 4.00 and 249.74 / 44.95); the screen estimate was 283.08 and 48.96 (finding F-2); stock MM-E 6, DT-E 7 (3 of the 4 back, the damaged one not) |
| Notes against the invoice | taxable 158.21 x 2 + 283.07 = 599.49 (= invoice); IGST 26.48 x 2 + 48.95 = 101.91 (= invoice); grand totals 185 + 185 + 332 = 702 against 701 | exactly these; invoice lines show returned 3 and 4; "Return goods" no longer offered; a further return is refused (`return-exceeds-sold`). The rupee of residue follows OQ-100 (per-note rounding), shown as customer credit |
| Credit note PDF | file name from the number, a PDF | button on the note page and the API: `CN-2627-00003.pdf`, `application/pdf`, `no-store`, `%PDF-` header, 31 KB. The text of the PDF was not read (no PDF text tool here); the PDF text checks are in the automated tests |
| Customer ledger after the notes (API and screen) | 701; -185 = 516; -185 = 331; -332 = -1 | rows and balances exactly these; closing -1.00; every note listed on the screen |
| Receivable ageing after the notes | invoice offset, a rupee over | `[0,0,0,0,0,1,-1]` (unallocated credit 1.00, net -1.00) for the customer and the totals |
| Turnover (no GST) after the notes | B2B 599.49 - 599.49 = 0 | invoices 599.49, notes 599.49, net 0, total 0 |
| B2C cash bill, 2 of P1 (walk-in, intra-state) | 66.66; CGST 3.9996 -> 4.00, SGST 4.00; sum 74.66, round-off +0.34, total 75.00 | B2C, intra-state, 66.66, 4.00, 4.00, +0.34, 75; MM-E 6 -> 4 |
| Credit note against it, 1 unit, sent twice with one idempotency key | taxable 33.33; CGST and SGST 1.9998 -> 2.00 each; sum 37.33, round-off -0.33, total 37.00 | B2C note, 33.33, 2.00, 2.00, -0.33, 37; the second send returns the same note; one note listed; MM-E 5 |
| A second cash bill cancelled the same day | not counted, counted as cancelled | cancelled; stock back (MM-E 5) |
| Delivery challan on approval, through the screen: 5 of P1 and 2 of P2, FEFO, to the customer | stock leaves, no invoice | MM-E 5 -> 0, DT-E 7 -> 5; status open; lines MM-E 5, DT-E 2; no invoice for it; "Not a tax invoice" shown |
| Invoice sold units through the screen: 3 of P1, 1 of P2 | L1 99.99 + 12.00 = 111.99; L2 125.50 + 22.59 = 148.09; taxable 225.49, IGST 34.59, sum 260.08, round-off -0.08, total 260.00 | B2B invoice linked to the challan, exactly these, rates 33.33 and 125.50 from the challan; **stock unchanged** (no second movement); challan invoiced 3 and 1, open 2 and 1, still open |
| Invoice 3 when 2 are open; return 3 when 2 are open | refused | 422 `challan-quantity-exceeded` both; nothing moved |
| Cancel the challan invoice | refused | 422 `invoice-not-cancellable`: "An invoice made from a delivery challan cannot be cancelled. Raise a credit note instead."; the screen shows no Cancel button and says the same sentence |
| Return unsold: 1 of P1 through the API (challan still open), then the rest through the dialog (1 of P1, 1 of P2) | MM-E 0 -> 1 -> 2, DT-E 5 -> 6 | exactly that, the same batches; challan `closed`, returned 2 and 1, open 0 and 0; "Return unsold" and "Invoice sold units" gone; challan PDF `DC-...pdf` downloaded; a further return or invoice on the closed challan: 422 `challan-closed` |
| Sales tax summary for today (API and screen) | see below | exactly these |
| Turnover at the end | B2B 824.98 - 599.49 = 225.49; B2C 66.66 - 33.33 = 33.33; total 258.82; notes 632.82 | API and the list's turnover card: 225.49, 33.33, 258.82; notes 599.49, 33.33, 632.82 |
| Ledger and ageing at the end | 701 - 702 + 260 = 259 | closing 259.00; ageing `[260,0,0,0,0,1,259]` (the challan invoice not due for 30 days) |

Sales tax summary, hand totals against the API and the screen (cancelled bill left out):

| | Count | Taxable | CGST | SGST | IGST | Total |
|---|---|---|---|---|---|---|
| B2B invoices (INV-1 + challan invoice) | 2 | 599.49 + 225.49 = 824.98 | 0 | 0 | 101.91 + 34.59 = 136.50 | 701 + 260 = 961 |
| B2B credit notes | 3 | 599.49 | 0 | 0 | 101.91 | 185 + 185 + 332 = 702 |
| B2B net | | 225.49 | 0 | 0 | 34.59 | 259 |
| B2C invoices | 1 | 66.66 | 4.00 | 4.00 | 0 | 75 |
| B2C credit notes | 1 | 33.33 | 2.00 | 2.00 | 0 | 37 |
| B2C net | | 33.33 | 2.00 | 2.00 | 0 | 38 |
| Together | | 258.82 | 2.00 | 2.00 | 34.59 | 297 |
| Cancelled invoices left out | 1 | | | | | |

A second company (own plan assignment, own admin, signed in): its credit notes, challans and invoices lists are empty; its tax summary is all zeros; the first company's credit note, credit note PDF, challan, challan PDF, invoice and customer ledger answer 404; creating a credit note on the first company's invoice and returning stock on its challan answer 404; invoicing its challan answers 404 `not-found`; the first company's stock was unchanged afterwards and its credit note list still holds the 4 notes. On screen: the other company's credit note list and challan list show no `CN/` or `DC/` number, and the first company's credit note address shows a not-found state without the number.

axe on the new states (return goods form, invoice with a credit note, invoice with all returned, credit note list, credit note, ledger with notes, ageing, challan form, challan open, invoice from a challan, invoice from a challan (view), return unsold dialog, challan closed, challan list, sales tax summary, invoice list with turnover, ledger at the end, the other company's credit notes): 0 violations. No 5xx during the run.

Limits of this run:
- Chrome only for the live run; the PDF contents were checked by header, type, name and size, not by text.
- The tax summary page opens on last month by default; the run set the dates to today on the screen.
- Idempotent replay of challan creation and the parallel returns of the last unit are asserted by BE-T-219 to BE-T-222 only; live, only the credit note replay was repeated.

## 4. Acceptance criteria
| Criterion (requirement.md order) | Result | Asserted by |
|----------------------------------|--------|-------------|
| 1 B2B invoice, credit note raised: the note is B2B and stock returns to the same batch (REQ-045 AC 1) | PASS | BE-T-218, BE-T-219, UI-T-107, e2e, live (MM-E and DT-E, never the later batches) |
| 2 B2B and B2C invoices and a credit note in a month: totalled separately (REQ-045 AC 2) | PASS | BE-T-223, BE-T-224, UI-T-109, e2e, live (table above, API and screen) |
| 3 Return of more than sold minus returned: refused, nothing changes | PASS | BE-T-220, UI-T-107, live (`return-exceeds-sold`, stock and quantities unchanged, also after the full return) |
| 4 Challan on approval saved: stock leaves available stock without an invoice (REQ-088 AC 1) | PASS | BE-T-221, UI-T-108, e2e, live |
| 5 Part of the challan sold: the invoice covers only the sold units and stock does not move again (REQ-088 AC 2) | PASS | BE-T-222, UI-T-108, e2e, live (3 and 1 invoiced, stock unchanged, more than open refused) |
| 6 Unsold challan units returned: back in the same batches, the challan closes when nothing is open | PASS | BE-T-222, UI-T-108, live (two steps, closed) |
| Done-when: batch filter, UI-T-107 to 109, `@WB-2.2.4` e2e, lint, typecheck, architecture tests | PASS | section 1 |

## 5. Findings (none blocks)
- **F-1 (low, UI): an invoice with a credit note shows no Cancel button and no reason.** The invoice from a challan says why ("This invoice is from a delivery challan and cannot be cancelled. Raise a credit note instead."); the invoice with a credit note says nothing, so the user cannot tell why the button is missing (the server's refusal text exists but is never reached from the screen). Suggested: one sentence under the buttons, as for the challan.
- **F-2 (low, UI): the "Return goods" estimate can differ from the saved note by a paisa on the last return.** The screen computes plain pro rata; the server gives the last quantity the remainder. Note 3: estimate 283.08 and 48.96, saved 283.07 and 48.95. The screen labels it an estimate and the saved note shows the final figures, so it is within the design; the client may still ask why the figure moved.
- **F-3 (low, UI, to look at): the Purpose list of the new challan form could not be picked with the pointer in the real browser.** Playwright's click on "On approval" kept finding the option detached from the page ("element was detached from the DOM, retrying") for 30 s; the keyboard (ArrowDown, Enter) worked. The mocked suite does not pick a purpose. It may be test timing or a re-render of the form while the list is open; a person with a mouse should check it.
- Per-note rounding (OQ-100, assumption awaiting the CA) is visible: three notes of 185, 185 and 332 against an invoice of 701 leave 1.00 of customer credit, shown in the ledger and the ageing exactly as the assumption describes.
- The plan must include the modules Customer receipts, Sales returns and Delivery challans for a company to see them; the live spec ticks all three.
- The challan quantity code on a closed challan is `challan-closed` (the spec text says `challan-quantity-exceeded` for the open-quantity case, which is what an open challan returns).

## 6. Security, run kit, smoke
| Check | Result |
|-------|--------|
| `npm audit` and `npm audit --omit=dev` (admin) | PASS: 0 vulnerabilities |
| `dotnet list Kalgee.sln package --vulnerable --include-transitive` | PASS: none |
| `run/secret-scan.ps1` | PASS: nothing found |
| Semgrep | NOT RUN (`pip install semgrep`) |
| osv-scanner | NOT RUN (`winget install Google.OSVScanner`) |
| gitleaks | NOT RUN (`winget install Gitleaks.Gitleaks`) |
| SEC-BE-026, SEC-BE-027, SEC-UI-011 (this batch's parts) | PASS through BE-T-219 to BE-T-224 (cross-tenant cases, permissions, idempotency) and the live cross-company checks |
| Run kit (`make-run-kit.ps1 -CheckOnly`, `start.ps1 -DryRun`), smoke | Not re-run in this check (unchanged by the batch's files); the smoke is pending for the developer: `start.cmd`, then `smoke.cmd` |
| Terraform, mobile, Flutter | Not applicable |
