# WB-2.2.1: Sales invoice core

**Milestone:** MS-2.2 (Sales invoicing) | **Phase:** PH-2 | **Day:** 1 | **Status:** DONE 2026-12-17 | **Points planned:** 6 (sized 8 below, see "Size") | **Budget:** 90% of the day
**Planned date:** 2026-12-17

## Goal
A company issues a GST sales invoice to a customer (or a walk-in buyer): batches are taken first-expiry-first, stock can never go negative, CGST + SGST or IGST is decided from the place of supply, the invoice is tagged B2B or B2C and gets the next number of the financial-year series.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| REQ-041, §4.10, §4.5 | Invoice with customer or walk-in buyer, date, bill type, product lines (FEFO batch pre-selected, quantity, rate, discount), other charges; saving deducts stock batch-wise; a bill that would make stock negative is refused; idempotent create with the device time kept (REQ-146) | L |
| REQ-041, REQ-085, §4.17 | Place of supply decides CGST + SGST or IGST per line; rates and amounts stored on the invoice; prices with or without tax per company setting; rounding to the rupee | M |
| REQ-042 (type), §4.17 | B2B suggested from the buyer's GSTIN, changeable before saving, kept on the invoice | S |
| REQ-043, §4.21 | Number series `<prefix>/<financial year>/<sequence>`, consecutive and unique per financial year, never longer than 16 characters, restarting on 1 April | S |
| REQ-041 (customer) | Minimal customer record (name, mobile, email, GSTIN, state, addresses, type, payment terms) with quick add from the invoice form; the full customer master stays in WB-2.3.1 | S |

## Size
8 points against 6 planned. First carry-over candidates (developer's OK needed): invoice cancel (TS-030 step 7) and the customer list screen (the quick add on the invoice form stays).

## Depends on
MS-2.1 (document numbers, idempotency in the posting transaction, lock order). PH-1: products with HSN, MRP, selling and wholesale prices; batches; stock engine (`StockPostingService`, `FefoAllocator`); `TaxCalculator`, `PlaceOfSupply`, `Gstin`; company settings (invoice prefix, tax-inclusive flag); permissions and plan modules.

## Deliverables
- Database: `customers`; `sales_invoices`, `sales_invoice_lines`, `sales_invoice_charges` (reserved e-invoice and transport columns included); five new permission modules enabled on every plan. Migration `Ms22SalesInvoices`.
- Stock engine (additive): sales allocations skip expired batches (`IssueLine.SellableOn`), a pinned expired batch is refused.
- API: customers (list, create, view, edit); sellable products search; invoice preview (server-computed FEFO batches, tax, place of supply, B2B/B2C suggestion and totals, nothing saved); create (idempotent, `deviceCreatedAt` accepted); list; view; cancel.
- Screens: sales invoice list, invoice form (POS-style: scan or search product, FEFO batch shown, server preview), invoice view with cancel; customer list and form with quick add from the invoice form.
- Jobs, integrations: -

## Acceptance criteria
- Given two batches of a product expiring 10 Jan and 20 Jan, when a bill line is added, then the 10 Jan batch is pre-selected (REQ-041 AC 1).
- Given a batch that expired yesterday and a valid one, when the product is billed, then only the valid batch is used; pinning the expired batch is refused.
- Given 2 units on hand, when a bill for 3 units is saved, then it is refused with "Not enough stock of <product>: 2 available, 3 requested" and nothing is saved (REQ-041 AC 2).
- Given seller in Gujarat (24) and buyer GSTIN of Maharashtra (27), when the bill is calculated, then IGST applies; for a buyer in Gujarat, CGST and SGST apply (REQ-041 AC 3, REQ-085 AC 2).
- Given a buyer with a GSTIN, when the invoice is prepared, then the type is suggested as B2B and can be changed before saving; after saving it stays on the invoice (REQ-042 AC 1).
- Given the last invoice of a financial year, when the first invoice of the next year is saved, then its number is `<prefix>/<next year>/00001` (REQ-043 AC 1).
- Given an invoice prefix of 6 characters (which would make a number longer than 16), when the setting is saved, then it is refused (REQ-043 AC 2).
- Given a saved invoice, when the product's tax rate later changes, then the invoice keeps the original rate.
- Given a create sent twice with the same request key, then one invoice and one set of stock movements exist (REQ-146 AC 2 groundwork).
- Given two parallel invoices for the last 3 units, 2 each, then exactly one is saved and stock is 1.
- Given another company's user, when the invoice, customer or batch is requested, then it is not found.

## Tests
- Line, tax, rounding, MRP and place-of-supply unit tests; FEFO, expiry, no-negative-stock, concurrency, numbering and idempotency integration tests; cross-tenant cases; UI component tests; one E2E journey.

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-2.2.1"` runs at least one test for every backend test ID the specs assign to this batch, with 0 failed and 0 skipped; in `apps/admin`, `npm test -- --run`, `npm run e2e -- --grep @WB-2.2.1` (journey "walk-in cash bill and a B2B credit invoice"), `npm run lint` and `npm run typecheck` pass with 0 failed; the architecture tests pass. A filter that matches no test counts as a failure. Backend test IDs (each needs at least one test with `[Trait("Batch","WB-2.2.1")]`): BE-T-195, BE-T-196, BE-T-197, BE-T-198, BE-T-199, BE-T-200, BE-T-201, BE-T-202, BE-T-203. Admin tests: UI-T-099 to UI-T-102.

## Scope items
TS-030; BE-082, BE-083, BE-084, BE-085; UI-074, UI-075, UI-076, UI-077; SEC-BE-026, SEC-BE-027, SEC-UI-011 (parts). Migration: `Ms22SalesInvoices`.

## Out of scope (moves to a later batch)
- Print, PDF and sharing (WB-2.2.2); payments, cash-bill receipts, ledger, ageing and the offline sync endpoint (WB-2.2.3); credit notes and delivery challans (WB-2.2.4); offers, coupons and the wholesale-customer price rule (WB-2.3.3); full customer master (WB-2.3.1); bulk import of bills (WB-2.3.2).

## Assumptions to confirm (MS-2.2)
The developer approved the MS-2.2 specs in advance; these are the defaults the specs use for every open point. **(CA)** marks the ones the company's CA must confirm before WB-2.2.2 closes (REQ-NFR-007); until then they are the working rules, not legal advice. Each item has an ID used in the tech spec.

**Numbering**
- OQ-65 **(CA)** Invoice number = `<prefix>/<financial year>/<5-digit sequence>`, for example `INV/2627/00001` (14 characters). The prefix is the company setting (1 to 5 capital letters or digits, as built in WB-1.3.1), so a number is at most 16 characters. Above 99,999 invoices in a year a 6-digit sequence is used while it still fits 16 characters; otherwise the invoice is refused (`invoice-number-too-long`).
- OQ-66 **(CA)** The series restarts on 1 April (Indian financial year) whatever the company's financial-year start month says. An invoice date may not be in the future, nor before the date of the last invoice of the series (`invoice-date-before-last`), so numbers and dates run in the same order. Exception: offline invoices (OQ-87).
- OQ-67 **(CA)** Changing the prefix during a year does not restart the count: the counter belongs to the company, document type and year, so `INV/2627/00041` may be followed by `SHOP/2627/00042`. Every number stays unique.
- OQ-68 **(CA)** Other documents have fixed prefixes and their own yearly series: credit note `CN`, delivery challan `DC`, payment receipt `RCT`.
- OQ-69 **(CA)** A saved invoice is never edited. It may be cancelled only on its own invoice date, with a reason, while it has no payment and no credit note; it keeps its number, is shown and printed as "Cancelled", and its stock returns to the same batches. Later corrections are made with a credit note.

**Stock and prices**
- OQ-70 Expired batches (expiry date before the company's today) are never sold, not even when picked by hand (`batch-expired`); a batch expiring today can be sold. This settles OQ-T8 for sales. Blocked batches are skipped as before.
- OQ-71 One invoice line is one batch. When a quantity needs more than one batch, the line is split into one line per batch, each with its own batch number, expiry and price.
- OQ-72 Rate pre-fill: bill type "wholesale" uses the product's wholesale price (selling price if none); every other type uses the batch's selling price. The user can change it. Whether rates include GST follows the company's tax setting and is stored on the invoice.
- OQ-73 **(CA)** The price per unit including GST, before discount, may not be above the batch MRP (`price-above-mrp`).
- OQ-85 Only finished-goods products are sold on invoices in MS-2.2 (raw material, packing and label sales are not covered).
- OQ-99 Any discount up to the line amount is allowed without approval in MS-2.2.

**Tax and invoice type**
- OQ-74 **(CA)** Place of supply: the state chosen on the invoice if the user changes it; otherwise the ship-to state when a shipping address is given, else the state of the buyer's GSTIN, else the buyer's billing state, else the company's own state (walk-in counter sale). Same state as the company gives CGST + SGST, another state gives IGST.
- OQ-75 **(CA)** Union territories: intra-state tax keeps the label SGST (as OQ-35); the CA confirms whether UTGST must be printed.
- OQ-76 **(CA)** B2B is suggested when the buyer has a GSTIN. B2B without a buyer GSTIN is refused (`b2b-needs-gstin`); B2C with a GSTIN is allowed when the user chooses it and is kept. Export is not offered.
- OQ-77 The buyer's GSTIN comes from the customer record or is typed on the invoice for this sale (format and checksum checked). Buyer name, GSTIN, addresses and state are copied onto the invoice, so later customer edits do not change it.
- OQ-81 **(CA)** Discount is an amount per line (the form offers a % helper that converts to an amount), taken off before tax. There is no invoice-level discount (coupons come in WB-2.3.3).
- OQ-82 **(CA)** Up to three other charges per invoice (for example packing, freight), each with a label, an amount and a GST rate chosen by the user, taxed with the invoice's supply type.
- OQ-83 **(CA)** Tax is rounded per line to the paisa (half away from zero, the existing `TaxCalculator`); the grand total is rounded to the nearest rupee and the difference (at most 50 paise either way) is shown as "Round off".
- OQ-84 **(CA)** Nil-rated, exempt and zero-rated products carry 0 tax and are marked with their type on the tax invoice; a separate "Bill of supply" is Release 2.

**Customers and bill types**
- OQ-78 A walk-in sale needs no customer record for bill types cash, retail and exhibition sale (always B2C; name defaults to "Cash customer", mobile optional). Credit and wholesale bills need a customer (`customer-required`).
- OQ-79 **Contradiction with the plan:** the customer master is WB-2.3.1, but invoices need customers now. MS-2.2 builds a minimal `customers` table and screen (name, mobile, email, GSTIN, state, billing and shipping address, type retail or wholesale, payment terms in days); WB-2.3.1 extends the same table (tags, source, segments, duplicates, import).
- OQ-80 Bill types: **cash** is paid in full when saved (from WB-2.2.3 a receipt is created automatically with the chosen mode, cash by default) and is due the same day; **credit** is due after the customer's payment terms; **wholesale** pre-fills wholesale prices; **retail**, **exhibition sale** and **online order** are stored as the type only (exhibition stalls come in PH-3, online-order conversion in PH-4).
- OQ-98 New permission modules `customers` (view, create, edit), `sales_invoices` (view, create, edit = cancel), `customer_receipts` (view, create), `sales_returns` (view, create), `delivery_challans` (view, create, edit), enabled on every existing plan. The plan's "orders per month" limit counts store orders (PH-4), not invoices.

**Documents and sharing (WB-2.2.2)**
- OQ-88 Sharing needs no provider keys: "Share" makes a secure link to the invoice PDF (random token, valid 30 days, can be revoked, opens without signing in). WhatsApp and SMS open the user's own WhatsApp or SMS app with a ready message and the link (`wa.me` and `sms:` links), so the message is sent from the user's phone or WhatsApp Web. Email is sent through the platform's mail server (as invitations are), with the company name as the sender name and the company contact email as reply-to. Direct sending through the company's own WhatsApp, SMS or email provider can be added when those channels exist (WB-2.3.4).
- OQ-89 **(CA)** Layout: A4 (standard) or 80 mm thermal, default from the company setting, choosable per print. It shows the company logo, name, address, GSTIN, state; buyer name, address, GSTIN, state; invoice number and date; place of supply; B2B/B2C; per line HSN, batch, expiry, quantity, rate, discount, taxable value, GST rates and amounts; rate-wise tax summary; other charges; round off; total; amount in words; terms (new setting); bank details (the full account number is printed); a UPI payment QR for the amount due when a UPI ID is set (new setting); "Authorised signatory". The CA confirms the layout before WB-2.2.2 closes.
- OQ-90 Amount in words uses Indian grouping (thousand, lakh, crore): "Rupees … and … Paise Only" (the existing `AmountInWords`).
- OQ-91 e-Invoice and e-way bill: IRN, acknowledgement number and date and the signed QR are reserved empty fields (no input until the Release 2 module). Transporter name, transporter id, vehicle number and e-way bill number are optional inputs, printed when filled.

**Offline (mobile readiness, REQ-146; app in PH-6)**
- OQ-86 **(CA, must be confirmed before WB-2.2.2 closes)** No per-device number ranges. A phone offline gives the bill a provisional reference (`<device code>-<n>`, printed "Provisional, not a tax invoice"); the server gives the final GST number when the bill syncs, in upload order, so the series stays consecutive without gaps. The tax invoice is shared by link after the sync.
- OQ-87 **(CA for the dates)** Sync: up to 50 invoices per upload; each has a `clientId` (its request key, unique per company) and the device time. They are processed one by one in the order sent, each in its own transaction. Result per invoice: accepted (with number), conflict (stock short or batch expired: the user fixes it on the phone), rejected (invalid data or no permission). Uploading the same `clientId` again returns the first result. The invoice date is the device's date when the device time is not in the future (5 minutes tolerance) and at most 7 days old, else the bill is rejected; this date may be earlier than the last online invoice (the only exception to OQ-66). The device time is kept as "created on device"; the server stamps its own time. Offline "stock scans" in the app are lookups only, so nothing about scans is uploaded in MS-2.2; the upload format has a `kind` field that accepts only `sales-invoice` for now.

**Payments, returns, challans (WB-2.2.3, WB-2.2.4)**
- OQ-92 Payment modes cash, UPI, card, bank, cheque; full, partial or advance; a cheque counts as received when entered (no clearing status). An advance or a credit note's excess stays as customer credit and can settle later invoices; cash refunds are not recorded in MS-2.2.
- OQ-93 Receivable ageing by days past the due date: not due, 1–30, 31–60, 61–90, over 90 (as payables).
- OQ-94 **(CA)** Turnover so far: the financial year's taxable value (without GST) of invoices that are not cancelled, minus credit notes, all bill types. Brought-forward turnover and the ₹4.5 / ₹5 crore popups stay in WB-3.4.1.
- OQ-95 **(CA)** A credit note is raised against one invoice for returned goods: quantity at most sold minus already returned; stock goes back to the same batch (even if it has expired since; FEFO then skips it), or is not restocked when the line is marked damaged; taxable value is reversed in proportion at the invoice's stored rates; it inherits B2B or B2C; it lowers the customer's balance, and any excess becomes customer credit. Sales debit notes (charging the customer more) are not built in MS-2.2.
- OQ-96 **(CA)** Delivery challan for exhibition, on approval or other: stock leaves available stock when the challan is saved (no tax charged; values shown for information). An invoice made from the challan covers only the sold units and moves no stock again. Unsold units are returned to the same batches; a challan is closed when everything is invoiced or returned. Series `DC`.
- OQ-97 The 6-digit HSN rule (REQ-087, from ₹5 crore turnover) is built as a switched-off check in WB-2.2.4; WB-3.4.1 switches it on with the turnover tracker. Products keep the 4 to 8 digit rule.

## Definition of done
Built, reviewed and tested within the batch budget; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
