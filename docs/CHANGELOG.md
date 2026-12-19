# Changelog — ERPKalagee

> Append-only. One entry per change set. Newest first. Times in the user's local timezone.

## CHG-218 - 2026-12-19 12:00 - WB-2.2.4 close-out
- Done-when PASS (independent tester, docs/test-results/WB-2.2.4.md); batch DONE; BE-091 to BE-093, UI-081 to UI-083 and TS-033 IMPLEMENTED. REQ-045 and REQ-088 done. Open for the CA: OQ-100 (per-note rounding residue).

## CHG-217 - 2026-12-19 13:00 - WB-2.2.4 admin fix round 2
- F-1: an issued invoice with a credit note shows "This invoice has a credit note and cannot be cancelled." where Cancel would be (test added in UI-T-107). F-2 not done: the estimate cannot know what earlier notes took of a line, so it stays labelled an estimate.

## CHG-216 - 2026-12-18 13:00 - WB-2.2.4 admin fix round 1
- Invoice view: an invoice from a challan shows no "Cancel invoice" and says "Raise a credit note instead"; the cancel dialog already shows the server's `detail` (the mock now refuses a challan invoice with `invoice-not-cancellable`).
- Invoice from a challan: preview problems show on their line, and a shortfall or expired batch hides the totals and disables Save; the customer is no longer read (the challan's customer id and consignee name are used), so a user without customers view gets no error.
- Tax summary: the Net group has no count (contract `SalesTaxNet`, schema.ts regenerated from the contract as it stands), and a line explains that invoice taxable includes other charges while credit-note taxable does not.
- Tests: 3 new cases in UI-T-108, tax summary expectations changed. Lint, typecheck, 670 unit tests with coverage and the whole browser suite (187) pass after the last code change.

## CHG-215 - 2026-12-18 12:30 - WB-2.2.4 backend fix round 1
- Credit note tax now has a remainder like taxable: the return that takes the last quantity reverses the line stored CGST, SGST and IGST less what earlier notes reversed (`CreditNoteReversal.Tax`); tests: unit and a full return in seven parts.
- Tax summary: `net` and `total` no longer carry `count` (new contract schema `SalesTaxNet`, money only); `invoices` and `creditNotes` keep their counts. Not released, so no client break; admin UI must stop reading net.count.
- An invoice or preview naming a closed challan now answers 422 `challan-closed` (contract refusal list of the invoice create extended); a lost race on the last quantity now reports `challan-closed`.
- OQ-100 (CA) assumption added to the Batch-4 requirement.md: per-note whole-rupee rounding can leave up to 0.50 rupee residue per note; the rounding is unchanged.

## CHG-214 - 2026-12-18 12:10 - WB-2.2.4 admin: tests and journey
- UI-T-107 to UI-T-109 in `features/sales/returns.test.tsx` (30 cases: credit note B2B and B2C, restock on and off, return above sold and the server's `return-exceeds-sold`, cash bill kept paid, ledger link, denied and failed loads; challan create, invoice of sold units, `challan-quantity-exceeded` on the client and from the server, return unsold and close, customer rules, PDF; tax summary rows, 367-day range, 375 px sticky column, Retry). Playwright journey `@WB-2.2.4 credit note and a challan invoiced in part` with axe in light and dark at 375 and 1280 px (`e2e/sales-returns.spec.ts`).
- Result: lint, typecheck, 667 unit tests with coverage and 187 browser tests pass; schema.ts regenerated from the contract at the end (no difference).

## CHG-213 - 2026-12-18 12:05 - WB-2.2.4 admin: mocks behave like the server
- `sales-fixtures.ts` (unit tests and browser journeys): stock per batch is now kept (a sale or a challan takes it, a restocked credit note or a returned challan gives it back to the same batch); a credit note reduces the outstanding but not `paidAmount` (a cash bill stays paid), the excess is customer credit in the ageing, the balance, ledger rows and turnover (credit notes netted) follow; cancel is refused after a return; the last return of a line takes the remainder of the taxable and tax; challan create (FEFO, `insufficient-stock` with `lineIndex`, consignee rule), return, status and invoice-from-challan (no stock moved, `challan-quantity-exceeded`); tax summary. Idempotency keys replay as on the server.
- `sales-server.ts`, `e2e/mock-api.ts`, `e2e/mock-access.ts`: new routes and the modules `sales_returns` and `delivery_challans`. Creating an invoice now also refreshes the challans.

## CHG-212 - 2026-12-18 12:00 - WB-2.2.4 admin: UI-083 sales tax summary
- UI-083 [NEW → IN-PROGRESS]: route `/sales/tax-summary` (`sales_invoices:view`), last month by default or a custom range (refused on the page above 366 days), B2B and B2C rows with Invoices, Credit notes and Net, a total row and the cancelled count; first column sticky and the table scrolls on a phone. Menu entry "Sales tax summary".

## CHG-211 - 2026-12-18 11:55 - WB-2.2.4 admin: UI-082 delivery challans
- UI-082 [NEW → IN-PROGRESS]: routes `/sales/challans`, `/new`, `/:deliveryChallanId` (`delivery_challans`): list with status and purpose filters, form (purpose, date, customer or consignee, product lines with an optional batch, notes), view (sent, invoiced, returned, open, value for information, invoices of the challan, PDF), "Return unsold" dialog (`delivery_challans:edit`) and "Invoice sold units" which opens `/sales/invoices/new?deliveryChallanId=` (the invoice form of the open lines, preview from the server, customer fixed to the challan's). Menu entry "Delivery challans".

## CHG-210 - 2026-12-18 11:50 - WB-2.2.4 admin: UI-081 credit notes
- UI-081 [NEW → IN-PROGRESS]: "Return goods" on the issued invoice (`sales_returns:create`: quantity per line up to sold less returned, "Put back in stock", reason, labelled estimate of the reversal), credit notes of the invoice listed on the invoice view, routes `/sales/credit-notes` and `/sales/credit-notes/:creditNoteId` (`sales_returns:view`) with PDF download, menu entry "Credit notes". The customer ledger links credit notes to their page (the shortcut(UI-080) text is gone).
- Assumptions: tax summary `total` = taxable plus tax and the net `count` = invoices less credit notes (the contract does not define them; the screen shows the server's numbers as given). Known shortcut: none new in code. Not marked IMPLEMENTED.

## CHG-209 - 2026-12-18 21:00 - WB-2.2.4 backend tests
- BE-T-218 to BE-T-224 written under Batch=WB-2.2.4: unit (`ReturnRulesTests`), integration (`CreditNoteTests`, `ChallanTests`, `TaxSummaryTests`, `HsnRequirementTests`), cross-tenant cases for the new ids and bodies (the four old challan cases now expect 404 with a control), contract test `ReturnOperations_MatchTheContract` (10 operations), export and purge lists extended. `ApiFactory` got `ServiceOverrides` for test doubles.

## CHG-208 - 2026-12-18 20:50 - BE-093 six-digit HSN check (switched off)
- `IHsnRequirement` with `NoSixDigitHsnRequirement` registered; invoices (draft, create, preview) and challans refuse a short HSN with 422 `hsn-six-digits-required` and the line index only when the requirement says true. Status BE-093 NEW to IN-PROGRESS.

## CHG-207 - 2026-12-18 20:40 - BE-092 B2B/B2C tax summary and credit note inheritance
- `GET /v1/sales/tax-summary` (range of at most 366 days; invoices and credit notes by type, net, cancelled count). Credit notes inherit B2B or B2C from the invoice. Status BE-092 NEW to IN-PROGRESS.

## CHG-206 - 2026-12-18 20:30 - Delivery challans (BE-091 part 2)
- `DeliveryChallanService`: issue from FEFO or pinned batches without an invoice (`delivery-challan` issue movements), return of unsold stock to the same batch (`challan-closed`, `challan-quantity-exceeded`), challan PDF (A4 and roll, "Not a tax invoice"). Invoices accept `deliveryChallanId` and challan lines (partial invoicing, no stock posting, challan batches); the old 400 for challan ids is gone and the columns have real foreign keys. An invoice that came from a challan is not cancellable (own rule: raise a credit note).

## CHG-205 - 2026-12-18 20:20 - Credit notes replace the stand-ins
- shortcut(BE-088), shortcut(BE-085) and shortcut(BE-089) removed: credit notes are subtracted from invoice outstanding, customer balance, ledger (credit-note rows and opening balance), ageing (unallocated credit), turnover (net) and receipt allocation; an invoice with a credit note cannot be cancelled (422 `invoice-not-cancellable`).

## CHG-204 - 2026-12-18 20:10 - Credit notes (BE-091 part 1)
- `CreditNoteService`: pro rata from the stored taxable (the last return takes the remainder), return limited to billed less returned (`return-exceeds-sold`), stock back to the original batch through the stock engine (`credit-note` return movement; `restock=false` posts nothing), tax at the invoice's stored rates, note number `CN` taken last under the document and item locks; list, get and PDF. Status BE-091 NEW to IN-PROGRESS.

## CHG-203 - 2026-12-18 20:00 - Migration Ms22ReturnsAndChallans (TS-033)
- Tables `credit_notes`, `credit_note_lines`, `delivery_challans`, `delivery_challan_lines`; foreign keys from `sales_invoices.delivery_challan_id` and `sales_invoice_lines.delivery_challan_line_id`; purge-role grant (`SchemaSql.ReturnsAndChallans`); company export and purge extended. Status TS-033 NEW to IN-PROGRESS.

## CHG-202 - 2026-12-18 20:00 - WB-2.2.3 close-out
- Done-when PASS (independent tester, docs/test-results/WB-2.2.3.md); batch DONE; BE-088 to BE-090, UI-079, UI-080 and TS-032 IMPLEMENTED. REQ-044 done; REQ-146 sync endpoint done (phone upload in PH-6).

## CHG-201 - 2026-12-18 14:00 - WB-2.2.3 admin fix round 1
- Cancel on the invoice view no longer depends on `paidAmount`: it shows for an issued invoice dated today with no credit note, and the server refuses when a payment is set against it (its `detail` is shown in the dialog). A same-day cash bill, paid by its own receipt, is therefore cancellable.
- Receipt `status` (`active | void`, contract change of CHG-200; schema.ts regenerated): a "Void" badge on the payment list and the payment page, no "Settle invoices from advance" on a void receipt. The mock voids the automatic receipt of a cancelled cash bill and leaves it out of outstanding, balance, ledger and ageing.
- Tests: cash bill cancelled and its receipt void, credit invoice with a payment refused with the server's reason, void receipt in the list and out of the ledger; journey step cancels the card cash bill and sees the void receipt (turnover now 200). Lint, typecheck, unit (57 files, 637 tests, coverage run) and the whole Playwright suite (183) pass. UI-079 and UI-080 stay IN-PROGRESS.

## CHG-200 - 2026-12-18 13:00 - WB-2.2.3 backend fix round 1
- Sync: a busy stock lock (409 stock-busy) on one item is now that item's result (`rejected`, code stock-busy, problem status 409, nothing recorded), so the request always answers 200 with one result per item. Test: a held lock on one item, the other item accepted, the resend accepted.
- Receipts: derived `status` (active | void) on every CustomerReceipt (list, detail, create); void for the automatic receipt of a cancelled cash bill. Contract: `status` added (required, additive); code and test in `CustomerReceiptTests`.
- Ageing `asOf`: invoices dated after it, receipts after it and allocations made after it (company timezone) are left out, so balances and buckets are those of that day. Test `AgeingAsOfAPastDay_IsTheStateOfThatDay_NotOfToday`.
- Contract text (no shape change): `cancelSalesInvoice` (the bill's own automatic receipt is voided, any other allocation blocks; no refund is recorded for a non-cash mode on a cash bill, accepted until Release 2), `SalesSyncResult.code` (stock-busy), ageing `asOf`. TS-030 step 7 and TS-032 step 8 updated to match.

## CHG-199 - 2026-12-18 08:10 - WB-2.2.3 admin: verification and known shortcuts
- Lint, typecheck and token contrast pass; unit tests 57 files, 634 tests, 0 failed, coverage run (lines 93.9 %, branches 83 %); the whole Playwright suite 183 passed, among them the four runs of the journey `@WB-2.2.3 part payment, advance and the customer ledger` (light and dark, 375 and 1280 px) with the accessibility scan and the sideways-scroll check on every screen of the journey.
- UI-079 and UI-080 stay IN-PROGRESS: the orchestrator marks them IMPLEMENTED after the independent test. No change to docs/api-contract.yaml (schema.ts regenerated, no difference).
- Known shortcuts: `shortcut(UI-079)` all open invoices of the customer are read for the allocation rows (all pages); upgrade when a customer has hundreds of open invoices. `shortcut(UI-080)` a credit note in the ledger is shown as text: its page comes with UI-081 (WB-2.2.4).
- Not built here, by the scope: the offline sync endpoint has no admin screen (the phone uploads in PH-6); the receipt list has no filters (the contract offers customer, invoice and unallocated-only; nothing in UI-079 asks for them).

## CHG-198 - 2026-12-18 08:05 - WB-2.2.3 admin: tests and mocks
- UI-T-105 and UI-T-106 (`features/sales/receipts.test.tsx`, 23 cases): receipt form (2,000 UPI allocated leaves 3,000 outstanding, 3,000 stays an advance, oldest first, settle 2,000 from an advance of 3,000 leaves 1,000, row error from the client and from a 422, total above the receipt, same key after a server failure, customer pre-filled from the customer page and the invoice view, cash bill paid by card sends `payment.mode = card`, rights), ledger (opening balance, cancelled invoice, running balance as served, links, 367 days refused), ageing (10 and 45 days overdue in 1 to 30 and 31 to 60, later date, totals row), turnover card, invoice list outstanding and open and paid filters, customer balance, synced invoice times.
- Journey `@WB-2.2.3 part payment, advance and the customer ledger` (`e2e/sales-receivables.spec.ts`): credit invoice of 224, 100 by UPI allocated, 300 advance by bank of which 124 settles the invoice, a cash bill paid by card, ledger closing balance -176, ageing, turnover.
- Mock (`src/test/sales-fixtures.ts`, used by the unit tests and the browser journeys): receipts with allocation and the contract's refusal codes, cash-bill receipt, outstanding and receipts on the invoice, customer balance, ledger, ageing, turnover, status open and paid. `e2e/mock-access.ts` gets the module `customer_receipts`. The existing sales tests pass unchanged.

## CHG-197 - 2026-12-18 07:58 - WB-2.2.3 admin: customer ledger, receivable ageing, turnover, synced-invoice times
- UI-080: NEW → IN-PROGRESS (built). "Ledger" tab on the customer page (`?tab=ledger`, `customer_receipts:view`): date range (30 days by default, at most 366), opening and closing balance, rows with mode, debit, credit and the running balance as the server gives it, numbers linking to the invoice and the receipt, cancelled invoices marked. `/sales/ageing`: as-of date, buckets per customer, unallocated credit, totals of all customers, customer names linking to the ledger. Turnover card on `/sales/invoices`: B2B, B2C and total of the financial year without GST, months on request (a failure of the card does not stop the list). Invoice view: "Created on device" (with the device reference) and "Synced" for `source = sync`, "Created" otherwise.
- Menu: "Customer payments" and "Receivable ageing" under Sales.

## CHG-196 - 2026-12-18 07:50 - WB-2.2.3 admin: outstanding, balance and cash-bill payment
- UI-079 (continued): the invoice view shows Received and Outstanding and a "Payments received" table (receipt number links to the receipt, mode, amount); "Record payment" opens the form with the customer filled, from the invoice view (only when something is outstanding) and from the customer page. The invoice list has an Outstanding column and the statuses Open and Paid. The customer list has a Balance column. The invoice form asks "Paid by" (Cash by default) and a reference for a Cash bill; the body carries `payment` only when it is not the default, and the preview never carries it (the figures do not depend on it). A sale also refreshes the turnover.
- Choices: the cancel button stays hidden when anything is received (a cash bill is paid in full, so it cannot be cancelled, as the server refuses a cancellation with an allocation, TS-030 step 7).

## CHG-195 - 2026-12-18 07:30 - WB-2.2.3 admin: customer payments (receipts)
- UI-079: NEW → IN-PROGRESS (built). `/sales/receipts` (list: number, customer, date, mode, amount, advance; "Record payment" with `customer_receipts:create`; `?record=1&customerId=` opens the form pre-filled), form (customer, date, amount, mode Cash/UPI/Card/Bank/Cheque, reference, note, the customer's open invoices with outstanding and an amount each, "Allocate oldest first", "Advance after saving (estimate)"), `/sales/receipts/:customerReceiptId` (details, allocations, "Settle invoices from advance"). One Idempotency-Key per submission, reused for a retry of the same values; a network or server failure says the result is unknown; 422 `allocation-exceeds-outstanding` re-reads the open invoices and marks the rows. Files: `receipts-api.ts`, `receipt-values.ts`, `ReceiptForm.tsx`, `ReceiptsPage.tsx`, `ReceiptPage.tsx`, `InvoiceAllocationTable.tsx` (sales copies of the purchasing payment screens, which are untouched; the mode list and the range rule are reused).
- Assumptions: the contract's `listSalesInvoices` status `open` gives the open invoices; the allocation rows use `dueDate` (or the invoice date when it is missing) for "oldest first".

## CHG-194 - 2026-12-18 07:20 - WB-2.2.3 backend: tests
- BE-T-210 (unit, 25 cases in `ReceivableRulesTests`), BE-T-211 to BE-T-213 (`CustomerReceiptTests`: part UPI payment, cash-bill receipt, allocation rules, two receipts racing on one invoice x10, idempotency and permissions), BE-T-214 and BE-T-215 (`ReceivableReadTests`), BE-T-216 and BE-T-217 (`SalesSyncTests`, 25-iteration same-client race). Cross-tenant suite, export/purge test and OpenAPI contract test extended (new test `ReceivableOperations_MatchTheContract`, 8 operations).
- The test factory applies `SchemaSql.Receivables` (as it does for the other tables). The QR section of BE-T-207 now uses a credit bill, because a paid cash bill has nothing outstanding and so no QR (TS-031 step 4 as upgraded here).

## CHG-193 - 2026-12-18 07:15 - WB-2.2.3 backend: offline invoice sync
- BE-090: NEW -> IN-PROGRESS (built). `POST /v1/sync/sales-invoices` (`sales_invoices:create`): up to 50 items, one result each (accepted / conflict / rejected), always 200. Idempotent per `clientId` (advisory lock per client plus the unique index), stock and batch expiry re-checked, prices and totals recomputed, device `invoiceDate` ignored (the device day, never after today), device time kept as `deviceCreatedAt`, refused when more than 5 minutes ahead or older than 7 days.
- Conflicts: insufficient-stock, batch-expired, price-above-mrp; everything else is rejected. A busy lock fails the whole request with 409 stock-busy (the contract lists no 409 for sync: reported).
- TS-032: NEW -> IN-PROGRESS.

## CHG-192 - 2026-12-18 07:10 - WB-2.2.3 backend: ledger, ageing, turnover
- BE-089: NEW -> IN-PROGRESS (built). `GET /v1/customers/{id}/ledger` (range at most 366 days, 30 by default, opening and closing balance), `GET /v1/receivables/ageing` (reuses the payable buckets), `GET /v1/sales/turnover` (financial year, B2B/B2C, by month).
- Known shortcuts: `shortcut(BE-089)` ledger rows are merged in memory (fine for a range of a year); credit notes are zero in the ledger and in turnover until WB-2.2.4. Turnover counts taxable value including charges.

## CHG-191 - 2026-12-18 07:05 - WB-2.2.3 backend: receipts and allocations
- BE-088: NEW -> IN-PROGRESS (built). Migration `Ms22Receivables` (tables `customer_receipts`, `receipt_allocations`, the latter append-only for the app role). `POST/GET /v1/customer-receipts`, `GET /v1/customer-receipts/{id}`, `POST .../allocations`. Lock order: invoice rows, receipt row, number series; two receipts racing on one invoice cannot over-allocate.
- Cash bills record their receipt automatically (shortcut(BE-084) removed); open/paid and the invoice's outstanding, paid amount and receipts come from real allocations; the cancel check refuses a receipt that is not the bill's own automatic one. The automatic receipt of a cancelled cash bill is void (left out of balances, shown as 0 / cancelled in the ledger) so that the same-day cancel of a cash bill still works (BE-T-203); this reads TS-030 step 7 as "a receipt the customer made".
- UPI QR on the invoice PDF uses the outstanding amount (shortcut(BE-086) removed). Offboarding export and purge cover both tables.
- Known shortcut: `shortcut(BE-088)` and `shortcut(BE-085)` credit notes are not subtracted from balances nor do they block a cancel until WB-2.2.4. Customer `balance` is filled on `GET customers/{id}` only, not in the list.

## CHG-190 - 2026-12-18 07:00 - WB-2.2.3 backend: started
- BE-088, BE-089, BE-090 and TS-032 set IN-PROGRESS. No change to docs/api-contract.yaml. Docker Desktop was started for the integration tests.

## CHG-189 - 2026-12-17 22:00 - WB-2.2.2 verified, held for CA review
- Independent test found one defect (wide logo ran off the page); fixed (CHG-188) and the batch tests re-run: 7 unit and 9 integration, 0 failed. BE-086, BE-087, UI-078 and TS-031 IMPLEMENTED. The batch is NOT marked DONE: the CA review of the invoice layout and of OQ-86 is pending.

## CHG-188 - 2026-12-17 23:10 - WB-2.2.2 backend fix round 2 (independent test)
- The invoice logo fits inside 80 x 40 mm (A4) or 72 x 20 mm (roll) and keeps its shape; the purchase bill PDF draws no logo. The thermal line amount is marked "(incl. GST)"; no number changed. Wide-logo and tall-logo tests added to BE-T-207.
- CA samples (dummy data) in docs/test-results/samples/WB-2.2.2: intra-state B2B, walk-in B2C and cancelled added; the inter-state B2B pair (invoice-a4, invoice-thermal) regenerated. BE-086 stays IN-PROGRESS; the CA review is still open.

## CHG-187 - 2026-12-17 21:15 - WB-2.2.2 backend fix round 1
- Invoice email: stored names are put on one line; the buyer is greeted by name only at the buyer's own address. `Share:PublicBaseUrl` must be https outside Development (the API does not start otherwise). The PDF no longer splits a word after a line break.
- `createInvoiceShareLink`: the same Idempotency-Key with a changed request, or for a revoked link, is 422 `idempotency-key-reused` (the request hash is kept, the answer with the token is not).
- BE-T-207 also opens a shared link of a company with logo and bank details. BE-086, BE-087 and TS-031 stay IN-PROGRESS.

## CHG-186 - 2026-12-17 21:04 - WB-2.2.2 admin fix round 1
- UI-078 (stays IN-PROGRESS): in the share dialog a mail that was not sent offers "Get a link to copy", which opens the Link tab; "Daily email limit reached" shows only for `email-limit-reached`, not for other 429 answers. UI-T-104 extended.

## CHG-185 - 2026-12-17 20:30 - WB-2.2.2 admin: invoice PDF, sharing and invoice settings
- UI-078: NEW → IN-PROGRESS (built). "Print / PDF" and "Share" on the invoice view (`InvoicePrintMenu`, `ShareInvoiceDialog`, `documents-api.ts`); "Invoice terms", "UPI ID for payment QR" and "Print bank details on invoices" on the company settings Invoices tab. UI-T-103 and UI-T-104 in `invoice-documents.test.tsx`; journey `@WB-2.2.2` in `e2e/sales-documents.spec.ts` (light and dark, 375 and 1280 px, axe). Sales mock serves the PDF, share links and email.
- Choices: "Print" sends no `format`, so the server uses the company template (staff cannot read the settings); the email limit and mail failure messages point to the Link tab. The public share link needs nothing in the admin app (the API serves it).

## CHG-184 - 2026-12-17 20:55 - WB-2.2.2 backend: coverage and contract test
- Tests BE-T-204 (unit) and BE-T-205 to BE-T-209 (integration, `Sales/InvoiceDocumentTests.cs`). Cross-tenant suite covers the share-link and email routes and pins the new exemption of the token route; offboarding test covers `invoice_share_links` (purged, not exported); the test schema applies `SchemaSql.InvoiceDocuments`.
- `shortcut(BE-086)` of CHG-170 is closed: the contract test compares the three invoice settings fields again. No change to docs/api-contract.yaml.

## CHG-183 - 2026-12-17 20:54 - WB-2.2.2 backend: share links, shared PDF and invoice email
- BE-087: NEW → IN-PROGRESS (built). Share-link create, list and revoke; anonymous `GET /v1/shared/invoices/{token}` (30 a minute per address, no-store, noindex, the token kept out of logs by `ShareTokenRedaction`); invoice email (200 per company in 24 hours), delivered at once so that `sent` is true only when the mail server took it. New setting `Share:PublicBaseUrl` (required at start-up).
- Choice: a repeated `createInvoiceShareLink` with the same Idempotency-Key returns the same link with a new token (the earlier one stops working), so that no token is stored in the idempotency table.

## CHG-182 - 2026-12-17 20:53 - WB-2.2.2 backend: GST invoice PDF and invoice settings
- BE-086, TS-031: NEW → IN-PROGRESS (built). `getSalesInvoicePdf` A4 and 80 mm with logo, terms, bank details and UPI QR; company settings `invoiceTerms`, `upiId`, `printBankOnInvoice`. The CA review of the layout (REQ-NFR-007) is still open.
- Known shortcuts: `shortcut(BE-086)` the amount of the UPI QR is the grand total until receipts exist (WB-2.2.3).

## CHG-181 - 2026-12-17 20:52 - WB-2.2.2 backend: migration Ms22InvoiceDocuments
- Table `invoice_share_links` (token hash only) and three `company_settings` columns; export and purge lists and the purge role's grant extended.

## CHG-180 - 2026-12-17 14:00 - WB-2.2.1 close-out
- Done-when PASS (independent tester, docs/test-results/WB-2.2.1.md); batch DONE; BE-082 to BE-085, UI-074 to UI-077 and TS-030 IMPLEMENTED. REQ-041, REQ-042, REQ-043 and REQ-146 continue in later batches.

## CHG-176 - 2026-12-17 10:40 - WB-2.2.1 admin fix round 1
- UI-076 (stays IN-PROGRESS): "Choose batch" reads `listSellableBatches` (by `stockItemId`), for every role that can bill; no `stock:view`. This closes the first gap of CHG-175. `invoiceDate` is sent as null unless the user changed it; a date before 1 July 2017 is a field error. Preview totals are hidden while a line is short or its batch expired. A scan answered late no longer clears the text of the next one.
- `src/api/schema.ts` regenerated; batch list added to the sales mock; tests added to UI-T-100.
- Phone width: the batch select and the shared `filter-select.tsx` no longer grow past their container with a long label.

## CHG-171 - 2026-12-17 10:19 - WB-2.2.1 backend fix round 1
- api-contract.yaml and TS-030 (requested by the orchestrator): new operation listSellableBatches (GET /v1/sales/products/{itemId}/batches, sales_invoices:create) with PageSellableBatch.
- Lines with a chosen batch are allocated before FEFO lines in preview and posting; an invoice date before 2017-07-01 is 400; invoice charges keep their order (line_no in Ms22SalesInvoices).
- BE-082 to BE-085 and TS-030 stay IN-PROGRESS.

## CHG-170 - 2026-12-17 09:15 - WB-2.2.1 backend: customers, sales invoice core, FEFO billing, cancel
- BE-082, BE-083, BE-084, BE-085, TS-030: NEW → IN-PROGRESS.
- Domain `Sales/`, application `Sales/`, `CustomerEndpoints` and `SalesEndpoints` (10 contract operations), migration `Ms22SalesInvoices` (customers, sales_invoices, lines, charges; the five PH-2 sales modules and their admin permissions).
- Shared code (additive): `IssueLine.SellableOn` and `FefoAllocator` leave expired batches out (`batch-expired`); insufficient-stock detail now prints quantities without trailing zeros and may carry `lineIndex`; `DocumentNumberService` series `SI` and `invoice-number-too-long`.
- Export, purge, cross-tenant suite and contract tests extended; tests BE-T-195 to BE-T-203.
- Known shortcuts: `shortcut(BE-084)` payment on a cash bill is accepted and ignored until WB-2.2.3; `shortcut(BE-085)` status `open`/`paid` is derived from the grand total and cancel does not yet look at receipts or credit notes; `shortcut(BE-086)` the contract test leaves out the settings fields `invoiceTerms`, `upiId`, `printBankOnInvoice` until WB-2.2.2 serves them.

## CHG-175 - 2026-12-17 09:10 - WB-2.2.1 admin screens: customers and sales invoices
- UI-074, UI-075, UI-076, UI-077: NEW → IN-PROGRESS (built in `apps/admin/src/features/sales`, menu group Sales, routes `/sales/invoices[/new, /:id]` and `/sales/customers[/new, /:id]`; UI-T-099 to UI-T-102 in `sales.test.tsx`; journey `@WB-2.2.1` in `e2e/sales-invoices.spec.ts`, light and dark at 375 and 1280 px with axe). REQ rows in traceability unchanged.
- `src/api/schema.ts` regenerated from the contract; `problem.ts` reads `lineIndex` and `mrp`; `printBankOnInvoice` added to two settings fixtures; `customers` and `sales_invoices` modules in the e2e access mock.
- Gaps to decide: no sales operation lists an item's batches, so "Choose batch" reads `getStockItem` and shows only with `stock:view`; `SalesInvoicePreview` has no `amountInWords`, so the form's preview shows no words (the saved invoice does). Online order bills ask for a customer, as TS-030 step 5a (walk-in only for cash, retail, exhibition sale).
- Known shortcuts: `shortcut(UI-075)` the customer filter loads every active customer; `shortcut(UI-076)` the discount % helper works once, on the first batch's rate.

## CHG-163 - 2026-12-17 09:00 - MS-2.2 Sales invoicing specs written (waiting for G2)
- tech-spec.md: TS-030 to TS-034 NEW (@PH-2, @WB-2.2.1 to @WB-2.2.5), shared MS-2.2 rules (permissions, `SI`/`CN`/`DC`/`RCT` series with the number taken last, lock order, `SalesTotals`, idempotency, audit), section 3.9 (tables, indexes, named queries, migrations `Ms22SalesInvoices`, `Ms22InvoiceDocuments`, `Ms22Receivables`, `Ms22ReturnsAndChallans`), two sequence diagrams, four risk rows, row OQ-65 to OQ-99 in 5.1 (pointing to the WB-2.2.1 assumptions), OQ-T8 default updated for sales (expired batches not sold).
- Stock engine extension specified (additive, no tag change of TS-017): `IssueLine.SellableOn` and `FefoAllocator.Allocate(…, sellableOn)`; problem code `batch-expired`.
- api-contract.yaml: tag Sales; 34 operations NEW (listCustomers … getSalesTaxSummary, including the anonymous `getSharedInvoice` and `syncSalesInvoices`); getCompanySettings and updateCompanySettings CHANGED (optional `invoiceTerms`, `upiId`, `printBankOnInvoice`; additive only); parameters, response SalesRefused and Sales schemas added. `api-contract.approved.yaml` untouched.
- backend-scope.md: BE-082 to BE-094, BE-T-195 to BE-T-225, BE-REV-036 to BE-REV-038 NEW; coverage list extended.
- ui-scope.md: UI-074 to UI-084, UI-T-099 to UI-T-110, UI-REV-024, J-10 and batch journeys NEW; screen and menu rows. No UI-first prototype or design freeze applies to the admin sales screens (`docs/phases.md`: `ui_first: no`); they follow the purchasing screens.
- security.md: two threat rows, SEC-BE-026 to SEC-BE-029, SEC-UI-011 NEW; verification rows.
- traceability.md: REQ-041 to REQ-045, REQ-088, REQ-146, REQ-NFR-007 rows filled, PH-2 part of REQ-085 added (statuses unchanged).
- No REQ, SD or phase status changed. Sharing by WhatsApp, SMS and email needs no provider keys (links opened on the user's device; email through the platform mail server, OQ-88). Mobile and cloud scopes: not applicable in MS-2.2.
- Note: the orchestrator reported that the developer approved these specs in advance; G2 is recorded only when the developer confirms it. The time stamps of this change set were set without a clock tool (date is today's; time approximate).

## CHG-162 - 2026-12-17 09:00 - MS-2.2 batches written in detail
- WB-2.2.1 to WB-2.2.5: OUTLINE → PLANNED with requirements and sizes, deliverables, acceptance criteria, named tests, Done-when checks and scope items; MS-2.2 milestone: OUTLINE → PLANNED with the complete requirement.
- WB-2.2.1 holds the new section "Assumptions to confirm (MS-2.2)": OQ-65 to OQ-99, items for the CA marked (CA); OQ-86 (offline numbering) must be confirmed before WB-2.2.2 closes (REQ-NFR-007).
- Sizes: WB-2.2.1 is 8 points and WB-2.2.3 is 7 against 6 planned; carry-over candidates named (invoice cancel and customer list screen; turnover read). Not re-sized without the developer's OK.
- Contradiction recorded as OQ-79: invoices need customers now while the customer master is WB-2.3.1; a minimal `customers` table and screen are built in WB-2.2.1 and extended in WB-2.3.1.

## CHG-161 - 2026-12-16 11:30 - WB-2.1.5 close-out (MS-2.1 integration)
- WB-2.1.5: DONE; Done-when PASS (docs/test-results/WB-2.1.5.md): full backend 1,066 passed, 569 admin unit tests, 171 mocked e2e, live J-9 3 of 3, lint and typecheck clean after the one lint fix in the live spec.
- BE-081, UI-073, TS-029: IMPLEMENTED. REQ-038, REQ-039, REQ-040, REQ-079: IMPLEMENTED.
- Calibration row added by hand (5 planned, 5 done; usage not measured because of the weekly reset). The rolling figure stays 14.7 against about 6 planned: a re-size of unstarted batches needs the developer's OK and is not applied.
- Waiting for the developer: the hand run of docs/demo/MS-2.1.md (section 18 sign-off), CA review of the bill PDF layout and debit note tax reversal, smoke, then milestone acceptance.

## CHG-160 - 2026-12-16 11:00 - MS-2.1 demo script
- New `docs/demo/MS-2.1.md` (86 steps, about 80 minutes): alert to purchase order, staff submission above the approval value, approval, reject and cancel, receiving 60 then 40 (scanned code, photo, over-receipt refused), bill at a higher rate, duplicate supplier bill number, PDF attachment, direct bill, part payment, advance and settle, debit note, supplier ledger, payable ageing, bill PDF, staff without rights, a second company, and the Demo Grains Co sample data. Final reconciliation table with the numbers of `PurchasingJourneyTests` (balance 1,176.25 = 5,465 - 4,000 - 288.75) and of the seeder (ageing net 4,760).
- New dummy files in `docs/demo/data/MS-2.1/`: `delivery-photo.png` (generated picture) and `supplier-bill-SM-2.pdf` (one-page made-up bill).
- Documents only; no code or contract changed. Steps not run against the live app (labels and numbers taken from the code, e2e journeys, integration journey and seeder).

## CHG-151 - 2026-12-16 - WB-2.1.5 live J-9 on a throwaway database
- UI-T-098 (live part): `apps/admin/e2e-live/purchasing.live.spec.ts` (`@WB-2.1.5 J-9`, run with `playwright.live.config.ts`, same LIVE_* variables as `products.live.spec.ts`): Super Admin creates a plan and two companies; Company Admin sets unit, supplier, raw material (default supplier), minimum 50 / reorder 100 on 10 kg, a Buyer role and staff user; the API restarts so the alert job runs; the buyer turns the alert into a draft, edits it to 100 at 220 and submits (waiting); the Company Admin approves; receive 60 (scanned code, photo) then 40 (closed); bill on the first receipt at 240; direct bill of 30 at 100; payment 6,000; advance 5,000 with 3,000 settled; return of 5; ledger 5,200, ageing, bill PDF (`%PDF-`); the second company sees no orders, bills, suppliers or ageing rows and not the first company's order page; no 5xx; axe at nine states.
- Result: PASS 3 of 3 consecutive runs on fresh throwaway PostgreSQL 17 and Mailpit containers (about 1.5 min each). One earlier complete run failed once on an axe `color-contrast` (serious) on the payable ageing page right after the menu click; not reproduced in 3 runs and the node details were not captured (the scan now prints them). Reported, not fixed.
- Findings, no product code changed: (1) the order form lists items through `GET /v1/stock/items`, which needs `stock:view`, so a buyer role with only the permissions of the mocked buyer (`e2e/mock-access.ts`: alerts, purchase orders, suppliers, raw materials, tax) sees "The suppliers, items or GST rates could not be loaded."; the live Buyer role therefore also has Stock: View, and the mocked role lacks it (mock gap, left as is after the freeze). (2) The invite mail waits in the API process memory (`SmtpEmailSender` background queue), so a test must read it before it stops the API.
- UI-073: IN-PROGRESS → IMPLEMENTED (live J-9 passes; mocked J-9 and axe sweep were in CHG-150).
- Cleanup: throwaway containers `wb215t-pg` and `wb215t-mail` and their volumes, the API and the admin dev server on 5183 were removed; the `kalgee-dev-*` containers were not touched.

## CHG-150 - 2026-12-16 10:05 - WB-2.1.5 purchasing integration, admin
- UI-073: NEW → IN-PROGRESS (stays IN-PROGRESS: the live J-9 run on a throwaway database needs the backend and Docker and was not run here).
- UI-T-098 (mocked part): `apps/admin/e2e/journey-purchasing.spec.ts`, `@MS-2.1 J-9`: low-stock alert, draft edited to 100 at 220, submit above the approval value, Company Admin approves, receive 60 (scanned code, photo) then 40 (closed), bill on the first receipt at 240, direct bill of 30 at 100, partial payment 6,000, advance 5,000 with 3,000 settled on the second bill, return of 5 units, ledger closing 5,200 and ageing total 5,200, bill PDF download; axe scan on ten screens along the way.
- UI-T-098 (axe): `apps/admin/e2e/purchasing-a11y.spec.ts`, 4 tests (light and dark, 375 and 1280 px) over every purchasing screen with data: 0 findings of any impact, no sideways scroll.
- Fixes found by the scan (375 px): grids without a column template let long content widen the page: `grid-cols-1` on the purchase bill form, its supplier and "Against goods receipt" fields, the payable ageing wrapper and the supplier ledger wrapper; the ageing totals scroll region is now focusable with a name (`scrollable-region-focusable`).
- Mocks: delivery-photo upload and thumbnail in `e2e/mock-stock.ts`; the buyer staff role of `e2e/mock-access.ts` also views suppliers, raw materials and tax (a buyer needs them to edit a draft order).
- Hallmark `sloplint --scope app`: 0 FAIL; 1 REFLEX 7b (sidebar accent foreground, waived on the record in CHG-088 era), 4 WARN 70 (false positives on copy text in PurchaseBillForm, ReceiveForm, two stock dialogs), no Floor finding in the purchasing screens. Render tier not run.
- Tests: lint, typecheck, 171 Playwright tests pass.

## CHG-143 - 2026-12-16 09:20 - WB-2.1.5 purchasing integration, backend
- BE-081: NEW → IN-PROGRESS (journey, cross-tenant coverage and sample data built; stays IN-PROGRESS until the full suite result is known).
- BE-T-194: new `tests/Kalgee.IntegrationTests/Journeys/PurchasingJourneyTests.cs` (trait Batch=WB-2.1.5, fake clock): alert, draft PO, staff submit, Company Admin approval, GRN 60 then 40, bill at 55 on the first GRN, direct bill, part payment, advance settled, debit note of 5; on hand = Σ ledger, supplier balance = bills - payments - debit notes, ageing net = outstanding - unallocated, ledger and bill PDF; company B lists every purchasing route empty and gets 404 on A's ids. No bug found.
- BE-T-073: no change needed; the cross-tenant suite reads routes from the running API and its plan test reports any uncovered id route; it passes over all MS-2.1 routes.
- Sample data: `tools/DevSeed/PurchasingSampleSeeder.cs` (called by `DevSeedApp`): for Demo Grains Co two suppliers, two raw materials, an approved PO, a partial GRN, a bill, a part payment, a debit note and an unpaid direct bill; skipped when the company already has a purchase order; DevSeed run gives itself a throwaway `Auth:SigningKey` because the purchasing services need the notification options. `DevSeedTests` checks the records and that a second run adds none.
- Known shortcut (BE-081): only the first demo company gets purchasing samples.
- Not done here: `docs/demo/MS-2.1.md` and `docs/demo/data/MS-2.1/` (document files, left to the orchestrator).

## CHG-142 - 2026-12-16 10:00 - WB-2.1.4 close-out
- WB-2.1.4: DONE; Done-when PASS (docs/test-results/WB-2.1.4.md). BE-078, BE-079, BE-080, UI-070, UI-071, UI-072, TS-028: IN-PROGRESS → IMPLEMENTED. REQ-040 stays IN-PROGRESS until WB-2.1.5.
- Calibration row added by hand (6 planned, 6 done; usage not measured because the weekly window reset); rolling figure unchanged at 14.7.
- FEATURE.html: Returns and supplier payments added.

## CHG-141 - 2026-12-16 - WB-2.1.4 admin review fix round 1
- UI-070: a 422 `return-exceeds-billed` reads the bill again and shows "Only X can still be returned" on the offending line, input kept; the reload button of the save problem reads the bill again instead of closing the form; the estimate rounds per line in paise; role="status" on the estimate (axe); test UI-T-095 added.
- UI-071: allocation row messages follow what is typed once shown; the client-computed leftover reads "Advance after saving: X (estimate)".
- UI-072: payable ageing totals table scrolls on a narrow screen; the ledger balances list lost its aria-label; ageing columns typed without a cast.
- UI-039: supplier details form stays mounted while the Ledger tab is open (unsaved edits survive).
- Known shortcut (UI-070): the debit notes of a bill are read as one page of 100.
- Known shortcut (UI-070): item-name matching of insufficient-stock to a line (see CHG-139) still applies; the same name on two lines gets the message twice.
- isUnknown is imported from payment-values.ts instead of being copied.

## CHG-140 - 2026-12-16 - WB-2.1.4 backend review fix round 1
- BE-078: a return reverses taxable pro rata from the bill line's stored taxable (the last return takes the remainder), not quantity x 4-decimal net rate; TS-028 step 1 amended to say so; test added under BE-T-188.
- Comments only: payment row lock order in AllocateAsync; shortcut(BE-080) bill PDF reads supplier name and address live.

## CHG-139 - 2026-12-16 08:45 - WB-2.1.4 admin UI
- UI-070, UI-071, UI-072: NEW → IN-PROGRESS (purchase return form and list/detail, supplier payments with allocation and settle-from-advance, supplier ledger tab, payable ageing, bill PDF).
- Admin app: routes /purchasing/returns, /purchasing/payments, /purchasing/ageing and the Ledger tab at /masters/suppliers/:id?tab=ledger; menu entries and permission gating by purchase_returns and supplier_payments; one Idempotency-Key per submission.
- Tests: UI-T-095, UI-T-096, UI-T-097 (payables.test.tsx), UI-T-094 area test for the billed quantity on the order and receipt views (WB-2.1.3 leftover), Playwright journey "@WB-2.1.4 partial payment, advance and a purchase return".
- Known shortcut (UI-070): an insufficient-stock refusal is matched to the bill line by item name (the contract carries no line id); two lines of one item both get the message.
- Known shortcut (UI-071): the open bills of a supplier are read in full (100 per page) for the allocation rows; upgrade when a supplier has hundreds of open bills.

## CHG-138 - 2026-12-16 08:10 - WB-2.1.4 purchase returns and supplier payments, backend
- BE-078, BE-079, BE-080: NEW → IN-PROGRESS (debit notes, supplier payments and allocation, ledger, ageing, bill PDF; migration Ms21PayablesAndReturns).
- Contract: none changed; the ten operations are built as written (status codes, schemas and query names match; BE-T-012 contract test added for them).
- The outstanding, paid amount and debit note total of a purchase bill are now real (the WB-2.1.3 shortcut of BE-077 is replaced): list filters open and paid use total less allocations and debit notes.
- Leftover of WB-2.1.3: the bill PDF assertion added to BE-T-183.
- Known shortcut (BE-080): the supplier ledger merges its range (at most 366 days, one supplier) in memory; upgrade with a SQL union and window when a supplier has thousands of documents a year.
- Orphan file clean-up needs no change: debit notes and payments hold no files.

## CHG-137 - 2026-12-14 15:45 - WB-2.1.3 purchase bills closed out
- TS-027, BE-076, BE-077, UI-069: IMPLEMENTED; REQ-039: IN-PROGRESS (bill PDF, payments and returns are WB-2.1.4). Done-when PASS (docs/test-results/WB-2.1.3.md).
- Review fixes: stale bill draft cleared after a save; GST rate required with freight or other charges; receipt shows its own cost after billing; HSN stored on the bill line.
- Contract: integer version added to PurchaseBill (additive) so a file can be attached to a saved bill; api-contract.approved.yaml not replaced.

## CHG-136 - 2026-12-14 13:01 - WB-2.1.3 purchase bills, backend
- BE-076, BE-077: NEW → IN-PROGRESS (purchase bills, prefill, attached file; migration Ms21PurchaseBills). getPurchaseBillPdf stays with BE-080 (WB-2.1.4).
- Contract (additive): `PurchaseBill` returns `version`, which setPurchaseBillAttachment checks (409 `conflict-version`). api-contract.approved.yaml is unchanged.
- Known shortcut (BE-077): outstanding is the grand total until payments and debit notes (WB-2.1.4).
- Open for the spec owner: BE-T-179's example "3 × 33.3333, discount 10 = 89.99" gives 90.00 under the TS-027 rounding rule (89.99 is 3 × 33.33).

## CHG-135 - 2026-12-14 12:45 - WB-2.1.3 admin UI started
- UI-069: NEW → IN-PROGRESS (purchase bill screens).

## CHG-134 - 2026-12-14 12:30 - WB-2.1.2 goods receipt closed out
- TS-026, BE-074, BE-075, UI-068: IMPLEMENTED; REQ-079: IN-PROGRESS (billing, returns and payments follow). Done-when PASS (docs/test-results/WB-2.1.2.md).
- Review fixes: submit waits for photo uploads; unknown-result message and safe retry; expiry check; number lock returns stock-busy; re-encoded photo kept within 2 MB; shared PO lock.
- Spec wording: a photo already used is 422 image-in-use (as in the contract); a batch reaches its supplier through the receipt.

## CHG-133 - 2026-12-14 08:50 - WB-2.1.2 goods receipt, backend
- BE-074, BE-075: NEW → IN-PROGRESS (goods receipts and delivery photos; migration Ms21GoodsReceipts).

## CHG-132 - 2026-12-13 15:30 - Upload purposes delivery-photo and purchase-bill
- Added ahead of WB-2.1.2 / 2.1.3 (developer approved) so the contract test passes: permissions goods_receipts:create and purchase_bills:create, PDF allowed for purchase-bill only, migration Ms21PurchaseUploadPurposes, one test (SEC-BE-025).
- Still for WB-2.1.2 (SEC-BE-025): re-encode the stored delivery photo (the original is kept as uploaded, like product images); attaching files to receipts and bills, and the orphan clean-up references.

## CHG-131 - 2026-12-13 15:11 - WB-2.1.1 purchase orders closed out
- TS-025, BE-071 to BE-073, UI-065 to UI-067: IMPLEMENTED. Done-when PASS (batch tests, architecture, admin unit 529, journeys, lint, typecheck).
- Fixed: the edit form lost the GST rate of an intra-state line (found in review); the purchase order notification link; the onboarding journey label lookup.
- Known red: OpenApiContractTests.GeneratedDocument_ImplementedOperations_MatchTheContract (upload purposes delivery-photo and purchase-bill are WB-2.1.2 / 2.1.3 scope). CI will fail on it.
- Not done: independent tester run; review of the migration, screens and tests. Full integration run of 621: 615 passed, 6 failed (5 passed on rerun or after fix, 1 is the known red).

## CHG-130 - 2026-12-13 13:48 - WB-2.1.1 admin UI started

- UI-065, UI-066, UI-067: NEW -> IN-PROGRESS (admin build; src/api/schema.ts regenerated from the contract)

## CHG-129 - 2026-12-13 12:29 - WB-2.1.1 backend started
- BE-071, BE-072, BE-073: NEW → IN-PROGRESS (purchase orders with approval, draft from alert; migration `Ms21PurchaseOrders`).

## CHG-128 - 2026-12-13 - G2 approved for MS-2.1
- The developer approved the MS-2.1 specs and the defaults OQ-55 to OQ-64.
- api-contract.yaml copied over api-contract.approved.yaml. oasdiff not run locally (Docker off).

## CHG-127 - 2026-12-13 12:05 - MS-2.1 Purchasing specs written (waiting for G2)
- tech-spec.md: TS-025 to TS-029 NEW (@PH-2, @WB-2.1.1 to @WB-2.1.5), shared MS-2.1 rules, section 3.8 (tables, indexes, queries, migrations `Ms21PurchaseOrders`, `Ms21GoodsReceipts`, `Ms21PurchaseBills`, `Ms21PayablesAndReturns`), D-1 (developer decisions 1 to 4), OQ-55 to OQ-64, three risk rows.
- api-contract.yaml: tag Purchasing; 28 operations NEW (listPurchaseOrders … getPayableAgeing); uploadFile, getCompanySettings, updateCompanySettings CHANGED (new upload purposes, optional `poApprovalValue`; additive only); response PurchaseRefused; purchasing schemas. `api-contract.approved.yaml` untouched.
- backend-scope.md: BE-071 to BE-081, BE-T-166 to BE-T-194, BE-REV-033 to BE-REV-035 NEW.
- ui-scope.md: UI-065 to UI-073, UI-T-087 to UI-T-098, UI-REV-023, J-9 and batch journeys NEW; screens and menu rows.
- security.md: threat rows, SEC-BE-023 to SEC-BE-025, SEC-UI-010 NEW; verification rows.
- traceability.md: REQ-038, REQ-039, REQ-040, REQ-079 rows filled (status unchanged, NEW).
- Batch files WB-2.1.1 to WB-2.1.4: "Scope items" section and backend test IDs in "Done when"; WB-2.1.3 open point settled by decision 4.

## CHG-126 - 2026-12-13 - MS-2.1 batches written in detail
- The developer kept 5 work batches per milestone; no re-size.
- WB-2.1.1 to WB-2.1.5: OUTLINE → PLANNED with requirements, deliverables, acceptance criteria and Done-when. Test IDs follow with the specs.

## CHG-125 - 2026-12-13 11:50 - PH-2 started (/phase next)
- PH-2: PLANNED → ACTIVE in docs/phases.md, Initial-Requirement/README.md and Phase-2/requirement.md. No code or spec change.
- Proposed, waiting for the developer: PH-2 milestones from 5 work batches to 4 (20 to 16).

## CHG-124 - 2026-12-13 11:34 - Phase 1 accepted (gate G-P)
- PH-1: PLANNED/ACTIVE → DELIVERED (accepted by the developer in chat after walking docs/demo/PH-1.md; CI green).

## CHG-123 - 2026-12-12 23:10 - CI backend job time limit
- Run 27 stopped at 20 minutes during the tests. Limit 60; dotnet test names and stops a test that hangs for 5 minutes.
- Local full run with the same command: 996/996 pass (integration 615 in 25 min 49 s).
- Removed tests/Kalgee.IntegrationTests/Products/ProductTests.cs.bak, a leftover of an edit that went into 31eef77.

## CHG-122 - 2026-12-12 21:43 - CI backend build fix
- ProductImportDefinition: JsonElement.Parse instead of JsonDocument.Parse(...).RootElement (analyzer of the newer SDK on CI; local 10.0.404 does not report it).

## CHG-121 - 2026-12-12 21:37 - PH-1: price-change audit test and SEC-BE-009 closed
- REQ-NFR-005: new test ProductTests.APriceChange_IsInTheAuditTrailWithTheOldAndNewPriceTheUserAndTheTime; it passed without any code change.
- SEC-BE-009: IN-PROGRESS → IMPLEMENTED (left open for stock tables and purge-role audit delete, both built since). Related integration tests 106/106 pass, format clean.
- Developer: the PH-1 demo script was checked and works.

## CHG-120 - 2026-12-12 20:11 - Two fixes from the PH-1 demo (developer approved)
- UI-047: wastage requests waiting for approval now show on Adjustments, with a Type column.
- UI-045: a role with Products view only opens a product read-only (without tax:view a product with its own rate shows blank rate fields, as before).
- UI-045, UI-047: IMPLEMENTED → CHANGED → IMPLEMENTED. Admin lint, typecheck, unit 511, e2e 162 pass (builder run; no independent tester). No API change.

## CHG-119 - 2026-12-12 19:57 - A new page opens at its top (found by the developer in the PH-1 demo)
- UI-001: opening another page scrolls to the top (Back and Forward keep their place); the desktop side menu scrolls on its own.
- Test: e2e/shell.spec.ts, failed before the fix. Admin unit 509, e2e 162, lint and typecheck pass.

## CHG-118 - 2026-12-12 16:49 - Eight Phase 1 security gaps fixed (developer approved)
- Request body limit 1 MB (uploads and imports keep theirs), JSON depth 32, request timeout 30 s (2 min for files, imports, exports, reports, PDFs), SMTP timeout, Razorpay resilience without POST retry (new package Microsoft.Extensions.Http.Resilience, MIT).
- HSTS 1 year; outside Development the database connection must require SSL; no-store on /v1/me; per-IP limit on /health; foreign-origin test.
- Committed dev signing key removed (random per start in Development); NuGet lock files and locked restore in CI; CI checks the built admin app for keys and source maps.
- IMPLEMENTED: SEC-002, SEC-010, SEC-011, SEC-013, SEC-014, SEC-020, SEC-UI-005. SEC-001: NEW → IN-PROGRESS (old dev key stays in git history and run/run.json holds the dev database password; developer to accept).
- Verification: build and format clean; full .NET run 993 of 994, the one failure (ExpiryJobTests) passed 13/13 twice alone; import limit test added after it (RequestLimitTests 6/6); smoke and live J-8 pass (slowness traced to Docker disk sync on this computer). GitHub CI not run.

## CHG-117 - 2026-12-12 14:45 - Phase 1 security items reviewed (read-only, 22 items)
- NEW → IMPLEMENTED: SEC-003, SEC-006, SEC-007, SEC-008, SEC-015, SEC-021, SEC-022, SEC-BE-007, SEC-BE-008, SEC-BE-010, SEC-BE-013, SEC-UI-002, SEC-UI-004.
- Left NEW with gaps: SEC-001 (dev JWT key committed), SEC-002 (HSTS max-age 30 days, no database TLS requirement), SEC-010 (no no-store on /v1/me), SEC-011 (no foreign-origin test), SEC-013 (/health has no per-IP limit), SEC-014 (no 1 MB body limit, JSON depth 32 or request timeout), SEC-020 (no NuGet lockfiles), SEC-UI-005 (no CI check of the built bundle).
- Left NEW: SEC-004 (row-level security is not built, by decision; the item text still says open).

## CHG-116 - 2026-12-12 14:20 - Phase 1 status labels corrected (developer approved)
- REQ-001, REQ-006, REQ-015, REQ-062, REQ-NFR-002: IN-PROGRESS → IMPLEMENTED (built in earlier batches; labels were out of date).
- SEC-005, SEC-UI-003: NEW → IMPLEMENTED; TS-014: IN-PROGRESS → IMPLEMENTED (linked to the above; listed tests passed in the CHG-115 run).
- REQ-023, REQ-126: NEW → IN-PROGRESS.
- Notes added under the Phase 1 requirements that stay open, naming what remains and its phase. No code change.

## CHG-115 - 2026-12-12 13:50 - WB-1.4.4 close-out (DONE)
- Done-when check PASS (docs/test-results/WB-1.4.4.md): 968 .NET tests, 509 admin unit, 161 e2e, live J-8, smoke, gitleaks, Semgrep (1 false positive in DatabaseRoleGuard), osv-scanner, npm audit, .NET vulnerable packages. Hallmark render tier and backend coverage not run.
- IMPLEMENTED: BE-061, BE-063, BE-070, UI-055, UI-056, TS-019, TS-020, REQ-029.
- Fixed (found by live J-8): an unchanged product with an unfilled optional compliance field asked to discard changes.
- Review fixes: 500-label limit per product also across repeated rows; null items is a 400; app role rights on stock_movements and price_history now tested.
- Shortcuts: shortcut(BE-061) label layouts not checked on a printer; shortcut(BE-070) upload counters per instance, a failed file delete is not retried.
- The daily clean-up also removes unlinked product-image uploads (closes shortcut(UI-045)) and replaced photos and logos older than 24 hours; older history entries lose the file name.
- Waiting for the developer: gate G-P (docs/demo/PH-1.md); PH-2 re-plan (1 point) after G-P.

## CHG-114 - 2026-12-12 12:19 - WB-1.4.4 backend build started
- BE-061: NEW → IN-PROGRESS (barcodes and label PDF)
- BE-063: NEW → IN-PROGRESS (phase journey and demo)
- BE-070: NEW → IN-PROGRESS (upload rate limit, orphan file clean-up)

## CHG-113 - 2026-12-12 09:15 - WB-1.4.3 close-out (DONE)
- Done-when check PASS (docs/test-results/WB-1.4.3.md): batch tests 19, scenarios 9, admin unit 502, e2e 5, lint, typecheck, vulnerability scan clean. Full integration suite not run; admin verified against mocks only.
- IMPLEMENTED: BE-056 to BE-060, UI-050 to UI-054, SEC-BE-019 to SEC-BE-022, TS-018, REQ-027, REQ-028, REQ-031, REQ-037. TS-019 stays IN-PROGRESS (barcodes, WB-1.4.4). FEATURE.html and TIMELINE updated.
- Calibration: 8 points for 14 weekly points; rolling 10.4. Secret scan clean.

## CHG-112 - 2026-12-12 08:53 - WB-1.4.3: review fixes (review verdict PASS, four minor findings)
- Price history: lines of one posting are a microsecond apart, so the latest price is the last line (BE-056, BE-T-115 extended).
- Master lists: Stock in needs stock:view as well as stock:create (UI-050 to UI-052).
- Known shortcuts: shortcut(BE-060) expiry and valuation views sort and page in memory; shortcut(UI-050) only the first 100 active suppliers offered as default supplier; shortcut(UI-054) mock only, a batch without a selling price counts as 0; shortcut(BE-055) reworded in StockQueryService (trigger now about 2,000 items of one type).
- Not changed: later alerts on one company date are not notified again (matches TS-019 step 2c; developer to decide).

## CHG-111 - 2026-12-11 18:10 - WB-1.4.3: stock-alerts notification (BE-059, TS-019 step 2c), contract change approved by the developer
- NotificationType gains stock-alerts in api-contract.yaml and api-contract.approved.yaml; email on by default. StockAlertJob notifies Company Admins once per company date when new alerts were raised (link /alerts); shortcut(BE-059) removed.
- Migration Ms14StockAlertNotification (both type CHECK constraints). Admin: "Stock alerts" row on notification preferences, client regenerated, mocks updated.
- Checks: build -warnaserror clean; Batch=WB-1.4.3, BE-T-012, BE-T-157, notification and migration tests pass (unit 8, integration 25); admin typecheck and notification tests (15) pass. Not reviewed yet.

## CHG-110 - 2026-12-11 18:03 - WB-1.4.3: patched Microsoft.Bcl.Cryptography (GHSA-jhxf-6qff-p2jg, high)
- Transitive 10.0.2 (from Microsoft.IdentityModel.Tokens) pinned to 10.0.16 in Directory.Packages.props with a direct reference in Infrastructure. 10.0.15 is still flagged. Build -warnaserror clean; vulnerability scan clean for all projects. Tests not rerun after the pin.

## CHG-109 - 2026-12-11 18:03 - WB-1.4.3 admin web: stock masters, wastage, alerts, valuation (UI-050 to UI-054)
- Screens /raw-materials, /packing-items, /labels, /stock/wastage, /alerts, /stock/expiry, /stock/valuation, two dashboard widgets, minimum-stock dialog. Mocked API only.
- Builder checks: lint, typecheck, build pass; unit 502/502; e2e 139 passed (5 tagged @WB-1.4.3). Not reviewed or tester-verified yet.

## CHG-108 - 2026-12-11 18:03 - WB-1.4.3 backend: stock masters, wastage, alerts, valuation (BE-056 to BE-060)
- Migration 20261211120437_Ms14StockMasters. BE-059 is built except the stock-alerts notification (shortcut(BE-059)): the contract's NotificationType has no such value.
- Builder checks: build and format clean; Batch=WB-1.4.3 unit 8/8, integration 11/11; unit 367/367; architecture 13/13. Full integration suite not run. Not reviewed or tester-verified yet.

## CHG-105 — 2026-12-07 22:09 — Approval notifications: backend (BE-054, TS-009 step 5, TS-017 MS-1.4 step 6a)
- Domain: `NotificationType` += `ApprovalRequested`, `ApprovalDecided` (contract spellings); `NotificationTypes.EmailDefault` (on, off only for `approval-decided`) is used by `NotificationService.NotifyAsync` and `NotificationInboxService.GetPreferencesAsync` (which lists every type). `NotificationContent` gains `Link`, stored by `NotifyAsync`.
- `NotificationTemplates.ApprovalRequested` (link `/approvals`, key `approval:{id}:requested`) and `ApprovalDecided` (approved / rejected with the note / failed with the reason; link `/stock/adjustments?status=applied|rejected|failed`; key `approval:{id}:decided`); plain text, item name, note and body cut to the columns.
- `AdjustmentService` (202 path): `approval-requested` to `CompanyAdminsAsync` of the caller's company before the request's save, emails after the commit. `ApprovalService`: approve (after the posting), reject, and both failure kinds (after the rollback to the savepoint, so the rows are committed with the failure) notify the requester when still active or invited in the request's company; emails after the commit; stock-busy and other rollbacks notify nobody. shortcut(BE-054) removed.
- Migration `20261207162600_Ms14ApprovalNotifications`: replaces `ck_notifications_type` and `ck_notification_preferences_type` with the five types.
- Tests: BE-T-157 extended (`StockWorkflowTests`: recipients, link, body, email defaults and the switched-on email, replay and 409 add nothing, rejected note, `insufficient-stock` and `approval-failed` notified and committed, stock-busy rollback notifies nobody, invited admin notified, deactivated admin and deactivated requester not); BE-T-081 preference list follows the two new types.
- Checks: build -warnaserror and format clean; scenarios BE-T-157/113/081/128/012 13/13; Batch=WB-1.4.2 22 integration + 34 unit + 3 architecture; MigrationTests and Notification tests 10/10; architecture 13/13; unit 359/359; ManualPayment, CrossTenant, Offboarding and Stock suites 61/61.
- BE-054 stays IN-PROGRESS (built and tested; IMPLEMENTED is for the orchestrator).

## CHG-107 — 2026-12-07 23:30 — Approval notifications: review fixes, close-out
- Review round 1 PASS WITH FINDINGS (4 minor), fixed: migration `Ms14ApprovalNotifications.Down` deletes approval-type rows before restoring the old CHECKs; emails after the commit use `CancellationToken.None` (AdjustmentService, ApprovalService); `AdjustmentsPage` keeps the page per status, so a link that changes `?status=` starts on page 1 (new UI-T-086 test); docs/backend-scope.md BE-T-157 setup corrected (one Company Admin per company, `ux_users_company_admin`).
- Tester PASS (docs/test-results/WB-1.4.2-approval-notifications.md): Done-when scenarios 13/13, Batch=WB-1.4.2 59/59, admin 488 unit, full e2e 134/134; full backend run 937 of 939 with 2 Npgsql timeouts that passed on rerun; vulnerability checks and secret scan clean.
- IMPLEMENTED: BE-054, REQ-026, TS-009, UI-022, UI-047 (traceability row updated). shortcut(BE-054) closed. SEC-BE-020 and TS-017 stay as they are (shared with WB-1.4.3). docs/FEATURE.html: notifications line on the Stock page and a What's new entry.
- Known gap, not a failure: no test rolls back an approval request to show it notifies nobody (the rows are in the request's transaction by design).

## CHG-106 — 2026-12-07 22:02 — Approval notifications: admin app (UI-022, UI-047)
- apps/admin `src/api/schema.ts` regenerated (`npm run gen:api`): `NotificationType` gains `approval-requested` and `approval-decided`.
- UI-022: `NotificationPreferences.tsx` labels "Approval requests" and "Approval decisions" (the switch shows the server's value). The bell already follows an app-relative `link` and shows any type plain; no change there.
- UI-047: `AdjustmentsPage.tsx` reads the status filter from `?status=` (a valid `AdjustmentStatus`, else All statuses) and writes it back when the filter changes.
- Tests: UI-T-086 new (`notifications.test.tsx`: both types listed and opened to `/approvals` and `/stock/adjustments?status=rejected`, unknown type shown plain, default preferences and the PUT; `stock.test.tsx`: `?status=rejected` and `?status=bogus`); UI-T-023 preference assertion follows the fixture. Fixtures `src/test/billing-fixtures.ts` and e2e `mock-billing.ts` list the two types; the @WB-1.2.2 billing journey checks their defaults on the profile.
- Checks: lint and typecheck clean; vitest 48 files, 487 tests passed; e2e @WB-1.2.2, @WB-1.4.2 and @WB-1.2.4 13/13 passed.
- UI-022: CHANGED → IN-PROGRESS (built and tested; IMPLEMENTED is for the orchestrator)
- UI-047: CHANGED → IN-PROGRESS (built and tested; IMPLEMENTED is for the orchestrator)

## CHG-104 — 2026-12-07 — Approval notifications: G2 approved
- Developer approved the CHG-103 specs with the four proposed defaults (decision link `/stock/adjustments?status=...`; a deactivated requester gets no `approval-decided`; a 2-point follow-up of WB-1.4.2, not a new batch; REQ-026 stays IN-PROGRESS). docs/api-contract.approved.yaml replaced by docs/api-contract.yaml.

## CHG-103 — 2026-12-07 19:30 — Approval notifications: specs, waiting for G2
- G1 passed ("proceed") for a small feature completing BE-054 / REQ-026 / SEC-BE-020 (shortcut(BE-054) of CHG-098). Documents only; no code.
- docs/requirements.md REQ-026: acceptance criterion 3 added (notifications); tag stays IN-PROGRESS (IN-PROGRESS → CHANGED is not an allowed transition).
- docs/api-contract.yaml: `NotificationType` += `approval-requested`, `approval-decided` (values only ever added in v1; clients show unknown types plain); `NotificationPreferences` describes per-type defaults; `StockRefused` lists 422 `approval-failed`; x-status CHANGED 2026-12-07 19:30 on listNotifications, getNotificationPreferences, updateNotificationPreferences, approveRequest. `api-contract.approved.yaml` not touched (G2).
- docs/tech-spec.md: TS-009 step 5 (types, per-type email default, link stored); TS-017 MS-1.4 step 6 (`approval-failed`), new step 6a (approval notifications), step 9, failure table.
- docs/backend-scope.md: BE-054 remaining work and Done when; BE-T-157 notification cases; BE-REV-029 line.
- docs/ui-scope.md: UI-022 and UI-047 changed; UI-T-086 new.
- docs/security.md SEC-BE-020: notification recipients, content and transaction line (tag unchanged).
- docs/traceability.md REQ-026 row; Initial-Requirement: follow-up in `Phase-1/Milestone-4/Batch-2/requirement.md` (batch stays DONE) and a Re-plans row in `README.md`.
- TS-009: IMPLEMENTED → CHANGED (approval types, email defaults, link)
- UI-022: IMPLEMENTED → CHANGED (two approval types in the bell and the preferences)
- UI-047: IMPLEMENTED → CHANGED (Adjustments list takes `?status=` from the link)
- BE-054, SEC-BE-020, REQ-026 stay IN-PROGRESS; TS-017 stays NEW (definition extended).

## CHG-102 — 2026-12-07 19:15 — WB-1.4.2 close-out: test fixes, statuses, guide, calibration
- Tester (docs/test-results/WB-1.4.2.md): Done-when PASS (Batch=WB-1.4.2 56/56, scenarios 17/17, architecture 13/13, FefoAllocator 100% branch, admin 482 unit, e2e @WB-1.4.2 5/5, lint, typecheck); full backend run 920 of 924 with 3 real failures, fixed in test-fix round 1: `PermissionTests` lists the three approval routes as 'login as' company-admin routes (BE-T-045); `tools/DevSeed/DevSeedApp.cs` registers a no-key `IIdempotencyContext` (DevSeedTests). Rerun 27/27; build and format clean.
- IMPLEMENTED: BE-051, BE-052, BE-053, BE-055; UI-046 to UI-049; SEC-UI-009. IN-PROGRESS: BE-054 (approval notifications need a contract decision: `NotificationType` has no approval values; shortcut(BE-054)); SEC-BE-019 and SEC-BE-020 (shared with WB-1.4.3); REQ-024, REQ-025, REQ-026, REQ-032, REQ-033 (purchase, sale and production postings come in Phase 2; REQ-026 waits for BE-054).
- docs/FEATURE.html: new Stock page (opening stock; stock on hand, batches and ledger; adjustments and approvals) and What's new entry.
- Calibration: 7 points for 15 of 18 weekly points; rolling 11.4 points per batch. WB-1.4.2 DONE.
- Open for the developer: contract text for 422 `approval-failed` (StockRefused description, TS-017 step 9); approval notifications (contract change); shortcuts UI-046 (first 100 suppliers) and UI-047 (test mock only).

## CHG-101 — 2026-12-07 18:40 — WB-1.4.2 review: SEC-BE-020 policy name corrected
- docs/security.md SEC-BE-020: approve and reject use `RequireCompanySetup` (the Company Admin, or the Super Admin through 'login as'; never staff), not `RequireCompanyAdmin`, which refuses 'login as' tokens. Matches TS-017 step 6 and BE-T-157; the code was already right (review round 1).
- Review rounds: round 1 FAIL (1 major: idempotency takeover could post twice; 6 minor), fixed in CHG-100; round 2 PASS WITH FINDINGS (test gap fixed in CHG-100; contract text for 422 `approval-failed` left for the developer).

## CHG-100 — 2026-12-07 18:13 — WB-1.4.2 backend review fix round 1
- BE-051 to BE-055 stay IN-PROGRESS.
- BE-052 / SEC-BE-019: Idempotency-Key leases. `BeginAsync` returns the `created_at` it wrote (at start or takeover, in microseconds) as `IdempotencyDecision.Lease`; `CompleteAsync` and `ReleaseAsync` act only while the record is `in_progress` with that lease, and `CompleteAsync` reports whether it stored. `IIdempotencyContext.CompleteInTransactionAsync` throws 409 `idempotency-in-progress` when the key was taken over, so the stalled request rolls back. A stored status of 400 or above replays as `application/problem+json`.
- BE-054: a failed approval stores its 422 problem body with the key in the same transaction (`IIdempotencyContext.CompleteWithProblemInTransactionAsync`), so a retry with the key gets the 422 again. The approver's note stays on the request; the reason is only in `adjustment.failureReason`. A supplier deactivated or a batch or lot number taken before approval now fails the request too (422 `approval-failed`, a new problem code the contract's StockRefused description does not list yet) instead of leaving it pending.
- BE-055: the stock list is marked shortcut(BE-055): it is loaded, searched, sorted and paged in memory per item type; upgrade to a SQL join per type when the WB-1.4.3 masters exist or a company passes about 2,000 items of one type.
- FEFO order is written once, as `FefoAllocator.Order` (used by the allocator and the item detail). The EF queries order by expiry ascending (PostgreSQL puts no expiry last), so the `ix_*_fefo` indexes stay usable.
- `RequireCompanyAdmin` doc comment no longer names approvals. BE-T-074 `Lists_UseThePageEnvelopeAndTakePageAndPageSize` accepts a schema built on `PageMeta` (PriceHistory, StockValuation), now also tagged Batch=WB-1.4.2.
- Tests: BE-T-158 `AStalledRequestWhoseKeyWasTakenOver_CannotPostASecondTime` (the original waits on the item lock, a retry takes the key over after 61 s, exactly one posting, the stalled one gets 409) and old-lease complete/release checks in the takeover test; BE-T-113 replay of the failed approval's 422 with the note kept, and `AnAdditionThatCanNoLongerBePosted_FailsAtApproval_InsteadOfStayingPending`; FEFO comparer unit test (100% branch coverage kept). Batch=WB-1.4.2 55/55; scenarios 17/17; architecture 13/13; IdempotencyTests 16/16; build and format clean.
- Known shortcuts: shortcut(BE-053), shortcut(BE-054) notifications, shortcut(BE-055) names and in-memory list, shortcut(BE-005), shortcut(BE-050) labels. No commit, no push.
- Review round 2 (tests only): BE-T-158 `APostingUnderATakenOverLease_IsRefusedAndRolledBack` (opening stock through the service under the old lease after a 61 s takeover: 409 `idempotency-in-progress`, one holding, on hand unchanged); BE-T-113 now compares the replayed 422 body with the stored one. Batch=WB-1.4.2 56/56; build and format clean.

## CHG-098 — 2026-12-07 17:58 — WB-1.4.2 backend: stock engine, lots and batches, ledger, FEFO, opening stock, adjustments, approvals
- BE-051, BE-052, BE-053, BE-054, BE-055: NEW → IN-PROGRESS.
- Domain: `InventoryLot` / `StockBatch` (`StockHolding`), append-only `StockMovement`, `StockAdjustment`, `ApprovalRequest`, pure `FefoAllocator`, `StockPosting` (the only writer of the quantity setters, now internal), `StockRules`.
- Application: `StockPostingService` (item rows locked in id order with `FOR UPDATE`, `lock_timeout` 5 s → 409 `stock-busy` with `Retry-After: 1`; 422 `insufficient-stock` with `itemName`, `available`, `requested`, `unitCode`), `OpeningStockService` (422 `opening-stock-closed`), `AdjustmentService` (201 applied / 202 waiting above the approval value for staff), `ApprovalService` (Company Admin or 'login as'; 409 `approval-already-decided`; a stock shortfall at approval commits the request and adjustment as `failed` and answers 422), `StockQueryService` (list, detail in FEFO order, ledger, allocation preview). Posting routes complete their Idempotency-Key inside the posting transaction (`IIdempotencyContext`) and take over an `in_progress` key after 60 s.
- API: `StockEndpoints` (10 operations of the contract); problem codes added; DI in `AddStock`. `ConflictException.RetryAfterSeconds`.
- Database: migration `Ms14StockEngine` (5 tables, CHECKs, FEFO partial indexes, append-only trigger on `stock_movements`, revoke for `kalgee_app`, purge grants); export and purge cover the 5 tables.
- shortcut(BE-050) closed for "unit locked" and "product in use" (a stock movement now decides); labels still pending for WB-1.4.3.
- Tests: unit `FefoAllocatorTests` (BE-T-107, 100% branch coverage), `StockPostingTests` (BE-T-159); architecture `StockRulesTests` (BE-T-159); integration `StockEngineTests` (BE-T-106, 108 ×25, 109, 110 ×200, 111, 158, 159), `StockWorkflowTests` (BE-T-112, 113, 114, 157); extended BE-T-148 offboarding, BE-T-073 cross-tenant, BE-T-012 contract (10 operations), BE-T-074 (posting routes require the key); `ProductTests` posts real opening stock. Batch=WB-1.4.2 51/51; scenarios 16/17 (MobileReadinessTests list check fails on the contract's WB-1.4.3 operations `getRawMaterialPriceHistory` and `getStockValuation`, contract-only, unchanged); architecture 13/13; build `-warnaserror` and `dotnet format --verify-no-changes` clean.
- Known shortcuts: shortcut(BE-053) no price history before BE-056; shortcut(BE-054) approval notifications not sent (the contract's `NotificationType` has no approval values); shortcut(BE-055) item names only for products until WB-1.4.3; shortcut(BE-005) in-progress takeover only on posting routes. No commit, no push.

## CHG-099 — 2026-12-07 17:32 — WB-1.4.2 admin frontend: stock on hand, ledger, opening stock, adjustments, approvals
- UI-046: NEW → IN-PROGRESS (opening stock entry, route `/stock/opening?stockItemId=`, `stock:create`).
- UI-047: NEW → IN-PROGRESS (adjustment dialog with FEFO preview and 201/202/422/409 handling; list `/stock/adjustments`).
- UI-048: NEW → IN-PROGRESS (approval inbox `/approvals`, Company Admin or 'login as'; pending count on the menu entry).
- UI-049: NEW → IN-PROGRESS (stock on hand `/stock?type=`, detail `/stock/:stockItemId` with holdings in server FEFO order and the ledger tab).
- apps/admin: features `stock` and `approvals`; menu group Stock (Stock on hand, Adjustments, Approvals); `AppProblem.shortage` for `insufficient-stock`; `useCreateSubmit` keeps the key after `stock-busy` (UI-REV-021); `useSuppliersQuery` takes `enabled`. MSW fixtures `stock-fixtures.ts` / `stock-server.ts`, e2e mock `mock-stock.ts` (the e2e access mock gains module `stock`; option `stockStaff`). No change to docs/api-contract.yaml; the generated client already had the operations.
- Tests: UI-T-047 to UI-T-050, UI-T-079 to UI-T-082 (`stock.test.tsx`, `approvals.test.tsx`, 23 tests); journey `e2e/stock.spec.ts` @WB-1.4.2 (opening stock and an adjustment with approval, axe in light/dark at 375 and 1280 px). Checks: lint, typecheck, 482 unit tests, e2e @WB-1.4.2 5/5.
- Known shortcuts: shortcut(UI-046) the supplier choice of a lot offers the first 100 active suppliers; shortcut(UI-047) the mock makes the new batch of a waiting addition at once (with no stock). No commit, no push.

## CHG-097 — 2026-12-06 21:25 — WB-1.4.1 close-out: statuses, guide
- BE-050, BE-062, BE-068, BE-069 and UI-044, UI-045, UI-059, UI-064 set IMPLEMENTED after tester PASS (docs/test-results/WB-1.4.1.md): Batch=WB-1.4.1 73/73, scenarios 9/9, admin 459 unit, e2e @WB-1.4.1 6/6, lint, typecheck, vulnerability scan clean; full backend run 545/547 (MobileReadinessTests for later-batch operations, one Npgsql connect timeout that passed on rerun). REQ-083 and REQ-084 IMPLEMENTED; REQ-023 stays NEW (website-hidden criterion needs the storefront), REQ-062 stays IN-PROGRESS.
- docs/FEATURE.html refreshed (Products section, 22 features). run/secret-scan.ps1: nothing found.
- Known shortcuts carried forward: shortcut(BE-050), shortcut(BE-068) tax-default race, shortcut(BE-069), shortcut(BE-070) upload rate limit in WB-1.4.4, shortcut(UI-045), shortcut(UI-064). Open: ck_import_jobs_entity Down fails once product import jobs exist; two format whitespace errors in Program.cs lines 33-34 (pre-existing).

## CHG-096 — 2026-12-06 19:24 — WB-1.4.1 review fix round 1 (apps/admin)
- UI-045: stays IN-PROGRESS. Product form: a 403 on listCategories or listUnits now shows "Ask your admin to give you view access to Categories and Units." instead of the load error; the category filter of the product list hides itself on a 403; brands still degrade quietly. Tests added in products.test.tsx (MSW 403).
- docs/ui-scope.md UI-045: "Depends on" line (view access to Categories, Units, Brands; tax:view for own rates). The role editor has no per-module hints, so no hint was added there.
- Known shortcuts: shortcut(UI-045) product images upload on selection and link only on save, so a cancelled form leaves unlinked files; the sweep is added to the WB-1.4.4 notes (Out of scope) in its requirement.md.
- Checks in apps/admin: lint, typecheck, 459 unit tests, e2e @WB-1.4.1 (6) pass. No commit, no push.

## CHG-096 — 2026-12-06 — WB-1.4.1 backend review fix round 1
- BE-050, BE-062, BE-068, BE-069 stay IN-PROGRESS. `CompanyPurger` also returns `has_renditions` and adds the `_160` and `_800` keys of a purged file to the pending keys (BE-T-148 now checks both blobs exist before and are gone after the purge job).
- `ProductRules`: SKU and HSN regexes end with `\z` (`$` matched before a trailing newline, which for HSN reached the database CHECK as a 500); `HsnPatternSql` unchanged. Tests: `ProductRulesTests` rows `1234\n` and `ABC\n`; `ProductTests` posts HSN `1234\n` and expects a 400.
- `SkiaImageProcessor` makes renditions upright by `EncodedOrigin`; the original is untouched. Test: EXIF orientation 6 JPEG in `ProductImageTests` (thumb 53 x 160, medium 100 x 300).
- `Ms14Products.Down` deletes `product-image` and `label-design` file rows before it re-adds `ck_files_purpose`.
- Known shortcuts: shortcut(BE-068) the default is read without `FOR SHARE` and before the write transaction opens (`ProductService.ResolveAsync`, `TaxRateChangeService.RecordDefaultChangeAsync`), so a product saved on the default during a change of it can keep the old rates; the Application layer has no relational EF (`FromSql`) and the read comes before the transaction.
- No change to docs/api-contract.yaml. No commit, no push.

## CHG-095 — 2026-12-06 18:58 — WB-1.4.1 backend: products, images, tax on products, product import
- BE-050, BE-062, BE-068, BE-069: NEW → IN-PROGRESS (built and tested; not marked IMPLEMENTED, the orchestrator does that after the tester). SEC-BE-021 is built for WB-1.4.1 (upload purposes from one table, type by content, pixel limit, own-company files only) and its tag is left to the orchestrator because WB-1.4.3 shares it. No change to docs/api-contract.yaml (CHG-094 above was taken by the frontend builder, so this is CHG-095).
- Domain: `Product`, `ProductImage` (audit link, field `imageFileIds`), `ProductCompliance`, `StockItem` (row only), `ProductRules`, `Barcode`, `ComplianceRules` (pure); `StoredFile` gets purposes `product-image` and `label-design` and `HasRenditions`; module code `products`.
- Application: `ProductService` (create, update, delete under the TS-016 rules; savepoint so SKU and barcode unique violations map to 409 also inside an import transaction), `ProductQueryService` (list with `fields` allow-list, get, defaults), `ProductTaxService` and `ProductTaxRates` (replace `NoProductTaxRates`: one set-based update, closes shortcut(BE-066) and OQ-21), `ProductImageService`, `ImageRenditionService` behind the port `IImageProcessor`, `ProductImportDefinition` (registered; `ImportEntity.Products`), `ILimitService.EnsureCanCreateProductAsync`, brand, unit and category delete refusals (`brand-in-use`, `unit-in-use`, `category-in-use`), `ProductName` on rate changes, active product count in `UsageService`.
- Infrastructure: `SkiaImageProcessor` (SkiaSharp 3.119.4 and the Linux native assets, both MIT; 24-megapixel limit read from the header before decoding; WebP 160 and 800 px; `dotnet list package --vulnerable` reports none); EF configurations; export and purge lists gain `products`, `product_images`, `product_compliance`, `stock_items` (rate changes and products are purged before units, categories and brands).
- Api: `ProductEndpoints` (7 operations), `applyTaxDefaultToProducts`, `getFile` takes `size`, `uploadFile` takes purposes `product-image` and `label-design` (the latter is refused until WB-1.4.3) and declares 422 and 429.
- Migrations: `Ms14Products` (tables, files purpose CHECK and `has_renditions`, import entity CHECK, FK `tax_rate_changes.product_id`, expression indexes, purge grants) and `Ms14ComplianceSeed` (Food = FSSAI + Legal Metrology; Packaged + optional `dimensions`).
- Tests (Batch WB-1.4.1): BE-T-105, 121, 150 to 156 (integration: `Products/*`; unit: `Products/*`); extended BE-T-073 (cross-tenant suite over the new routes and ids), BE-T-148 (offboarding of the product tables), BE-T-012 (contract: the new operations are implemented operations).
- Known shortcuts: shortcut(BE-050) "unit locked", "product in use" and `onHandQty` read the stock row until WB-1.4.2 adds movements, and labels (WB-1.4.3) are not yet checked; shortcut(BE-069) `label-design` uploads are refused until WB-1.4.3 and EXIF orientation is not applied to renditions; shortcut(BE-070) the upload rate limit is declared in the contract and enforced in WB-1.4.4.
- No commit, no push.

## CHG-094 — 2026-12-06 18:45 — WB-1.4.1 frontend (apps/admin): products, import, apply to selected
- UI-044, UI-045, UI-059, UI-064: NEW → IN-PROGRESS (built and tested, not marked IMPLEMENTED; the orchestrator does that after the tester). SEC-UI-009 is built (blob images with revoked object URLs, text rendering, controls by own permission) and its tag stays with the orchestrator because WB-1.4.2 shares it.
- apps/admin: new feature `products` (list, form with dynamic compliance section, tax section, images; routes `/products`, `/products/new`, `/products/:productId`; menu entry Products); `tax/ApplyDefaultDialog` on `/settings/tax` (Company Admin); import wizard and export accept `products` (`imports/entities.ts`; per-cell errors and compliance columns only when filled in `ImportPreview`); `files/api.ts` purpose `product-image`; `tax/api.ts` `enabled` option on the rates and HSN queries.
- Tests: UI-T-045, UI-T-046, UI-T-074 to UI-T-078, product rules (`values.test.ts`), journey `e2e/products.spec.ts` (@WB-1.4.1: create a Food product, apply to selected, axe in light and dark at 375 and 1280 px). Fixtures: `products-fixtures.ts`, `products-server.ts`, `e2e/mock-products.ts`; `referenceProfiles()` now carries the FSSAI and Legal Metrology fields; product rows in `imports-fixtures.ts`.
- Changed an existing test: UI-T-042 "an unknown entity is no page" used `entity=products`, which is now a real entity; it uses `entity=orders`.
- Known shortcuts: shortcut(UI-045) the Legal Metrology and FSSAI groups are told apart by field code on the screen (the contract has no group on `ComplianceField`); shortcut(UI-064) the picker pages 25 products at a time with Previous and Next, the selection is kept across pages.
- No change to docs/api-contract.yaml. No commit, no push.

## CHG-093 — 2026-12-06 18:02 — G2 approved for MS-1.4; re-size applied
- Developer approved the MS-1.4 specs with the proposed defaults for OQ-38 to OQ-54 and C-5 to C-7, and approved the re-size: barcodes and the label PDF (BE-061, UI-055) move from WB-1.4.3 to WB-1.4.4; points 8 / 7 / 8 / 6 (total 29).
- docs/api-contract.approved.yaml replaced by docs/api-contract.yaml. Batch files WB-1.4.3 and WB-1.4.4 and the milestone file updated. delivery.json stop_line 90 to 95 (developer's request). Usage reported by the developer: 5-hour 13%, 7-day 71%.

## CHG-092 — 2026-12-06 18:00 — MS-1.4 detailed specs written, waiting for G2
- tech-spec.md: TS-016, TS-018, TS-019 in full; TS-017 MS-1.4 detail; TS-020 WB-1.4.4 detail; section 3.7 (tables, indexes, named queries, migrations Ms14Products, Ms14ComplianceSeed, Ms14StockEngine, Ms14StockMasters); approval sequence; risks; contradictions C-5 to C-7; open questions OQ-38 to OQ-54 with proposed defaults.
- backend-scope.md: BE-050 to BE-063 in full; new BE-068 (tax on products), BE-069 (product images), BE-070 (PH-1 gate file shortcuts); BE-REV-028 to 032; BE-T-150 to 165.
- ui-scope.md: UI-044 to UI-056, UI-059 in full; new UI-064 (apply-to-selected picker); UI-REV-021, 022; UI-T-074 to 085; J-8; routes and menu.
- security.md: SEC-BE-019 to SEC-BE-022, SEC-UI-009; two threat rows; verification rows.
- api-contract.yaml: every MS-1.4 operation in full detail; new getProductDefaults; uploadFile purposes product-image and label-design; getFile size; responses StockConflict, StockRefused; MS-1.4 schemas.
- Batch files WB-1.4.1 to WB-1.4.4: scope items, concrete "Done when", size notes. Re-size proposal (not applied): barcodes BE-061/UI-055 from WB-1.4.3 to WB-1.4.4 (8/7/8/6, total 29).
- traceability.md: MS-1.4 rows list the new BE, UI and SEC items.
- Tags of existing items unchanged; new items NEW 2026-12-06 18:00. Not approved; no product code. On approval the developer copies api-contract.yaml over api-contract.approved.yaml. Contract not parsed or linted (no shell in this run). Time 18:00 assumed (no clock).

## CHG-091 — 2026-12-06 17:30 — MS-1.3 follow-ups closed
- Test database: Postgres of the test container runs with fsync, synchronous_commit and full_page_writes off (commit 3484bd0). Full backend run after it still to be done.
- Demo scripts MS-1.1 and MS-1.2: mail subject corrected to "Set your Kalagee password".
- Audit log history: the screen asks for 365 days and the API accepts up to 366 (AuditQueryService.MaxRangeDays); consistent by design (the extra day is room for a leap year), nothing to change.
- npm audit (admin): `npm audit fix` cleared the 10 moderate findings (typescript-eslint, shadcn and ts-morph chain, development only; package-lock.json updated). Lint, typecheck, 423 unit tests and build pass.
- Re-size of the plan: checked and not applied (README, Re-plans table). Acceptance of MS-1.3 on real products stays with WB-1.4.1.

## CHG-090 — 2026-12-06 16:50 — CI fix, second round: focus returns to the button on Cancel; test database host
- CHG-089 moved the focus to the plan list on every dialog close, so Cancel/Escape no longer returned to "Archive Starter" (CI e2e subscriptions.spec.ts:126). ConfirmButton now moves the focus on only after Confirm. e2e subscriptions 5/5, plans and related unit tests 112/112, lint and typecheck pass.
- Full backend run after CHG-089: 528/529; the one failure was again a database timeout while creating a test schema. Test fixture now connects to 127.0.0.1 instead of localhost (the container is published on IPv4 only). A new full run decides whether the timeouts are gone.

## CHG-089 — 2026-12-06 17:00 — CI fix: archive-plan focus race; test database command timeout
- CI admin job failed at plans.test.tsx:235 (focus after archive). The dialog's own focus return to the Archive button could land after the list took focus. ConfirmButton takes `focusAfterClose`; PlansPage passes its results region. 12 plan tests, 423 admin unit tests, lint and typecheck pass.
- Full backend run (concurrent with other work): 4 of 529 integration tests failed in schema creation with a command timeout (Npgsql default 30 s). Test fixture now sets CommandTimeout 120 s; the four classes pass (26/26). Cause of the earlier "connection timeouts" is most likely this command timeout under load; a clean full run is still to be seen.

## CHG-088 — 2026-12-06 15:20 — UI-043: Hallmark floor gates 48 and 67 cleared
- Dark theme tokens now sit under `[data-theme="dark"]` (theme.ts sets the attribute next to the `dark` class; check-tokens.mjs reads the new selector): gate 48 gone. Side-menu group headings are no longer uppercase: gate 67 gone. Visible change on the menu headings; developer may ask for caps back.
- Hallmark `sloplint --scope app`: 0 FAIL, 1 REFLEX (advisory), 6 ANSWERED. Admin lint, typecheck, token contrast, 423 unit tests and 42 theme/a11y/company-setup browser tests pass. UI-043: IMPLEMENTED.
- Still open: intermittent full-run connection timeouts (cause not established; a full backend run was started to observe it).

## CHG-087 — 2026-12-06 14:44 — MS-1.3 accepted by the developer
- The developer walked docs/demo/MS-1.3.md on their own computer, found it working and accepted milestone MS-1.3 (told in chat). MS-1.3 status: DONE.
- Committed as 9f9d13f (not pushed). Still open and carried forward: UI-043 Hallmark gates 48 and 67, intermittent full-run connection timeouts, acceptance #3 on real products (WB-1.4.1), plan re-size proposal (needs the developer's OK). MS-1.4 not started.

## CHG-086 — 2026-12-06 09:04 — WB-1.3.4 integration batch: MS-1.3 journeys, demo script, fixes
- BE-049: IMPLEMENTED (BE-T-104 company-setup journey, docs/demo/MS-1.3.md with 41 steps and data in docs/demo/data/MS-1.3). UI-043: IN-PROGRESS (J-7 mocked and live, 16 axe tests light/dark at 375 and 1280 px pass; Hallmark source gates 48 and 67 stay open, see HANDOFF decisions). TS-020 stays IN-PROGRESS (phase gate WB-1.4.4).
- Fix: adding or removing staff marks the subscription page's staff meter stale (staff api invalidates myBillingKeys.subscription; test added).
- Fix: "Confirm import" is disabled while a re-validation is on its way (dialog no longer vanishes on a quick click); test added.
- Tests: J-7 specs wait for the list heading before Import and for the re-check to end; live J-7 waits for the global category list; J-6 live spec picks the invite mail among all mails (earlier milestone file). Test fixture only: connection timeout 60 s, retry of set-up connection, spare thread pool threads (TestThreadPool.cs).
- docs/ui-scope.md J-7 wording: "Staff 0 of 5", then "Staff 1 of 5". Client guide docs/FEATURE.html refreshed.
- Tester (docs/test-results/WB-1.3.4.md): backend 810/810 in the second full run (first run 526/529, three timeouts or transient job error, passed on rerun); admin 423 unit, lint, typecheck, 123 mocked browser; smoke PASS. After the fixes: live J-7 passed 3 of 3 on one throwaway stack (including a database that already had Food), live J-6 1/1; admin suites and e2e rerun green.
- Open: intermittent full-run connection timeouts on this computer (cause not established); developer's manual checks listed in the test report; MS-1.3 acceptance #3 on real products waits for WB-1.4.1; Hallmark decision.
## CHG-085 — 2026-12-06 03:30 — WB-1.3.3 DONE: tax default changes, place of supply, masters import and export
- BE-045, BE-046, BE-047, BE-048, BE-066, UI-041, UI-042, UI-058, TS-015, SEC-BE-014, SEC-BE-018, SEC-UI-008, REQ-022: IMPLEMENTED. TS-014, REQ-062, REQ-085: IN-PROGRESS (products take part from WB-1.4.1; customer GSTINs with customers).
- Review round 3 fixes (xlsx limits): a data validation counts every range in its list; column settings bounded to 500,000 columns, unreadable spans refused; hyperlink cap raised from 1,000 to 10,000 cells so a supplier file with email links in every row is read. Not reviewed again (3-round limit).
- CORS now also exposes Content-Disposition, so the admin app can read download file names (done with review round 1).
- Tester PASS (docs/test-results/WB-1.3.3.md): batch 71/71, admin 421 unit and 106 mocked browser, live walk on a throwaway database. Full integration run 501/528, the 27 failed passed on rerun (26 show Npgsql timeouts; causes not established). After the round 3 fixes: batch 76/76, unit 271/271, architecture 10/10.
- Packages: ClosedXML 0.105.1 (MIT), CsvHelper 33.1.0 (MS-PL or Apache-2.0).
- Open: smoke on the developer's apps; manual checks in the test report; acceptance criterion 1 on real products waits for WB-1.4.1.

## CHG-084 — 2026-12-06 02:14 — WB-1.3.3 backend review fix round 2
- BE-046 stays IN-PROGRESS (SEC-BE-014). No contract or schema change.
- Files refused as unreadable before the workbook is loaded: array and data table formulas on any sheet; hyperlinks over 1,000 cells in total; table ranges over 100,000 rows in total; more than 10,000 defined names; more than 100,000 merged and data validation ranges; a hyperlink or table reference that cannot be read.
- Running out of memory while the library reads a workbook now answers file-unreadable (that catch only; no test).
- Confirm answers import-not-ready and a row fix import-not-editable without waiting for the lock of a job that is not in preview; both check again under the lock.
- Builder: Release build with warnings as errors and format check pass; unit 266/266; architecture 10/10; integration (Batch=WB-1.3.3) 30/30.

## CHG-083 — 2026-12-06 01:54 — WB-1.3.3 backend review fix round 1
- BE-046, BE-047, BE-048 stay IN-PROGRESS. No contract or schema change.
- Units import: changing or removing a saved conversion needs units:delete of the acting user, else the row is invalid (`forbidden` on convertsTo) at preview, fix and confirm.
- Jobs: confirm and revalidate wait for the lock of the job; a row fix checks again that the job is still in preview; the worker queues a locked job again after 1 s.
- Files: worksheets and shared strings are counted while streaming, before the workbook is loaded: 600,000 cells and 100,000 rows over all sheets; shared strings at most 600,000 of 32,767 characters; first sheet refused above twice the row limit (the exact 5,000 cap stays) or with a value beyond column 100. CSV records above 100 columns are unreadable. Unpacked limit stays 50 MB.
- API: CORS exposes Content-Disposition (orchestrator change, kept).
- Known shortcuts: shortcut(BE-046) validation holds row locks for the whole pass (about 20 s for 5,000 rows); shortcut(BE-046) one queue and worker for all companies, a per-company cap needs a problem code in the contract.
- Builder: Release build with warnings as errors and format check pass; unit 258/258; architecture 10/10; integration (Batch=WB-1.3.3, permission and unit tests) 44/44.

## CHG-082 — 2026-12-06 01:46 — WB-1.3.3 admin web: review fix round 1
- UI-041, UI-042, UI-058 stay IN-PROGRESS.
- DataTable calls the cell functions instead of mounting them, and keys rows by record id: a row button keeps focus after its dialog closes, and an open confirmation keeps its state. The data-fix focus workaround in ImportPreview was removed.
- Import job: focus stays on the state region after Re-validate; unique keys for repeated row errors; a failed job no longer shows the error code, and `forbidden` says the permission is missing. Rate history asks for 360 days.
- Builder: lint, typecheck and build pass; unit 421/421; whole mocked browser suite 106/106. Not run against the real API.

## CHG-080 — 2026-12-06 01:34 — WB-1.3.3 backend (part): import and export framework; categories, brands, units, suppliers
- BE-046, BE-047, BE-048: NEW → IN-PROGRESS. REQ-022 traceability row: NEW → IN-PROGRESS.
- Built: downloadImportTemplate, uploadImport, getImportJob, listImportRows, fixImportRow, revalidateImport, confirmImport, exportEntity; background worker and the import-cleanup job; definitions that apply rows through the master services; permission by entity; SafeCsv moved to Application/Common; export, purge and grants for import_jobs and import_rows. Migration Ms13ImportExport removed and generated again with these two tables (it had not been applied to a developer database).
- New packages (Infrastructure only): ClosedXML 0.105.1 (MIT), CsvHelper 33.1.0 (MS-PL or Apache-2.0; 34.x is a rewrite with another API and was not taken). Transitive: ClosedXML.Parser, DocumentFormat.OpenXml and .Framework, ExcelNumberFormat, RBush.Signed, System.IO.Packaging (MIT), SixLabors.Fonts 1.0.0 (Apache-2.0). No vulnerable package reported (OQ-34).
- Known shortcut: shortcut(BE-046) one import worker inside the API process (SD-010).
- Builder: Release build with warnings as errors and format check pass; Batch=WB-1.3.3 50/50, 0 skipped (architecture 1, unit 25, integration 24); unit 251/251; architecture 10/10. Full integration run 515/522: 1 failure in the extended permission test (fixed, class 11/11) and 6 from Npgsql connection timeouts or the 500s of those runs, all passed on rerun.

## CHG-081 — 2026-12-06 00:36 — WB-1.3.3 admin web: default change dialog and rate history, import wizard, export menu
- UI-041, UI-042, UI-058: NEW → IN-PROGRESS.
- Built on the approved contract and mocks: /settings/tax gains Defaults and Rate history tabs and a confirmation for a changed default rate; routes /imports/new and /imports/:jobId; Import and Export on categories, brands, units and suppliers.
- Known shortcut: shortcut(UI-058) rate history shows the last 12 months only.
- Builder: lint, typecheck and build pass; unit 419/419 (imports 14/14 rerun after the last focus fix); mocked browser @WB-1.3.3 11/11 and whole mocked suite 106/106. Not run against the real API.

## CHG-079 — 2026-12-06 00:24 — WB-1.3.3 backend (part): tax rate change record and history, place of supply
- BE-045, BE-066: NEW → IN-PROGRESS.
- Built: updateCompanyTaxDefaults records a change of the rates in tax_rate_changes (same transaction) and calls the port IProductTaxRates; listTaxRateChanges; calculatePlaceOfSupply; the Domain rules TaxDefaultPolicy and PlaceOfSupply; migration Ms13ImportExport (so far only tax_rate_changes, append-only for the application role; import_jobs and import_rows are added to it later); export, purge and grants for the new table. applyTaxDefaultToProducts stays unmapped (OQ-21).
- Known shortcut: shortcut(BE-066) NoProductTaxRates, so productsUpdated is 0 until WB-1.4.1; shortcut(BE-044) removed.
- Builder: Release build with warnings as errors and format check pass; unit 233/233; architecture 9/9; integration (Batch=WB-1.3.3, cross-tenant, contract, offboarding, tax, permission and persistence classes) 124/124. Full integration suite not run.

## CHG-078 — 2026-12-06 00:03 — WB-1.3.2 DONE: categories, brands, suppliers, tax master, company tax defaults
- BE-039, BE-040, BE-042, BE-043, BE-044, UI-036, UI-037, UI-039, UI-040, TS-013, REQ-020, REQ-021: IMPLEMENTED. TS-014, REQ-062, REQ-085: IN-PROGRESS (WB-1.3.3).
- Admin review fixes (round 1): a saved sub-category keeps its own compliance profile until it is moved (new UI-T-069 case); UI-T-071 reopens with a new query cache.
- Tester PASS (docs/test-results/WB-1.3.2.md): Done-when check passed; batch 30/30; unit 226/226; architecture 9/9; admin 398 unit plus the added case, 95 mocked browser; live walk on a throwaway stack. Full integration run 485/499, failed tests passed on rerun (11 show Npgsql connection timeouts; the cause of the other 3 is not established). Whole-assembly coverage not measured.
- Open: smoke on the developer's apps; CA to confirm the seeded rates; low findings F3 to F5.
- Decision taken for the developer (away): tax defaults stay Company Admin only, as the approved contract says; UI-040 text records the built behaviour.

## CHG-077 — 2026-12-05 23:01 — WB-1.3.2 backend review fix round 1
- Company tax defaults take CGST and SGST with 3 decimals (numeric(6,3), validator), so the seeded 0.25 % rate can be saved; IGST stays at 2. Changed inside the uncommitted migration Ms13CatalogueAndTax; a local database that already applied it must be recreated. TS-014 and data model text updated; the contract allows it.
- A global category with company categories under it can no longer be moved under another one (422 category-in-use), enforced by database triggers in the same migration; no cross-tenant query. BE-T-140 and BE-T-143 extended.
- Builder: Release build with warnings as errors and format check pass; WB-1.3.2 filter 30/30 (16 unit, 14 integration); unit 226/226; architecture 9/9; contract and cross-tenant 7/7; migration and database role classes 39/39; company setup, global category and offboarding classes 39/39. The full integration suite was not repeated after this round (last full run in CHG-075).

## CHG-076 — 2026-12-05 22:49 — WB-1.3.2 admin screens: categories, brands, suppliers, tax settings
- UI-036, UI-037, UI-039, UI-040: NEW → IN-PROGRESS. Traceability rows REQ-020, REQ-021, REQ-062, REQ-085 were already IN-PROGRESS.
- Built (apps/admin): /masters/categories, /masters/brands, /masters/suppliers (list, new, edit) and /settings/tax (the Master Configuration link now opens it); menu entries Categories, Brands, Suppliers and Tax; types regenerated; MSW and browser mocks with dummy data.
- Where the screens follow the approved contract instead of the screen scope (to decide): the company tax defaults read and save admit the Company Admin only, so staff with tax:view and a 'login as' session see a notice instead of a read-only form (UI-040, UI-T-071); tax defaults have no tax type; HSN results have no usual rate; brands have no active flag; a version conflict is 409, not 412.
- Builder: lint, typecheck, build pass; unit 398/398; mocked browser @WB-1.3.2 10/10 and the full mocked run 95/95; secret scan clean. Not tested against the real API.

## CHG-075 — 2026-12-05 22:03 — WB-1.3.2 backend: categories, brands, suppliers, tax master, company tax defaults
- BE-039, BE-040, BE-042, BE-043, BE-044: NEW → IN-PROGRESS. REQ-021, REQ-062, REQ-085 traceability rows: NEW → IN-PROGRESS.
- Built: category, brand and supplier routes; tax systems, rates and HSN reads; company tax defaults and TaxCalculator; compliance profile list for any signed-in user; migrations Ms13CatalogueAndTax and Ms13TaxSeed (seed rates still to be confirmed by the CA, OQ-31; HSN descriptions written for this product); export, purge and grants for the four new tenant tables; a global category with company categories under it cannot be deleted (422 category-in-use). The Master Configuration default_tax row now reflects the company tax defaults; shortcut(BE-037) removed.
- Known shortcut: shortcut(BE-044) no rate change record and no product follows the default yet, so productsUpdated is 0 (BE-066, WB-1.4.1).
- Builder: Release build with warnings as errors and format check pass; WB-1.3.2 filter 29/29; unit 226/226; architecture 9/9; TaxCalculator line and branch coverage 100%. Full integration run 477/498; of the 21 failures 5 were from this batch and are fixed (generated required fields of CompanyTaxDefaultsSaved; the cross-tenant suite needed the new modules in its plan and a higher company burst limit) and 16 passed on rerun (mostly Npgsql timeouts).

## CHG-074 — 2026-12-05 21:29 — Inactive feature message also says keys are needed (finding F1 of WB-1.3.1)
- Developer decision. Admin app only: when a feature is inactive for missing details and a required key is also missing, the badge and messages say "Details and keys needed". No API or contract change. New UI-T-035 case; lint, typecheck, 366 unit, build, 85 mocked browser tests pass. REQ-060: IN-PROGRESS → IMPLEMENTED (the default tax rates shown in the table arrive with WB-1.3.2, shortcut(BE-037)).

## CHG-073 — 2026-12-05 20:31 — WB-1.3.1 DONE: company settings, Master Configuration, subscription view, units
- BE-036, BE-037, BE-038, BE-041, UI-033, UI-034, UI-035, UI-038, TS-012, SEC-BE-012, SEC-BE-017, REQ-059: IMPLEMENTED. REQ-020, REQ-060, REQ-NFR-008, TS-013: IN-PROGRESS (other batches; REQ-060 also waits for the F1 decision).
- Tester PASS (docs/test-results/WB-1.3.1.md): Done-when check passed (Release); full backend 700/705, the 5 failures passed on rerun (Npgsql timeouts; MilestoneJourney judged the same, cause not established); admin 365 unit, 85 mocked browser; live walk on a throwaway stack.
- Open F1: on a company with nothing saved, switching WhatsApp on says "Details needed" rather than that keys are needed (follows TS-012 step 7). Developer to decide.
- Minor: contract FeatureSecretWrite.value minLength 4, server requires 8. Text clarified: TS-012 step 9, renewalDate description. Client guide updated.

## CHG-072 — 2026-12-05 19:39 — WB-1.3.1 backend review fix round 1
- A company secret (scope company:<id>) is now audited under its company, so it is in the company's trail, export and purge (BE-T-136 extended).
- getMySubscription: renewalDate only for a trial, active or grace subscription that is not cancelled at the end (OQ-37); expired and cancelled ones show none. Test added (BE-T-093).
- Documents aligned with the built and approved behaviour: BE-036 and SEC-BE-017 name RequireCompanySetup (Company Admin or 'login as'); comment on x-auth of the six company setup operations in both contract files (no schema change); BE-T-091 says 409 conflict-version, BE-T-135 401 session-expired.
- Known shortcuts of the batch: shortcut(BE-036) the invoice number example uses the platform calendar and an April financial year; shortcut(BE-037) the default company tax is always "not set" until the tax defaults arrive (WB-1.3.2).
- Review minors accepted, not fixed: getMySubscription runs extra subscription queries; ix_units_company_id duplicates the leading column of ux_units_company_code.

## CHG-071 — 2026-12-05 19:31 — WB-1.3.1 admin screens
- UI-033, UI-034, UI-035, UI-038: NEW → IN-PROGRESS (company settings tabs, Master Configuration and key sheet, plan and usage summary, units and conversions).
- New shared Switch, secret field, save-problem and unsaved-changes guard; API types regenerated. Builder: lint, typecheck, 360 unit tests, build, 85 mocked browser tests pass. Not run against the live API.
- A password field label tripped the secret scan; marked secret-scan:ignore.

## CHG-070 — 2026-12-05 19:24 — WB-1.3.1 backend unit 2: Master Configuration and the company subscription view
- BE-037: NEW → IN-PROGRESS (Master Configuration, company keys, active rule, key access events, IFeatureGate)
- BE-038: NEW → IN-PROGRESS (company subscription view: plan, usage against limits, renewal date)
- REQ-060 traceability row: NEW → IN-PROGRESS
- Built: migration Ms13MasterConfiguration (a second WB-1.3.1 migration; table, index, defaults, purge grant); getMasterConfiguration, updateMasterConfigurationFeature, getMySubscription; security event secret-used; master_configuration in the offboarding export and purge.
- Choices where the spec is silent or differs: Master Configuration admits a 'login as' token (TS-012 step 9, as for settings); getMySubscription refuses it, like the subscription invoices on the same page; settings sent in a save replace the saved ones, left out they stay; a company that never had a subscription counts as having eCommerce (as for modules).
- Tests (Release): Batch=WB-1.3.1 41 passed, 0 failed, 0 skipped; focused run with cross-tenant, architecture, contract, permission, database-role, migration and plan-limit tests: unit 28, architecture 9, integration 73 passed. Build -warnaserror and dotnet format clean. run/secret-scan.ps1 reports one possible secret in apps/admin/src/features/company-settings/features.ts (admin work running in parallel, not changed here).
- Known shortcuts: shortcut(BE-037) the default company tax is always "not set" and shows no rates until company_tax_defaults arrives (WB-1.3.2).

## CHG-069 — 2026-12-05 17:23 — WB-1.3.1 backend unit 1: units and company settings
- BE-041: NEW → IN-PROGRESS (units, conversions, conversion service)
- BE-036: NEW → IN-PROGRESS (company profile and settings, idle-timeout override, logo upload)
- Built: migration Ms13CompanySetup (company_settings, units, unit_conversions); routes for profile, settings, units, conversions and convert. Pulled forward from BE-037 because the bank number needs it: purge of company-scope secrets and the purge grant on secret_values.
- Differences from the spec text: profile and settings routes admit a 'login as' token (TS-012 step 9) through a new CompanySetup policy; stale version is 409 and an idle session is 401 session-expired, as in the contract (BE-T-091 says 412, BE-T-135 says session-idle); approvalValue maximum is the contract's 99999999 (TS-012 says 99,999,999.99).
- Known shortcuts: shortcut(BE-036) the invoice number example uses the platform calendar and an April financial year.

## CHG-068 — 2026-12-05 17:17 — G2 approved for MS-1.3 with the default answers
- The developer approved the MS-1.3 specs (CHG-067) with the defaults of OQ-21 to OQ-37. docs/api-contract.yaml copied over docs/api-contract.approved.yaml. OQ-31 (tax rates, HSN list) and OQ-35 still need the CA before PH-2 bills; OQ-34 licences are verified when the packages are added.
- WB-1.3.1 not started: the project's weekly usage share is used. No product code.

## CHG-067 — 2026-12-05 17:05 — MS-1.3 detailed specs written, waiting for G2
- Documents only (spec-writer agent). TS-012 to TS-015 and TS-020 (WB-1.3.4) in full, tables and indexes (tech-spec 3.6), OQ-21 to OQ-37; api-contract MS-1.3 operations detailed, 3 added (listReferenceComplianceProfiles, deleteUnit, deleteUnitConversion); BE-036 to BE-049, BE-066, UI-033 to UI-043, UI-058, SEC-BE-012/014/017/018, SEC-UI-008, SEC-015; "Done when" and acceptance map in Batch-1 to Batch-4. Tags unchanged (items stay NEW).
- Checked: the contract parses (openapi-typescript). oasdiff against the approved contract reports 23 errors, all on operations that were outline-only there; on approval docs/api-contract.yaml replaces docs/api-contract.approved.yaml. Not reviewed line by line.
- Not approved. No product code. WB-1.3.1 stays PLANNED.

## CHG-066 — 2026-12-05 16:23 — Inter font in the admin app
- Developer request. Added @fontsource-variable/inter 5.3.0 (OFL-1.1), served from the app itself; tabular digits. DES-020 changed and implemented.

## CHG-065 — 2026-12-05 16:10 — Visible product name renamed from Kalgee to Kalagee
- Developer request. Changed: admin screens and page title, Razorpay window name, emails and notices, client guide, DES-001. Unchanged: code namespaces, solution and folder names, database names and users, cookie, header and storage keys, file storage folder, GitHub repository.

## CHG-064 — 2026-12-05 16:05 — Removed the "* Required" legend from every form
- Developer request. The red asterisk on field titles and the highlight are unchanged. REQ-149, UI-062 text updated.

## CHG-063 — 2026-12-05 15:58 — WB-1.3.0 DONE: Slate theme, light and dark, required fields
- Built UI-060 to UI-063; review APPROVED (5 minor, all fixed); tester PASS: 333 unit, 75 browser tests, lint, typecheck, build (docs/test-results/WB-1.3.0.md). Not run: e2e-live, e2e-smoke, Semgrep, gitleaks; no real screen reader, Firefox or Safari.
- REQ-148, REQ-149, TS-024, UI-060 to UI-063, SEC-UI-007, SD-113, DES-010/012/013/014 [IMPLEMENTED]; REQ-NFR-004 [IN-PROGRESS] (storefront still to come). BUG-008 logged (low, pre-existing). next-themes removed.
- Secret-scan false positive marked in required-fields.test.tsx. Feature guide updated. Nothing committed.

## CHG-062 — 2026-12-05 15:18 — G2 approved; WB-1.3.0 started
- Developer approved the documents and asked to build. REQ-148, REQ-149, TS-024, UI-060 to UI-063 [IN-PROGRESS].

## CHG-061 — 2026-12-05 15:16 — Developer answers before G2
- REQ-149, DES-013: the asterisk sits directly after the field title ("Name*"). System stays the default theme (REQ-148, no change). Documents not yet approved.

## CHG-060 — 2026-12-05 15:11 — Slate theme and required fields: documents (gate G1 passed, awaiting G2)
- Added REQ-148, REQ-149 [NEW]; REQ-NFR-004 [CHANGED] (light and dark).
- design-brief: DES-010, DES-012 [CHANGED]; DES-013, DES-014, DES-031 [NEW]. SystemDesign SD-113; tech-spec TS-024; ui-scope UI-060 to UI-063, UI-REV-017/018, UI-T-061 to UI-T-066; security SEC-UI-007.
- Plan: WB-1.3.0 added to MS-1.3 (7 points); redate.mjs reads a Batch-0 folder. No API, backend, mobile or cloud change. No application code changed.

## CHG-058 — 2026-12-05 14:05 — UI redesign preview (proposal only)
- Added docs/design/ui-preview.html: three design directions (Clarity, Command, Slate), each light and dark, with dummy data, for the developer to pick one.
- No application code, token, requirement or scope item changed. DES-012 (light only) stays until a design is picked.

## CHG-002 — 2026-11-14 11:00 — PH-1 specs (MS-1.1 full detail; MS-1.2 to MS-1.4 item level), awaiting gate G2
- tech-spec.md: added TS-001 to TS-020 [NEW] (TS-001 to TS-007 full design for WB-1.1.1 to WB-1.1.5; TS-008 to TS-016, TS-018 to TS-020 item level; TS-017 stock engine full design: data model, ordered `FOR UPDATE` item locks + CHECK constraints, FEFO algorithm, failure cases, tests); MS-1.1 table definitions, index table naming the query each index serves, stock indexes, sequence diagrams, open questions OQ-T1 to OQ-T11 and contradictions C-1 to C-4. Template placeholder TS-001 replaced.
- api-contract.yaml: 48 MS-1.1 `/v1` operations with full schemas, problem responses and `x-permission`/`x-auth` [x-status NEW]; 120 MS-1.2 to MS-1.4 operations as `x-detail: outline` [x-status NEW]; `getHealth` re-stamped (x-implements REQ-NFR-011).
- backend-scope.md: added BE-001 to BE-063 [NEW] (BE-001 to BE-020 full detail, incl. local-dev docker-compose and CI in BE-006), BE-REV-001 to BE-REV-023, BE-T-001 to BE-T-122.
- ui-scope.md (App: admin): added UI-001 to UI-056 [NEW] (UI-001 to UI-019 full detail with states), UI-REV-001 to UI-REV-016, UI-T-001 to UI-T-057, E2E journeys J-1 to J-8; storefront not in PH-1.
- mobile-scope.md: "Not applicable for PH-1; the ERP Mobile App is PH-6", with the PH-1 API commitments the app depends on.
- cloud-scope.md: "Not applicable until the hosting provider is decided (SD-010, needed before MS-5.3)"; local-dev items moved to BE-006.
- security.md: threat model; added SEC-001 to SEC-008, SEC-010 to SEC-015, SEC-020 to SEC-022, SEC-BE-001 to SEC-BE-014, SEC-UI-001 to SEC-UI-006 [NEW]; SEC-MOB and SEC-CL not applicable yet; risks R-1 (no database row-level security) and R-2 (Super Admin without MFA) need a decision. Template placeholders replaced.
- traceability.md: Tech spec, Scope items and Security columns filled for the 38 PH-1 requirements and 7 PH-1 non-functional requirements.
- No REQ status changed.

## CHG-001 — 2026-11-14 10:25 — Requirements imported from FeatureListing v1.5 and the delivery plan
- Added REQ-001 to REQ-147 [NEW]: 128 Release 1 requirements tagged with phase and work batch (PH-1: 38, PH-2: 21, PH-3: 20, PH-4: 22, PH-5: 12, PH-6: 15) and 19 Release 2 requirements tagged `@backlog` with priority Won't now.
- Added REQ-NFR-001 to REQ-NFR-014 [NEW] (tenant isolation, security, responsive UI, audit trail, backups, GST and DPDP compliance, mobile-ready APIs, scale, run kit, mobile qualities and performance, accessibility).
- Kept REQ-DOC-001 unchanged.
- Filled vision, users and roles, out of scope and the assumptions/constraints/open questions table (16 rows).
- traceability.md: one row per REQ, REQ-NFR and REQ-DOC-001 with phase and work batch.

## CHG-000 — 2026-11-14 10:20 — Project initialised
- Created: requirements.md, SystemDesign.md and the document set from templates.

## 2026-11-15: G2 approved (CHG-003)
- G2 approved by the developer; PH-1 set ACTIVE. Suggested decisions kept as written; open questions carried forward (see SystemDesign section 8, tech-spec OQ-T1..T11).

## WB-1.1.1 frontend — 2026-11-15 10:35 — Admin app scaffold, design system, shell and API client (fe-builder)
- UI-001: NEW → IN-PROGRESS (builder started: tokens, shadcn components, responsive shell, empty dashboard, 404, route error, token contrast check, Playwright smoke).
- UI-002: NEW → IN-PROGRESS (builder started: client generated from the contract, QueryClient, problem-details handling, MSW handlers).
- design-brief.md section 2: derived palette and WCAG AA contrast table recorded (replaces "not generated yet").
- Known shortcuts: shortcut(UI-001) company name and user menu are placeholders until the auth session (UI-003); Hallmark lint not available, replaced by eslint-plugin-jsx-a11y plus `scripts/check-tokens.mjs`.
- UI-001 Hallmark carry-over (2026-11-15): sloplint FAILs fixed (10a transition-all named, 20 stamp, 27 motion-reduce, 67 tracking); 7b surfaces tinted to #FBFCFE (contrast table in design-brief.md section 2 re-derived) and on-* labels waived; F16 and F23 done.

## WB-1.1.1 backend — 2026-11-15 10:43 — Solution skeleton, persistence, tenancy, platform plumbing, API conventions, run kit and CI (be-builder)
- BE-001: NEW → IN-PROGRESS (builder started)
- BE-002: NEW → IN-PROGRESS (builder started)
- BE-003: NEW → IN-PROGRESS (builder started)
- BE-004: NEW → IN-PROGRESS (builder started)
- BE-005: NEW → IN-PROGRESS (builder started)
- BE-006: NEW → IN-PROGRESS (builder started)
- Fix round 1 (code review): idempotency loser re-reads with one bounded retry; security headers and CORS re-applied on 500 problems; plain-object results completed as 200, IResult without status fails loudly; fingerprint covers path + query + company; 1 MB limit on keyed requests (413); 5xx logs type and traceId only outside Development; mailpit healthcheck verified.
- Fix round 1 (test): F-1 run/run.json prepare step now sets its own ConnectionStrings__Default (no password) and PGPASSFILE=dev.pgpass (new dev-only pgpass file, same value as the compose default; avoids a password-in-string pattern so secret-scan stays unweakened); F-2 Permissions-Policy header added; G-1 DomainEntityTests (Domain unit coverage 100%); G-4 HstsTests (SEC-002, https request in Production).
- Known shortcuts: shortcut(BE-005) the idempotency record is completed in a write after the endpoint, not in the endpoint's transaction (a crash leaves the key in progress until it expires; upgrade when WB-1.1.3 can pass an ambient transaction); shortcut(BE-005) the key is optional, anonymous requests skip idempotency and the replay does not repeat the Location header (upgrade when WB-1.2.x adds required keys). New: a chunked body over 1 MB (no Content-Length) hits the buffer limit as an IOException, not a 413 (upgrade with a Kestrel MaxRequestBodySize policy); a live second race after the one retry returns 409 in-progress.

## CHG-004 2026-11-15 12:30: WB-1.1.1 close-out (partial, two manual confirmations pending)
- BE-001: IN-PROGRESS → IMPLEMENTED (review round 2 approved, tests pass)
- BE-002: IN-PROGRESS → IMPLEMENTED
- BE-003: IN-PROGRESS → IMPLEMENTED
- BE-004: IN-PROGRESS → IMPLEMENTED
- BE-005: IN-PROGRESS → IMPLEMENTED (known shortcuts recorded above)
- UI-002: IN-PROGRESS → IMPLEMENTED
- TS-001: NEW → IMPLEMENTED
- BE-006 stays IN-PROGRESS: the real start.cmd run (BE-T-020) is a USER-RUN check; see docs/test-results/WB-1.1.1.md section 5.
- UI-001 stays IN-PROGRESS: the Hallmark lint named in its acceptance criterion is not installed; the contrast check and axe scans (0 violations) stand in. Developer decides: accept the stand-in or install Hallmark.
- Test results: docs/test-results/WB-1.1.1.md (verdict PASS (MANUAL PENDING), 88 dotnet tests, 28 vitest tests, 9 Playwright tests incl. axe).
- BE-006: IN-PROGRESS → IMPLEMENTED (2026-11-15 12:40): the developer ran start.cmd and confirmed in chat that the API health check and the admin shell both answered (BE-T-020 / acceptance criterion 1, USER-RUN).
- UI-001: IN-PROGRESS → IMPLEMENTED (2026-11-15 14:05): Hallmark source-tier lint 0 FAIL (6 REFLEX 7b waived on the record: white label text on saturated fills; 3 optional WARN 29 glass overlays left), contrast 15 pairs AA, axe 0 violations, 28 vitest and 9 Playwright tests pass. Caveat: Hallmark's render tier did not run (it needs puppeteer-core, not installed), so render gates F17-F20, 23 and 44 are unverified.

## CHG-005 2026-11-15 14:30: spec defaults accepted
- Developer said "use your defaults" for the open spec questions: OQ-T1 (30 min inactivity, company override), OQ-T2 (15 min lock after 5 failures), OQ-T3 (8-128 chars, no composition rules), OQ-T4, OQ-T6 (5,000 INR approval value), OQ-T7 (600 requests/min), OQ-T9, OQ-T11, and contradictions C-2 (test GSTIN ends in 8), C-3, C-4. OQ-T5 (PAN rule) stays with the CA; OQ-T8 (expired batches in FEFO) is decided for PH-1 only and must be settled with the CA before PH-2 sales; OQ-T10 (row-level security) not built in PH-1, R-1 stays open.
- .gitignore: .idea/ ignored (personal IDE settings).

## WB-1.1.2 frontend: 2026-11-28 18:10: Authentication and sessions in the admin app (fe-builder)
- UI-003, UI-004, UI-005, UI-006, UI-007, UI-008: NEW → IN-PROGRESS (tagged 2026-11-15 13:55 by the first builder run, finished 2026-11-28: session layer, protected routes, login, forgot / reset / set password, change password, active sessions, inactivity timer, signed-in user and sign-out in the shell).
- Fixed while finishing: unit tests timed out on cold lazy imports and the first ESLint load; e2e files failed the node type check (build broken); Zod probed eval under the CSP of SEC-UI-004 (jitless); primary and destructive button hover colours were below 4.5:1; the open user menu failed axe aria-hidden-focus (now non-modal).
- Tests: 107 vitest tests (lines 96.7%), 28 Playwright tests incl. axe and a CSP run on the production build (API mocked), sloplint 0 FAIL (4 WARN). Journey J-2 against the real API and Mailpit is not yet run.
- Follow-up (rate limit on `POST /v1/auth/refresh`): a 429 no longer signs the user out; one retry after `Retry-After` (capped at 5 s), then the request fails and the session stays; API types regenerated; 4 tests added.
- Known shortcuts: shortcut(UI-003) the role-kind route wrappers show an inline denied message until UI-009 adds the 403 page; shortcut(UI-007) one page of 100 sessions, no pager.

## WB-1.1.2 backend: 2026-11-28 18:30: Authentication and sessions API (be-builder)
- BE-007, BE-008, BE-009, BE-010: NEW → IN-PROGRESS (tagged 2026-11-15 13:59 by the first builder run, finished 2026-11-28: users and Argon2id hashing, Super Admin seeder, login, JWT, refresh rotation with reuse detection, web cookie / mobile body, lockout and rate limits, session check with idle timeout, session list and logout, push tokens, forgot / reset / invite / change password, email sender, migration `Authentication`).
- Carried over from WB-1.1.1: a chunked body over 1 MB with an Idempotency-Key returns 413; a failure inside the exception handler is logged.
- New packages: Konscious.Security.Cryptography.Argon2 1.3.1 (MIT), Microsoft.AspNetCore.Authentication.JwtBearer 10.0.15 (MIT), Microsoft.IdentityModel.JsonWebTokens 8.19.2 (MIT).
- Also changed: `GET /health` status is an enum (same JSON, matches the contract); JSON numbers sent as strings are refused; CORS allows credentials for the configured origins; contract test compares request and response properties, types, enums and required.
- Tests: 223 pass (8 architecture, 81 unit, 134 integration).
- Existing development database: apply the new migration with `start.cmd -Reinstall` (the run kit runs the prepare step only once). Super Admin: set `Seed:SuperAdmin:Email` and `Seed:SuperAdmin:Password` with `dotnet user-secrets --project src/Kalgee.Api`.
- Security fix round 1 (2026-11-28 18:57): login and change-password count the attempt before the password check and never clear a lock set by another request; known and unknown identifiers share one failure-decay rule (column `users.last_failed_login_at`, migration `LastFailedLogin`); password reset is one transaction; `POST /v1/auth/refresh` limited to 30 per minute per IP (429 added to the contract); refresh refuses a user who is not active; push-token unique races are retried. Tests: 242 pass (8 architecture, 85 unit, 149 integration).
- Known shortcuts: shortcut(BE-008) security events are in the structured log only until `audit_log` exists (WB-1.1.3); shortcut(BE-008) lockout counters for unknown identifiers and rate limits are in memory of one instance (the 15 s session cache is also per instance); shortcut(BE-010) the email queue is in memory, no retry, plain SMTP without sign-in until WB-1.2.4; shortcut(BE-005) idempotency key optional (unchanged); shortcut(BE-008) refresh reuse detection covers only the immediately previous token; shortcut(BE-010) forgot-password answers a few ms later for known active accounts; shortcut(BE-005) forwarded headers are trusted from loopback proxies only, configure when hosting is decided (SD-010); shortcut(BE-008) more than 5 simultaneous correct logins of one account can get 429.
- Security fix round 2 (2026-11-28): sign-in is refused when the password or status changed between the check and the save (BE-008); change-password is one transaction (BE-010); 409 `conflict-version` declared on login and change-password in the contract.

## CHG-006 2026-11-28 19:00: spec wording after the WB-1.1.2 security review
- SEC-012: NEW → CHANGED: only `refreshToken` is cookie-authenticated; `logout` uses the bearer header (review finding 10).
- BE-T-027 and TS-002 login step: an invited user without a password answers 401 `invalid-credentials`, not 403 (review finding 11, SEC-BE-002).
- WB-1.1.3 note: BE-T-048 ("login before set-password") must follow the same rule.

## CHG-007 2026-11-28 19:49: WB-1.1.2 close-out
- BE-007, BE-008, BE-009, BE-010, UI-003, UI-004, UI-005, UI-006, UI-007, UI-008: IN-PROGRESS → IMPLEMENTED; TS-002: NEW → IMPLEMENTED.
- Security review: 3 rounds, approved. The two last minor findings were fixed (change-password during a rehash; a refresh 5xx keeps the session).
- Independent test: PASS (docs/test-results/WB-1.1.2.md): 250 dotnet, 116 vitest, 28 mocked Playwright tests, live journeys against the real API and Mailpit.
- One cross-tab timer unit test was flaky (delivery order between channels); made deterministic enough with a short real wait, 5 clean runs.
- F-1 (new migrations skipped on an existing dev database) was first carried over; fixed the same day, see CHG-008.

## CHG-008 2026-11-28 20:24: fixes found while checking the running app
- BE-006: database migrations now run on every API start (run/run.json); the unused dev.pgpass file is removed. Verified against a throwaway PostgreSQL: all migrations apply, a second run is a no-op.
- UI-003: the user menu is wider, so "Change password" no longer wraps.
- Test: the forgot-password browser test raced the lazy page load (3 of 25 runs failed); it now waits for the page. 140 of 140 over 5 repeats.
- Docs: CLAUDE.md type-check command for the web apps; apps/admin/DESIGN.md menu rule.
- Checked by hand in the running app: sign in, stay signed in after reload, sessions list and log out one session, change-password screen, sign out. Known: GET /v1/me answers 404 until WB-1.1.3.

## CHG-009 2026-11-29 00:30: WB-1.1.3 backend (roles, permissions, staff, audit trail, profile and files) (be-builder)
- BE-011, BE-012, BE-013, BE-014, BE-015: NEW → IN-PROGRESS (builder started and built; waiting for review and independent test). Build -warnaserror, format check and 287 tests pass (8 architecture, 94 unit, 185 integration).
- Database: migration `AccessAuditAndFiles` (modules, admin_roles, admin_role_permissions, roles, role_permissions, user_roles, audit_log with append-only trigger, files, users.admin_role_id and photo_file_id, companies.permissions_version).
- API: /v1/me (GET, PATCH), /v1/me/permissions, /v1/files, /v1/modules, /v1/roles, /v1/staff, /v1/audit-log, /v1/platform/admin-roles.
- Contract (additions only): createStaff gains 404; updateStaff and deactivateStaff gain 422.
- Security events are now stored in audit_log as well as the log (replaces shortcut(BE-008) log only).
- F-3 fixed on the server: an anonymous endpoint called with a bearer token no longer updates last_activity_at.
- Stricter than the specs, to be confirmed: a caller who is not the Company Admin can only grant, assign and manage within their own permissions; nobody manages their own account through the staff endpoints.
- Known shortcuts: shortcut(BE-013) no staff plan limit until BE-024; shortcut(BE-015) local disk file storage until WB-1.2.4; shortcut(BE-015) company users cannot read a platform company-logo file until WB-1.1.4; shortcut(BE-015) an upload retried with a new multipart boundary under the same Idempotency-Key gets 422.

## CHG-010 2026-11-29 01:00: WB-1.1.3 admin UI (permissions menu, roles, staff, profile, history, Company Admin roles) (fe-builder)
- UI-009, UI-010, UI-011, UI-012, UI-013, UI-014: NEW → IN-PROGRESS (tagged 2026-11-29 00:38; built, waiting for review and independent test).
- API client regenerated from the contract. The shared 403 page replaces shortcut(UI-003).
- Tests: npm run lint, typecheck, build pass; 160 vitest pass (UI-T-010 to UI-T-015 included, line coverage 96.8 %); 33 Playwright tests pass on the mocked API (journey J-3 and axe on the new screens); Hallmark source lint 0 FAIL, 4 WARN. Not run against the real API.
- Known shortcuts: shortcut(UI-011) role pickers and filters offer the first 100 roles; shortcut(UI-011) for a staff caller the grant ceiling is read role by role (at most 100); shortcut(UI-013) record history shows the last 12 months only.

## CHG-011 2026-11-29 01:08: WB-1.1.3 review round 1 fixes (be-builder)
- BE-014: the `kalgee.purge` bypass is removed from the audit_log trigger (migration `AccessAuditAndFiles`, uncommitted, amended in place; recreate a dev database that already applied it). The WB-1.2.4 retention purge must use a separate database role. TS-004 updated.
- BE-011: the system-role refusal code is `system-role`; `permission-not-grantable` carries `refused: [{module, action}]` (admin UI and mock read it); a failed permission-denied audit write no longer turns a 403 into a 500, and repeats are recorded once a minute per user and route.
- BE-015: the Super Admin logged in as a company can set the photo just uploaded (same company rule as upload).
- TS-003 clarification: non-admins grant and manage only within their own permissions and cannot manage themselves.
- Known shortcuts: shortcut(BE-015) no upload rate limit or orphan file clean-up; shortcut(BE-011) foreign keys to roles and users are not composite with company_id; SEC-BE-009 non-owner database role still open (due before the PH-1 gate); a multipart upload retried under the same Idempotency-Key gets 422 (due before PH-6); company logo files not readable by company users (WB-1.1.4); shortcut(UI-011) role pickers limited to 100 roles.

## CHG-012 2026-11-29 01:50: WB-1.1.3 close-out (review approved after round 1 fixes, independent test PASS)
- BE-011: IN-PROGRESS → IMPLEMENTED
- BE-012: IN-PROGRESS → IMPLEMENTED
- BE-013: IN-PROGRESS → IMPLEMENTED
- BE-014: IN-PROGRESS → IMPLEMENTED
- BE-015: IN-PROGRESS → IMPLEMENTED
- UI-009: IN-PROGRESS → IMPLEMENTED
- UI-010: IN-PROGRESS → IMPLEMENTED
- UI-011: IN-PROGRESS → IMPLEMENTED
- UI-012: IN-PROGRESS → IMPLEMENTED
- UI-013: IN-PROGRESS → IMPLEMENTED
- UI-014: IN-PROGRESS → IMPLEMENTED
- TS-003: NEW → IN-PROGRESS → IMPLEMENTED
- TS-004: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-001: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-002: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-003: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-004: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-005: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-012: CHANGED → IN-PROGRESS → IMPLEMENTED
- SEC-UI-001: NEW → IN-PROGRESS → IMPLEMENTED
- REQ-002: NEW → IN-PROGRESS → IMPLEMENTED
- REQ-003: NEW → IN-PROGRESS → IMPLEMENTED
- REQ-001: NEW → IN-PROGRESS
- REQ-004: NEW → IN-PROGRESS
- REQ-NFR-002: NEW → IN-PROGRESS
- REQ-NFR-005: NEW → IN-PROGRESS
- WB-1.1.2 rows left open at its close-out (REQ-002, REQ-003 and their security items) are flipped here.
- REQ-001, REQ-004, REQ-NFR-002 and REQ-NFR-005 stay IN-PROGRESS until the items of later work batches pass.
- The review fixes were checked by the independent tester and the orchestrator; no second reviewer round was run.

## CHG-013 2026-11-29 02:14: WB-1.1.4 backend (companies, Company Admin, 'login as', usage, GST states) (be-builder)
- BE-016, BE-017, BE-018, BE-019: NEW → IN-PROGRESS (builder started and built; waiting for review and independent test). Build -warnaserror, format check and 349 tests pass (8 architecture, 124 unit, 217 integration); Gstin validator 100% branch coverage.
- Database: new migration `CompanyManagement` (companies completed with unique GSTIN and PAN, status `expired`, soft delete; `company_status_history`; seeded `gst_states`). It needs an empty `companies` table (no earlier API could create a company).
- API: /v1/platform/companies (CRUD, status, status-history, admin, reset-credentials, impersonation, usage), /v1/platform/impersonation/end, /v1/reference/gst-states. Contract unchanged.
- Sign-in, refresh and every request of a suspended or deleted company's users are refused (`company-suspended` at sign-in); company users can now read their own company's platform logo file (closes shortcut(BE-015)).
- /v1/me carries `company` and `impersonation` during 'login as'; an audit row without a company written while impersonating gets the impersonated company.
- GSTIN example: tests use `24AAAAA0000A1Z8` (tech spec C-2).
- Known shortcuts: none new.

## CHG-014 2026-11-29 02:34: WB-1.1.4 admin UI (company list, form, detail, login-as banner) (fe-builder)
- UI-015, UI-016, UI-017, UI-018, SEC-UI-006: NEW → IN-PROGRESS (builder started and built; waiting for review and independent test). Lint, typecheck, build, 217 vitest tests (95.8% statements, 90.3% branches) and 36 Playwright tests on the mock API (including J-4 and axe on the new screens) pass.
- While acting as a company the app uses the login-as token (memory only), refreshes the Super Admin session every third of the idle timeout, never retries a refused company request with the own token, clears cached data on start and end, and closes the own profile pages.
- Shared changes: GSTIN rules in `shared/lib/gstin.ts`, `FilterSelect` moved out of the staff list, `PhotoField` takes a purpose (company logo), `useCreateSubmit` passes the created record, the error boundary now sits inside the shell, inactive tab text uses `text-muted-foreground` (contrast), a table without controls can be focused to scroll.
- Known shortcuts: UI-017 (the first 100 admin roles in the Company Admin form); UI-018 (the browser clock decides the client-side expiry of login-as).

## CHG-015 2026-11-29 02:40: WB-1.1.4 review round 1 fixes
- BE-018 (F1): 'login as' tokens are refused (403 `forbidden`) on change password, log out all, session list and delete, PATCH /v1/me and push token register/remove; contract documents the 403, admin schema regenerated, BE-T-070 covers each route. The admin app already hid these screens while acting; the test now covers all of them.
- UI-018 (F5): sign out ends the login-as session first, best effort; failure case now tested.
- tech-spec.md: TS-005 (Admin email change keeps sessions), TS-006 (own account routes refuse `act`; permissions shown versus granted).
- Known shortcuts: UI-018 (F2: the browser clock decides the client-side expiry of login-as); BE-018 (F3: /v1/me/permissions shows everything during login-as while granting stays capped).

## CHG-016 2026-11-29 03:12: WB-1.1.4 close-out (review approved after round 1 fixes, independent test PASS)
- BE-016: IN-PROGRESS → IMPLEMENTED
- BE-017: IN-PROGRESS → IMPLEMENTED
- BE-018: IN-PROGRESS → IMPLEMENTED
- BE-019: IN-PROGRESS → IMPLEMENTED
- UI-015: IN-PROGRESS → IMPLEMENTED
- UI-016: IN-PROGRESS → IMPLEMENTED
- UI-017: IN-PROGRESS → IMPLEMENTED
- UI-018: IN-PROGRESS → IMPLEMENTED
- TS-005: NEW → IN-PROGRESS → IMPLEMENTED
- TS-006: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-BE-006: NEW → IN-PROGRESS → IMPLEMENTED
- SEC-UI-006: IN-PROGRESS → IMPLEMENTED
- REQ-005: NEW → IN-PROGRESS → IMPLEMENTED
- REQ-006: NEW → IN-PROGRESS
- REQ-007: NEW → IN-PROGRESS
- REQ-006 and REQ-007 stay IN-PROGRESS until BE-036 (WB-1.3.1) and BE-033 (WB-1.2.4) pass.
- Open low findings: WB-1.1.4 F-1 (logout accepts a login-as token and expires the Super Admin refresh cookie; the admin app ends login-as first) and F-2 (expected refusals logged at Error).
- The review fixes were checked by the independent tester; no second reviewer round was run.

## CHG-017 2026-11-29 05:40: self-test of WB-1.1.3 and WB-1.1.4
- BUG-001: NEW (oversize photo upload shows the wrong message; found in the running app).
- Added docs/test-results/self-test-2026-11-29.md and docs/bugs.md. No product code changed.

## CHG-018 2026-11-29 05:52: BUG-001 fixed
- BUG-001: NEW → IN-PROGRESS → IMPLEMENTED (size check before upload in PhotoField; regression test added).
- Verified by the orchestrator as a quick one-layer fix: vitest 219, mocked Playwright 36, real Chrome profile and company logo; no separate reviewer or tester run.

## CHG-019 2026-11-29 06:18: full test run on commit 36ee34b
- All automated checks and live journeys passed; results in docs/test-results/self-test-2026-11-29.md section 8. No product code changed.

## CHG-020 2026-11-29 06:23: WB-1.1.5 backend started
- BE-020: NEW → IN-PROGRESS (builder started: cross-tenant suite, mobile-readiness test, oasdiff CI step, DevSeed, findings WB-1.1.4 F-1 and F-2).

## CHG-021 2026-11-29 06:49: WB-1.1.5 admin integration started
- UI-019: NEW → IN-PROGRESS (builder started: J-5 journey, UI-T-020, smoke sign-in, Hallmark audit, demo script, test weaknesses).

## CHG-022 2026-11-29 08:50: WB-1.1.5 closed (integration and milestone demo)
- BE-020, UI-019: IN-PROGRESS → IMPLEMENTED; TS-007: NEW → IMPLEMENTED (tester: PASS WITH OPEN ITEMS, docs/test-results/WB-1.1.5.md).
- REQ-NFR-001, REQ-NFR-004, REQ-NFR-009: NEW → IN-PROGRESS (linked items of later batches, the storefront screens or SEC-BE-010 are still open).
- Review round 1: PASS, no blocking finding. Applied before the test run, with no second review: untranslated database failures log state and constraint (with a test), cross-tenant exemption list pinned, SMOKE_BASE limited to localhost, mock reactivate restores the previous status.
- BUG-002: NEW (refresh cookie stays after the inactivity sign-out; the @idle live journey fails). BUG-003: NEW (table header does not stick, DES-040).
- Waiting for the developer at the milestone gate: PATCH /v1/me with another company's photo id answers 400, and list filters with another company's id answer 200 with no rows (the acceptance text says 404 or 403; nothing is leaked or written); startImpersonation takes no Idempotency-Key (it would mean storing a credential).

## CHG-023 2026-11-29 10:14: open points of WB-1.1.5, after a browser walk of the running code
- BUG-002, BUG-003: NEW → IN-PROGRESS → IMPLEMENTED. BUG-004: NEW → IN-PROGRESS → IMPLEMENTED (docs/bugs.md).
- The smoke sign-in now fails without credentials (SMOKE_SKIP_SIGNIN=1 leaves it out on purpose). The logout description in api-contract.yaml covers login-as and ended sessions. The oasdiff image is pinned by digest.
- Review PASS after one change (typed text shaped like a date crashed the History panel); independent check PASS for the three bugs. Not seen by a second review or the tester: the added test for a session ended from another device.

## CHG-024 2026-11-29 10:48: security scanners and Firefox run
- Results in docs/test-results/WB-1.1.5.md. No product code changed. Open: GHSA-g3hv-75wg-m249 in development tooling (accepted for now); the Firefox page crash during the accessibility scan.

## CHG-025 2026-11-29 11:50: milestone MS-1.1 accepted by the developer
- The developer walked the demo script and replied "accept". MS-1.1: PLANNED → DONE.
- Accepted with it: PATCH /v1/me with another company's photo id answers 400; list filters with another company's id answer 200 with no rows; startImpersonation takes no Idempotency-Key.
- Not yet testable: the milestone criterion about a "Products: view" role waits for the Products module.

## CHG-026 2026-11-29 12:35: GitHub browser-test step
- BUG-005: NEW → IN-PROGRESS (timeout and CI reporter in apps/admin/playwright.config.ts; no assertion changed; waits for a passing GitHub run).

## CHG-027 2026-11-29 13:12: second GitHub run failed; two causes fixed
- BUG-006: NEW → IN-PROGRESS (visible change on phones: long names wrap in the pinned column). Test timing fix in a11y.spec.ts; no assertion weakened.
- Checked by the orchestrator only: lint, typecheck, vitest 219, Playwright 42 on Windows and on Linux (also one slow processor and widened text). No separate review.

## CHG-028 2026-11-29 14:01: GitHub run 8 passed
- BUG-005, BUG-006: IN-PROGRESS → IMPLEMENTED (commit 0add212; jobs backend, admin (42 browser tests), api-contract and secret-scan passed).

## CHG-029 2026-11-29 14:40: MS-1.2 specs and PH-1 re-sizing (planning, no product code)
- Re-sizing approved by the developer: PH-1 remaining batches 15 to 12 (4 per milestone), stock valuation in WB-1.4.3. SEC-BE-009 added to WB-1.2.1, the rest of BUG-004 to WB-1.2.4. WB references moved in requirements, traceability, specs and contract tags; history entries keep the old numbers. Details: Initial-Requirement/README.md "Re-plans".
- MS-1.2 specs written, waiting for gate G2: TS-008 to TS-011 detailed, TS-021 to TS-023 new; BE-064, BE-065, BE-067 and UI-057 new, BE-066, UI-058, UI-059 split out for later batches; SEC-BE-009 and SEC-BE-011 detailed, SEC-BE-015 and SEC-BE-016 new; BE-T-123 to BE-T-134, BE-M-001, UI-T-058 to UI-T-060; open questions OQ-12 to OQ-20.
- API contract: 42 MS-1.2 outline operations detailed, `cancelOffboarding` added. `api-contract.approved.yaml` unchanged: oasdiff reports 20 expected differences (outline operations gaining bodies and parameters) until G2 is approved and the snapshot is replaced.
- Tooling: `.dev-pipeline/redate.mjs` and `delivery.json` accept a batch count per milestone.

## CHG-030 2026-11-29 14:51: gate G2 approved for MS-1.2
- The developer approved the MS-1.2 specs (CHG-029) with the defaults of OQ-12 to OQ-20.
- docs/api-contract.approved.yaml replaced by docs/api-contract.yaml (BE-T-075 baseline).
- Next: WB-1.2.1.

## CHG-031 2026-11-29 15:20: database least privilege (BE-064, WB-1.2.1)
- BE-064: NEW → IN-PROGRESS (builder started; stays IN-PROGRESS until the security review and the tester pass).
- Three database roles: owner (migrations), `kalgee_app` (the running API), `kalgee_purge` (retention job, not read yet). New `ops/db/roles.sql`, one-shot Compose service `db-roles`, migration `LeastPrivilege` (grants only), startup guard `Api/Startup/DatabaseRoleGuard.cs`.
- Changed for developers: `start.cmd` applies the roles before the migrations; `dotnet ef` now needs `ConnectionStrings__Migrations` (owner); the API refuses an owner or superuser in `ConnectionStrings__Default` (a local `.env` or user secret that sets it has to name `kalgee_app`). CI applies roles and migrations to a new database.
- Tests: the integration tests run the API as the application role; test set-up DDL uses an owner connection. BE-T-123 and BE-T-124 added (traits `Batch=WB-1.2.1`).
- Known shortcuts: shortcut(BE-064) `roles.sql` sends the password inside `ALTER ROLE`, so a server logging DDL would record it; upgrade to a pre-hashed SCRAM verifier when hosting is decided (SD-010).
- Security review fixes (M-1, m-1, m-2, m-4): the guard also refuses CREATEROLE, CREATEDB, BYPASSRLS, REPLICATION, membership of any role and CREATE on the database, and checks each connection string on its own; `roles.sql` runs in one transaction and also refuses REPLICATION and any membership; `.env.example` says the three database passwords stay equal for `start.cmd`.
- Constraint: later migrations must run as the same owner role, because the default privileges of `LeastPrivilege` apply only to objects that role creates.
- Due in WB-1.2.3 (BE-067), not fixed here (m-3): the `audit_log` trigger blocks `DELETE` by `kalgee_purge`.
- Accepted, no change (m-5): the database roles may still create temporary tables.

## CHG-032 2026-11-29 16:10: plans, subscription life cycle and job runner (BE-021 to BE-023, WB-1.2.1)
- BE-021, BE-022, BE-023: NEW → IN-PROGRESS (builder started; they stay IN-PROGRESS until the review and the tester pass).
- API: the five plan operations, `getCompanySubscription`, `applySubscriptionAction` and `listSubscriptionEvents`, Super Admin only. The contract is unchanged.
- Database: migration `Subscriptions` (`plans`, `plan_cycles`, `subscriptions`, `subscription_events`, `job_runs`, `company_status_history.source`; `changed_by` may be empty for changes made by a job). `subscription_events` is append-only for `kalgee_app`; `kalgee_purge` may read and delete `subscriptions` and `subscription_events`.
- Jobs: in-process runner (15 minutes, one advisory lock per job, `job_runs`) with the expiry, grace and suspension job.
- Tests: BE-T-076, BE-T-077, BE-T-078, BE-T-125, BE-T-126 (traits `Batch=WB-1.2.1`); the cross-tenant suite, the contract test and the migration test cover the new routes, tables and indexes. Test hosts do not start the job scheduler unless a test asks for it.
- Decisions of the builder where TS-008 is silent: actions per status are upgrade and downgrade on any current subscription; renew on any but paused; pause only while active; cancel on trial, active and grace; a cancelled subscription that reaches its end suspends the company; pausing leaves the company status as it is.
- Review fixes (M1, m1, m2): manual reactivate follows the subscription and is refused when it has ended; a lost race for the current subscription is 409 for every action; pause, upgrade, downgrade and cancel are judged as of today, not on a status the job has not yet advanced. TS-008 records these rules.
- Open (developer decision, not fixed): m3, a future `startDate` is accepted; m4, a company suspended by its subscription cannot also be suspended manually.
- Known shortcuts: none new.

## CHG-033 2026-11-29 16:54: plan screens and company subscription panel (UI-020, UI-021, WB-1.2.1)
- UI-020, UI-021: NEW → IN-PROGRESS (builder started; they stay IN-PROGRESS until the review and the tester pass).
- Admin app: `/platform/plans` list, new and edit form, "Plans" menu entry; "Subscription" tab on company detail with the actions valid for the status and the history. Client types regenerated from `api-contract.yaml` (contract unchanged).
- Mock API: plans, subscriptions and history added; a manual reactivation is refused when the subscription has ended; one dummy company with an expired subscription.
- Tests: UI-T-021, UI-T-022; browser journey and accessibility scans tagged @WB-1.2.1. Run by the builder on Windows: vitest 246, lint, typecheck, build, mocked e2e 47 (5 tagged), 0 failed.
- Review fixes (UI-020, UI-021): the open action dialog keeps the subscription version it opened with, so a retry after a lost response repeats body and Idempotency-Key (a version conflict offers "Reload"); a cancellation after the end date says that it ends now and suspends the company; actions are offered by today's date in the company time zone and the renew message follows the returned status; reactivate text corrected; a failed plan refetch keeps the dialog form; archive moves focus to the list and has its own conflict message; a refused module list focuses its first checkbox. Mock mirrors the dated rules; its expired company now ended five days ago and the journey renews it.
- Tests after the fixes (Windows): vitest 259 in 25 files with `--maxWorkers=3` (with the default workers 10 files did not start: worker start timeout, little free memory), coverage lines 96.87 %; lint, typecheck, build; mocked e2e 47 (5 tagged @WB-1.2.1), 0 failed.
- Known shortcuts: shortcut(UI-021) the plan picker offers the first 100 plans; upgrade to a searchable picker when there are more.

## CHG-034 2026-11-29 17:52: close-out of WB-1.2.1
- Budget: the developer raised this batch's weekly stop from 55% to 95% ("Raise 95%"); used 10 points (46% to 56%).
- Reviews: BE-064 security review approved (round 2); CHG-032 approved (round 2); CHG-033 approved (round 2). Tester: PASS (docs/test-results/WB-1.2.1.md). Tester added one audit-trail test in PlanTests.cs.
- BE-064, BE-021, BE-022, BE-023: IN-PROGRESS → IMPLEMENTED (tested)
- UI-020, UI-021: IN-PROGRESS → IMPLEMENTED (tested)
- TS-021, TS-008: NEW → IMPLEMENTED
- SEC-BE-009: NEW → IN-PROGRESS (stock tables not built; purge-role audit delete due in BE-067)
- REQ-008, REQ-009: NEW → IN-PROGRESS (remaining criteria in WB-1.2.2)
- docs/tech-spec.md TS-008: run-out subscription rule added.
- Incident: during CHG-031 one docker compose exec reached the developer database container and ran read-only SELECTs; nothing written, restarted or removed.
- Open decisions: future start dates (m3); manual suspension over a subscription suspension (m4); a paused subscription keeps the earlier company status on reactivate (review note).
- Client guide unchanged: no requirement became IMPLEMENTED.

## CHG-035 2026-11-29 18:19: subscription behaviour decisions (not built)
- Developer accepted all three: refuse future start dates; allow a manual suspension over a subscription suspension; a paused subscription reactivates to active.
- TS-008: IMPLEMENTED → CHANGED
- BE-022: IMPLEMENTED → CHANGED


## CHG-036 2026-11-29 18:23: build of WB-1.2.2 unit 1 (backend)
- BE-022: CHANGED → IN-PROGRESS (building the CHG-035 decisions)
- BE-024: NEW → IN-PROGRESS (started)

## CHG-037 2026-11-29 19:04: build of WB-1.2.2 unit 2 (backend)
- BE-025: NEW → IN-PROGRESS (built; waiting for review and test)
- BE-026: NEW → IN-PROGRESS (built; waiting for review and test)
- docs/api-contract.yaml: CompanyUsage gains optional maxStaff, maxProducts, maxOrdersPerMonth (additive).
- Migrations: UsageCounters, Notifications.
- Known shortcuts: shortcut(BE-025) rate buckets and request counts are in one instance's memory; counts since the last flush are lost if the process is killed.

## CHG-038 2026-11-29 20:27: build of WB-1.2.2 admin web (UI-022 to UI-024)
- UI-022: NEW → IN-PROGRESS (built; waiting for review and test)
- UI-023: NEW → IN-PROGRESS (built; waiting for review and test)
- UI-024: NEW → IN-PROGRESS (built; waiting for review and test)
- CHG-035 check (UI-021): the browser and test mocks refuse a start date after today and reactivate a company with a paused subscription as active; tests added. No new Suspend button.
- Fix found while testing UI-023: the message of a staff activation or deactivation on the list was lost when the row re-rendered (StaffStatus.tsx).
- Review round 1 fixes: focus moves to the Billing settings tab; the Idempotency-Key is kept on 409 `idempotency-in-progress` and 429; invoice paid date in local time; notification links checked by URL parsing; one staff status change at a time; tests added.
- Backend alignment: history action `payment` labelled; mocks follow the built billing rules (settings start at version 0, state-code place of supply, `periodStart` and `paidOn` field errors); tests added.
- Known shortcuts: shortcut(UI-024) company pickers offer the first 100 companies; the payment date defaults to the Indian date; the browser mock charges a fixed amount.

## CHG-039 2026-11-29 20:52: build of WB-1.2.2 unit 3 (backend)
- BE-027: NEW → IN-PROGRESS (built; waiting for review and test)
- BE-028: NEW → IN-PROGRESS (built; waiting for review and test)
- Migrations: SubscriptionInvoices, SubscriptionPayments.
- New packages: PDFsharp-MigraDoc 6.2.4 (MIT); System.Security.Cryptography.Pkcs 10.0.15 pinned over its vulnerable 8.0.1; PdfPig 0.1.14 (Apache 2.0, tests only). Embedded font: Roboto Regular and Bold, Apache 2.0 (src/Kalgee.Infrastructure/Pdf/Fonts).
- Not in the contract text, for review: issueSubscriptionInvoice answers 400 on periodStart outside the subscription; recordManualPayment answers 400 on a paidOn after today; updatePlatformSettings answers 400 for sections other than billing until BE-032; the company invoice routes refuse login-as tokens (403); subscription history gains the action `payment`.
- Known shortcuts: none new; shortcut(BE-005) narrowed (payments now require Idempotency-Key).
- Review round 1 fixes (2026-11-29): overlapping invoice periods answer 409 `invoice-exists`; purge role reads only invoices and payments; CORS exposes `Retry-After`; `paidAt` description in the contract; BE-027/BE-028 name the company invoice operations.

## CHG-040 2026-11-29 21:43: WB-1.2.2 closed out
- REQ-009: IN-PROGRESS → IMPLEMENTED
- REQ-010: NEW → IN-PROGRESS
- REQ-011: NEW → IN-PROGRESS
- REQ-123: NEW → IN-PROGRESS
- TS-008: CHANGED → IMPLEMENTED
- TS-009: NEW → IMPLEMENTED
- TS-010: NEW → IMPLEMENTED
- BE-022: IN-PROGRESS → IMPLEMENTED
- BE-024: IN-PROGRESS → IMPLEMENTED
- BE-025: IN-PROGRESS → IMPLEMENTED
- BE-026: IN-PROGRESS → IMPLEMENTED
- BE-027: IN-PROGRESS → IMPLEMENTED
- BE-028: IN-PROGRESS → IMPLEMENTED
- UI-022: IN-PROGRESS → IMPLEMENTED
- UI-023: IN-PROGRESS → IMPLEMENTED
- UI-024: IN-PROGRESS → IMPLEMENTED
- SEC-BE-016: NEW → IMPLEMENTED
- Reviews: admin and backend, one fix round each (the fixes were not re-reviewed; checked by the tester's runs). Tester: PASS WITH OPEN ITEMS (docs/test-results/WB-1.2.2.md).
- REQ-010 stays IN-PROGRESS: product and monthly order limits come with those modules (WB-1.4.1, PH-2). REQ-011: Razorpay in WB-1.2.3. REQ-123: low stock, order and payment-due notices come with their modules.
- Not run: live billing journey on the real API, smoke test (developer), Semgrep.
- Open decisions: role save after a downgrade; Suspend button for a subscription-suspended company; Reactivate dialog wording (wrong for a paused subscription); two migrations per build unit against TS 3.5.
- Carried minor findings: shared "latest subscription" query (six copies); BE-065 must handle the nested transaction in SubscriptionService; a manual invoice for part of a period stops the automatic renewal invoice for it; "Place of supply" shows the state code.
- Client guide: REQ-009 added to docs/FEATURE.html.

## CHG-041 2026-11-29 22:17: WB-1.2.3 unit 1, secret store, platform settings and Razorpay (be-builder)
- BE-032: NEW → IN-PROGRESS (built: AES-256-GCM secret store over `secret_values`, all platform settings sections with one version counter, saved email settings replace the configured SMTP values)
- BE-065: NEW → IN-PROGRESS (built: `createSubscriptionRazorpayOrder`, `razorpayWebhook`, named Razorpay client, `webhook_events`, Razorpay columns)
- One migration `SecretsAndOnlinePayments` with grants: the application role cannot delete secrets and can only add webhook events.
- New local setting: `Secrets:MasterKey` (user-secrets of `src/Kalgee.Api`, 32 random bytes in base64).
- Behaviour beyond the spec text: all seven secret names are listed with `configured`; `last4` only for values of 9 characters or more; a captured payment for a deleted company's invoice is kept as `excess`; payment history sorts unpaid online rows by creation time; the webhook limit is 120 per minute and address.
- Contract: unchanged. Note: `createSubscriptionRazorpayOrder` lists no 400, but a missing `Idempotency-Key` answers 400 like every required key.
- Changed earlier tests: settings assertions of BE-T-129 (sections are saved now), BE-T-045 accepts `webhook-signature` as anonymous, contract and database role lists extended.
- Known shortcuts: shortcut(BE-032) one master key version; shortcut(BE-032) SMTP sign-in over STARTTLS only (no port 465); shortcut(BE-065) the company billing lock is held during the gateway call; shortcut(BE-065) an open order is reused after the Razorpay keys change.
- Tests: full suite 595/595 passed (8 architecture, 182 unit, 405 integration), 0 skipped; Batch=WB-1.2.3 filter 38/38; build with -warnaserror and format check clean; secret scan clean.
- Not run: real Razorpay test-mode checkout and delivered webhook (BE-M-001, developer).

## CHG-042 2026-11-29 23:08: WB-1.2.3 unit 2, platform dashboard, announcements, global categories and activity log (be-builder)
- BE-029: NEW → IN-PROGRESS (built: `getPlatformDashboard`, `getPlatformReport`)
- BE-030: NEW → IN-PROGRESS (built: announcements with per-user dismissal, five operations)
- BE-031: NEW → IN-PROGRESS (built: seeded compliance profiles, global category master, five operations)
- BE-033: NEW → IN-PROGRESS (built: `listPlatformAuditLog` and its index)
- One migration `PlatformAdministration` with grants: the application role cannot delete announcements, only adds dismissals and only reads compliance profiles. No new table has a company, so the purge role gets nothing; dismissals are removed with their user (cascade).
- Behaviour beyond the spec text: platform dates are Asia/Kolkata; dashboard revenue defaults to the last 30 days and goes by invoice issue date under the plan of that time; signups and counts leave deleted companies out; report rows are per month (revenue, churn) or per plan (plan distribution, state at the end of `to`), shares are 0 to 1; compliance profiles leave out the company's FSSAI licence number, MRP and dimensions; dismissing is refused to a 'login as' token and to the Super Admin.
- Contract: unchanged.
- Changed earlier tests: contract, cross-tenant (two reasoned exemptions: report name, dismiss), database role and index lists extended; BE-T-070 raises the company burst limit because walking all platform routes now passes 100 requests.
- Known shortcuts: shortcut(BE-029) revenue is added up in memory; shortcut(BE-029) churn and plan distribution read the subscription history into memory.
- Tests: full suite 627/627 passed (8 architecture, 182 unit, 437 integration), 0 skipped; Batch=WB-1.2.3 filter 64/64; build with -warnaserror and format check clean; secret scan clean. An earlier run had one failure from local socket exhaustion that did not repeat.

## CHG-043 2026-11-30 04:30: WB-1.2.3 unit 3, company offboarding (be-builder)
- BE-034: NEW → IN-PROGRESS (built: startOffboarding, listOffboardingRequests, downloadOffboardingExport, cancelOffboarding, jobs offboarding-export and offboarding-deletion)
- One migration Offboarding: table offboarding_requests, companies.purged_at, GSTIN and PAN unique indexes ignore purged rows, the audit trigger lets the purge role alone delete, grants (the application role cannot delete requests; the purge role reads companies and requests and updates only named columns).
- Purge: ConnectionStrings:Purge, one transaction with the request row locked and the status and retention date checked again; every delete is limited to that company; files are removed after the commit and retried from offboarding_requests.pending_file_keys.
- Kept: the request, platform audit entries, invoices, payments, the subscriptions invoices refer to (foreign key), and the company row (name, GSTIN, PAN, state, purged_at; contact details, address and logo emptied, soft-deleted).
- Behaviour beyond the spec text: reactivation is refused while a request is open; cancelling removes the export; a missing uploaded file fails the export; retention dates are Asia/Kolkata; offboarding audit entries have no company; reactivation no longer reads a suspend-while-suspended history row as the earlier status.
- Contract: unchanged.
- Changed earlier tests: contract, cross-tenant, database role, migration column and index lists extended.
- Known shortcuts: shortcut(BE-034) the export zip is built in memory in the API process.
- Open: renewal invoices are still issued for a company being offboarded; a manual payment on a kept invoice of a purged company is not blocked; logo files replaced earlier stay as unlinked platform files.

## CHG-044 2026-11-30 05:00: WB-1.2.3 admin screens: online payment, dashboard, announcements, categories, settings, activity log, offboarding (ui-builder)
- UI-025: NEW → IN-PROGRESS (built: `/settings/subscription`, "Pay now" with Razorpay Checkout loaded on click, waiting for the webhook up to 60 s)
- UI-026: NEW → IN-PROGRESS (built: platform dashboard and three reports)
- UI-027: NEW → IN-PROGRESS (built: announcement list and form, "End now", banners for company users)
- UI-028: NEW → IN-PROGRESS (built: two-level global categories with the compliance profile fields)
- UI-029: NEW → IN-PROGRESS (built: `/platform/settings`, one tab per section, write-only secrets)
- UI-030: NEW → IN-PROGRESS (built: activity log with company, person and date filters)
- UI-031: NEW → IN-PROGRESS (built: start from the company page, request list, export download, cancel; Reactivate disabled while a request is open)
- Mocked API and journeys tagged `@WB-1.2.3`, including a run under the Content Security Policy of SEC-UI-004 with a stand-in checkout script.
- Contract: unchanged.
- Known shortcuts: shortcut(UI-030) the company filter offers the first 100 companies.
- Open: SEC-UI-004 does not name the frame host of Razorpay Checkout (`https://api.razorpay.com`), needed when the hosting sets the header; real test-mode checkout not run (BE-M-001).

## CHG-045 2026-11-30 05:18: WB-1.2.3 backend review, fix round 1 (be-builder)
- BE-034, BE-065 stay IN-PROGRESS; no status change.
- A company with an open offboarding request gets no renewal invoice and no reminder, and subscription actions, manual invoice issue, company update and delete, Company Admin create, update and reset, and login-as answer 422 offboarding-open. Manual and webhook payments of an open invoice stay allowed; the offboarding suspension stays.
- Login-as answers 404 for a deleted or purged company (before: allowed for a deleted one).
- Decision for the developer to confirm: the deletion now keeps the company's audit entries of type subscriptionInvoice and subscriptionPayment and those made by the Super Admin (platform entries, TS-011). Kept rows may hold company contact data in their changes.
- Export: the ip of Super Admin audit rows is empty.
- Payment history: new expression index ix_subscription_payments_company_history in the unreleased Offboarding migration (a local database that already applied that migration must be recreated); ix_subscription_payments_company_paid is unchanged.
- shortcut(BE-034) upgrade trigger reworded: before any PH-2 tenant table joins CompanyExportReader.Tables.
- Correction to CHG-043 open points: renewal invoices are now held back; a manual payment on a purged company's invoice already answered 404 (now tested).
- Contract: unchanged. Not listed there: 422 offboarding-open on updateCompany, deleteCompany, createCompanyAdmin, updateCompanyAdmin, resetCompanyAdminCredentials and startImpersonation (no 422 at all); the code is not named for applySubscriptionAction and issueSubscriptionInvoice.
- Open: the subscription expiry job still moves and notifies a company being offboarded; a login-as session started before the offboarding lasts until it expires; TS-006 text may still say a deleted company can be entered.
- Changed earlier tests: ImpersonationTests (deleted company), OffboardingTests (kept audit rows, export ip), MigrationTests (new index).
- Tests: full suite 650/650 passed (8 architecture, 182 unit, 460 integration), 0 skipped; build with -warnaserror and format check clean; secret scan clean.

## CHG-046 2026-11-30 07:11: WB-1.2.3 admin review, fix round 1 (ui-builder)
- UI-025, UI-027, UI-028, UI-029, UI-031 stay as they are; no status change.
- Announcement and category forms: after a version conflict untouched fields take the latest record, typed ones stay.
- Pay now: "Try again" reads the list page that holds the invoice; an invoice with a reported checkout success gets no Pay now again, also after another payment or leaving the page.
- Settings: the required checks are skipped only when the section fields are unchanged, so an emptied section is refused.
- Company page: a failed offboarding read shows a retry and Reactivate stays disabled until it succeeds; focus moves to the company actions after Start offboarding, and to the page content after a banner is dismissed.
- Backend CHG-045: 422 offboarding-open has its own message; with an open request the page hides Log in as, Edit and Delete, makes the Company Admin and Subscription tabs read-only and the edit page shows a notice; a deleted company has no Log in as (the unused "deleted" state of the login-as banner was removed). The invoice issue dialog does not know of open requests and shows the message. Mocks refuse the same way.
- shortcut(UI-025): reported payments are kept in memory only, so a page reload forgets them.
- Changed earlier test: companies.test.tsx (a deleted company offers no login-as).

## CHG-047 2026-11-30 07:46: WB-1.2.3 close-out
- BE-029 to BE-034, BE-065, UI-025 to UI-031, SEC-BE-011, SEC-BE-015: IN-PROGRESS/NEW → IMPLEMENTED. SEC-BE-012 stays IN-PROGRESS (also WB-1.3.1).
- REQ-004, 013, 014, 017 → IMPLEMENTED. REQ-011 stays IN-PROGRESS (BE-M-001 manual check pending), REQ-015 (products) and REQ-016 (staff bank details) stay IN-PROGRESS.
- One review round each, fixes CHG-045 and CHG-046 (fixes not re-reviewed; covered by the tester's runs). Tester: PASS (MANUAL PENDING), docs/test-results/WB-1.2.3.md. After the test run, one scan-ignore comment was changed in apps/admin/src/features/announcements/platform.test.tsx (gitleaks false positive on a dummy value).
- Developer to confirm: the purge keeps billing and Super Admin audit entries (CHG-045); other open points in the test report, section 6.

## CHG-048 2026-11-30 07:56: WB-1.2.4 backend, audit labels and milestone integration (be-builder)
- BE-035: NEW → IN-PROGRESS (journey BE-T-090 and one test per milestone acceptance criterion in `MilestoneJourneyTests`; no product defect found by them).
- BE-067: NEW → IN-PROGRESS (`AuditEntry.labels` in listAuditLog and listPlatformAuditLog; BE-T-134 in `AuditLabelTests`).
- api-contract.yaml: added the optional response property `AuditEntry.labels` (named by BE-067); api-contract.approved.yaml unchanged.
- Fix: starting an offboarding now ends the open login-as sessions of the company (`OffboardingLoginAsTests`).
- tech-spec.md TS-006: text corrected, login-as is refused for a deleted company and one being offboarded (as built in CHG-045).

## CHG-049 2026-11-30 08:32: WB-1.2.4 admin, audit names and journey J-6 (fe-builder)
- UI-057: NEW → IN-PROGRESS (History panel and activity log show `AuditEntry.labels` in place of ids, "Unknown" without a label; UI-T-060; API types regenerated).
- UI-032: NEW → IN-PROGRESS (journey J-6 on the mock API at 375 px and 1280 px with axe, `e2e/lifecycle.spec.ts`; the mock moves the clock, renews on payment, refuses a suspended sign-in and applies the staff limit; live J-6 `e2e-live/subscriptions.live.spec.ts` written, not run).
- Fix: the plan list showed limits as one middle-dot string (Hallmark gate 63); now separate items.
- Known shortcuts: shortcut(UI-032): the mock counts its single staff list against the signed-in company staff limit.

## CHG-050 2026-11-30 08:37: WB-1.2.4 review fix round 1 (be-builder)
- Fix (TS-006): deleting a company now ends its open login-as sessions; the per-request session check also refuses a login-as of a deleted company or one being offboarded (`OffboardingLoginAsTests`).
- Fix: the mock API ends every issued invoice period one calendar month minus one day after its start.

## CHG-051 2026-11-30 09:40: WB-1.2.4 close-out
- BE-035, BE-067, UI-032, UI-057, TS-011, TS-022, TS-023: → IMPLEMENTED. TS-020 stays IN-PROGRESS (also WB-1.3.4 and WB-1.4.4).
- Tester: PASS (MANUAL PENDING: BE-M-001), docs/test-results/WB-1.2.4.md: dotnet 661/661 on the second run (first run 660/661, an expiry-job database read timeout under load), admin 322 unit and 59 mocked browser tests, live journeys and smoke on a throwaway stack; demo script walked and corrected (the corrected script was not walked again from the start).
- After the test run: the integration-test helper RunExpiryJobAsync now fails with the job's error when a run fails. This explains such a failure; it does not remove the timeout. Build, format check and the 89 subscription tests pass after the change.
- Open: BUG-007 (low). docs/FEATURE.html updated (REQ-004, 009, 013, 014, 017).
- MS-1.2 is NOT accepted: the developer tests with docs/demo/MS-1.2.md first.

## CHG-052 2026-12-03 20:23: BUG-007 and the expiry job during offboarding
- BUG-007: NEW → IMPLEMENTED. On screens up to 600 px toasts show at the top and success toasts let taps through; wider screens are unchanged (visible change on phones).
- Fix (TS-011 step 8): the daily expiry job leaves a company with an open offboarding request alone; after a cancel the next run catches up (`TheExpiryJob_LeavesACompanyBeingOffboardedOut_UntilTheRequestIsCancelled`). TS-011 text updated.
- Both new checks failed before their fix and pass after it. Admin: lint, typecheck, 322 unit, build, 59 mocked browser tests pass. Backend: build, format, secret scan clean; unit 182 and architecture 8 pass.
- Integration tests: two single full runs failed (10 then 19 of 472, different tests, 26 and 30 minutes, mostly database timeouts). Run group by group, all 472 passed: 454 on the first grouped pass with 2 timeouts that passed on rerun, plus the 16 DemoData tests. Not yet passed in one single run on this code; cause of the timeouts not established.
- Not reviewed by a second agent.

## CHG-053 — 2026-12-05 12:36 — MS-1.2 accepted by the developer
- The developer tested with docs/demo/MS-1.2.md and accepted milestone MS-1.2. MS-1.2: ACTIVE → DONE.
- BE-M-001 passed (Razorpay test mode, docs/test-results/WB-1.2.3.md §7). REQ-011: IN-PROGRESS → IMPLEMENTED. docs/FEATURE.html lists online payment.
- Still open: CA check of the invoice PDF; `payment.failed` not tried against Razorpay; SEC-UI-004 frame host not confirmed on a production build; purge keeping billing and Super Admin audit entries (CHG-045) to confirm; integration tests not passed in one single run since CHG-052; nothing committed, so GitHub CI has not run on this work.

## CHG-054 2026-12-05 12:45: offboarding deletion, retention confirmed by the developer
- Confirmed as built (CHG-045, TS-011 step 8): after deletion the offboarding record, invoices, payments, the subscriptions they refer to, the bare company row (name, GSTIN, PAN, state, purged_at) and the audit entries of Super Admin actions and billing are kept. Some of those audit entries contain personal details such as an email address.
- Open: have the retention rules checked (CA or lawyer) before real company data is used.

## CHG-055 2026-12-05 12:50: failed Razorpay test payment verified
- `payment.failed` received and booked as failed; invoice KLG/2627/00004 stays unpaid and the subscription is unchanged (docs/test-results/WB-1.2.3.md section 8). The temporary tunnel is stopped.

## CHG-056 2026-12-05 12:55: Razorpay Checkout confirmed on a production build
- The developer confirmed no Content Security Policy error on the production build with the SEC-UI-004 headers. SEC-UI-004 text now names the frame and connect hosts that were used (clarification, no tag change).
- Still open from CHG-053: CA check of the invoice PDF; integration tests not passed in one single run since CHG-052; nothing committed.

## CHG-057 2026-12-05 13:20: single full integration run
- Release build, one run, 22 minutes: 464 of 472 passed, 8 failed. The 8 failed test methods, rerun together (17 cases with their theory rows), all passed in under a minute. No code changed.
- Errors in the failed run: database timeouts or transient database failures, two requests answered 500, and one connection refused with a Windows socket address error ("Only one usage of each socket address"). The socket error points to local port pressure for that one; the cause of the others is not established.
- Still open: no single full run has passed since CHG-052.

## CHG-058 2026-12-05 14:35: integration test connections pooled; full run still not reliably green
- Test code only. PostgresFixture: connections are pooled (pools cleared before each new test database) and the container allows 300 connections. ExpiryJobTests.AJobAnotherInstanceIsRunning_IsSkipped holds its lock on an unpooled connection.
- Measured on the 89 subscription tests: TIME_WAIT average 2357 to 211, peak 3869 to 898; 5 min 15 s to 2 min 37 s.
- Full runs: before 464/472; after pooling 471/472 (18 min); with fsync, synchronous_commit and full_page_writes also off 458/472 (26 min). The last settings showed no benefit and were removed. The 14 failed tests of that run, rerun on the final code (24 cases), all passed; build with -warnaserror and format check clean. The final code has had one full run (the 471/472 one).
- Socket use is no longer high, yet connections to the test container still time out now and then (15 s). Cause not established; no Windows system warnings during the last run.

## CHG-059 2026-12-05 14:55: GitHub admin job, dependency audit
- GitHub CI on d9d7c57 (run 12, from the developer's screenshot): backend (including the integration tests), api-contract and secret-scan passed; admin failed at the dependency audit, after its browser tests passed.
- Fix: cross-spawn 7.0.6 to 7.1.2 in apps/admin/package-lock.json (critical advisories; development dependency only). Nothing else updated.
- Local: npm audit --audit-level=high passes (10 moderate left), lint, typecheck, 322 unit tests, build and 59 browser tests pass.
