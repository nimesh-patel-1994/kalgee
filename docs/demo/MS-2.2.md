# Demo script: milestone MS-2.2, what is built so far (Sales: customers, invoices, documents, payments, returns, challans)

On your own computer with your local database. All names and numbers below are made up. No email leaves your computer: every mail is caught by Mailpit.

This script covers **WB-2.2.1** (customers, sales invoices with first-expiry-first batches, place of supply, B2B and B2C, cancel), **WB-2.2.2** (A4 and thermal invoice, download, share link, WhatsApp, SMS, email, revoke, invoice settings), **WB-2.2.3** (customer payments with allocation, advances, the automatic receipt of a cash bill, the customer ledger, receivable ageing, the turnover card, "Created on device" and the offline sync endpoint) and **WB-2.2.4** (credit notes with "Put back in stock" on or off, delivery challans invoiced in part and returned, the sales tax summary for B2B and B2C). The final MS-2.2 journey and regression (WB-2.2.5) are not built. This is not the final demo of MS-2.2, and WB-2.2.2 stays open until your CA has checked the invoice layout.

You will show: a walk-in cash bill by barcode that takes the batch expiring first and skips the expired one; an inter-state B2B credit bill with a quick-added customer, a quantity split over two batches, a discount and another charge; a refusal when stock is short; an intra-state wholesale bill with the wholesale price and an MRP refusal; a cancellation that returns the stock; the printed invoice with logo, terms, bank details and UPI QR; a link that opens without sign-in and stops after revoking; an email in Mailpit; a cashier and a staff member without rights; and a second company that sees none of it. Then, from section 13: a part payment and an advance set against an invoice; a cash bill paid by card that is cancelled the same day (its receipt turns Void) and the rules that stop a cancellation; a customer ledger, ageing on three dates and the turnover card; a credit note that puts one line back in stock and one not; a challan sent on approval, invoiced in part, returned and closed; the sales tax summary with B2B and B2C apart; and the rights and second-company checks for all of it.

Text in `<angle brackets>` is for you to replace. Never write a real password or key into a file of this project.

Parts of this flow also run automatically: `apps/admin/e2e/sales-invoices.spec.ts` (`@WB-2.2.1`), `apps/admin/e2e/sales-documents.spec.ts` (`@WB-2.2.2`), `apps/admin/e2e/sales-receivables.spec.ts` (`@WB-2.2.3`), `apps/admin/e2e/sales-returns.spec.ts` (`@WB-2.2.4`) and, against the real API with a throwaway database, `apps/admin/e2e-live/sales.live.spec.ts` (WB-2.2.1 to 2.2.3) and `apps/admin/e2e-live/sales-returns.live.spec.ts` (WB-2.2.4). Those tests use their own data: the numbers in this script are worked out from the calculation rules, and checking them is part of the test.

Money is shown as `₹1,078.00` on screen and as `1078.00` in the PDF. Invoice numbers (`INV/2627/00001`) carry the financial year of the invoice date (2026-27 for dates from April 2026 to March 2027); in another year the middle part differs.

**Dates used below.** Work them out once and note them: **D-1** = yesterday, **D+10**, **D+30**, **D+60**, **D+90**, **D+100** = that many days after today. Do the whole script on one day (cancelling depends on it).

**Rounding.** Each invoice and each credit note is rounded to whole rupees on its own, so a round-off such as `₹0.14` or `-₹0.25` is normal. After several credit notes against one invoice, up to ₹0.50 per note can remain as a small outstanding amount or customer credit (OQ-100, an assumption: a question for your CA). Example: three lines of 100.40 make an invoice of 301 (301.20 rounded); three notes of 100.40 each round to 100, so 1 rupee stays. This script raises one note per invoice, so it shows the rounding of a note (step 75) but not a residue.

## 1. Before you start (once)

1. Docker Desktop is running, and you are on the branch that holds this work (`feature/ms-2.2-sales`). The Super Admin user secrets are set (see [MS-1.1.md](MS-1.1.md), section 1).
2. For the bank details on the printed invoice (step 28), the secret-store master key must be set (see [MS-1.3.md](MS-1.3.md), section 1, "Master key"). If it is already set, do not set it again.
3. Stop the apps if they are running, so that the new code and database changes are used:

   ```powershell
   .\stop.cmd
   ```

4. **Database.** `start.cmd` applies the new migrations (`Ms22SalesInvoices`, `Ms22InvoiceDocuments`, `Ms22Receivables`, `Ms22ReturnsAndChallans`) by itself and keeps your data. But if your local database **already applied an earlier version** of one of them (the apps were started while this milestone was still being built), or of the first `Ms21PurchaseBills`, it must be recreated. After `.\stop.cmd`:

   ```powershell
   docker compose -f docker-compose.dev.yml down -v
   ```

   **This deletes all your local data.** Then follow "Start fresh" below.

### Continue from MS-2.1 (both in one sitting)

Run [MS-2.1.md](MS-2.1.md) first, then come here. You need from it: the company **Maple Pantry Foods** with its Admin **Nina**, the plan `Buying six`, the role `Buyer` with **Ravi**, and, for section 11, the sample companies made by the seed tool (MS-2.1, section 2, step 4). Tara may exist too; she is not needed here.

### Start fresh (without running all of MS-2.1)

1. Reset the database (step 4 above), then start (section 2).
2. Run the sample-data tool of MS-2.1, section 2, step 4 (needed for section 11).
3. Do MS-2.1 steps 1 to 6 (plan, company, Nina) and steps 14 to 16 (role `Buyer`, Ravi). Step 14 ticks rows for modules that are in the plan of step 1, so it works without the other MS-2.1 steps.
4. Continue at section 3.

On a database where this script has already made invoices, do not run it again in the same company: numbers, stock and the back-dated invoice of step 12 would differ. Reset the database.

## 2. Start

1. Double-click `start.cmd`. Wait until the browser opens http://localhost:5173.
2. Open Mailpit in a second tab: http://localhost:8025.
3. Use two windows:
   - **normal window**: the Super Admin for section 3, then **Nina**;
   - **private (incognito) window**: later Meera (cashier), Ravi, the Admin of the second company, and the shared links opened without sign-in.

## 3. Give the company the sales modules, items and tax

| # | Do | Expected |
|---|----|----------|
| 1 | Sign Nina out if she is signed in; sign in as the Super Admin. Menu **Plans**, **New plan**: Plan name `Selling six`; under Monthly: Price (INR) `999`, Staff limit `5`; under Modules tick **Staff**, **Roles**, **Units**, **Suppliers**, **Tax**, **Stock**, **Raw materials**, **Alerts**, **Purchase orders**, **Goods receipts**, **Purchase bills**, **Purchase returns**, **Supplier payments**, and also **Categories**, **Products**, **Customers**, **Sales invoices**, **Customer receipts**, **Sales returns** and **Delivery challans**; **Create plan** | "Plan created." |
| 2 | Menu **Companies**, `Maple Pantry Foods`, tab **Subscription**, **Upgrade**: Plan `Selling six`, Billing cycle Monthly, Reason `Add sales`; **Upgrade plan** | "Plan upgraded." (Editing `Buying six` would not be enough: a running subscription keeps its terms. **Customer receipts** is needed for Customer payments, Receivable ageing and the Ledger tab of a customer; **Sales returns** for credit notes and "Return goods"; **Delivery challans** for challans. Without a module its screens are not offered) |
| 3 | **User menu**, **Sign out**. Sign in as Nina | The menu has the group **Sales** with **Sales invoices**, **Customers**, **Customer payments**, **Receivable ageing**, **Credit notes**, **Delivery challans** and **Sales tax summary**, and **Products** and **Categories** |
| 4 | Menu **Tax** (page "Tax settings"): Default rate `GST 12%`, **Prices include tax** off; **Save tax defaults** | "Tax defaults saved." (Rates in this script are without GST) |
| 5 | Menu **Units**, **New unit**: Code `pcs`, Name `Pieces`, Decimals `0`; **Create unit** | `pcs` is listed |
| 6 | Menu **Categories**, **New category**: Name `Snacks and pickles`, Compliance profile **Other**; **Create category** | "Category created." |
| 7 | Menu **Products**, **New product**: Name `Mango Pickle 500 g`, SKU `MP-500`, Barcode `8901234567890`, Category `Snacks and pickles`, Unit `pcs (Pieces)`, MRP `200`, Selling price `100`, Wholesale price `90`, HSN code `2001`, **Use company default** on; **Create product** | "Product added." |
| 8 | **New product** again: Name `Jeera Khakhra 200 g`, SKU `JK-200`, Barcode `8901234567906`, same Category and Unit, MRP `60`, Selling price `50`, HSN code `1905`, **Use company default** **off**, Tax rate `GST 5%`; **Create product** | Listed. CGST 2.5, SGST 2.5, IGST 5 |
| 9 | Menu **Stock on hand**, finished goods, `Mango Pickle 500 g`, **Opening stock**. Three lines (use **Add line**), all with Unit cost (₹) `60` and Selling price (₹) `100`, MRP empty: **Line 1** Batch number `MP-LATE`, Quantity `10`, Expiry date **D+60**. **Line 2** `MP-EARLY`, `5`, **D+30**. **Line 3** `MP-OLD`, `4`, **D-1**. **Save opening stock** | "Opening stock saved. On hand: 19 pcs." (4 of them are expired) |
| 10 | The same for `Jeera Khakhra 200 g`: one line, Batch number `JK-01`, Quantity `20`, Unit cost `30`, Expiry date **D+90**, Selling price `50` | "Opening stock saved. On hand: 20 pcs." |

## 4. A. Walk-in cash bill (Nina)

| # | Do | Expected |
|---|----|----------|
| 11 | Menu **Sales invoices** | "No invoices yet." and **New invoice** |
| 12 | **New invoice**. Leave Bill type **Cash**; set **Invoice date** to **D-1**. In **Scan or search product** type `8901234567890` and press Enter, then do it again (a barcode scanner does exactly this) | One line "Line 1: Mango Pickle 500 g", "HSN 2001, GST 12 %", Quantity `2`, Rate `100`, "Batch MP-EARLY, expires ..." (the earlier date, although `MP-LATE` was entered first) |
| 13 | **Choose batch**, open the list **Batch** | "Earliest expiry first", `MP-EARLY` (5 pcs) and `MP-LATE` (10 pcs). **`MP-OLD` is not offered.** Keep "Earliest expiry first" |
| 14 | Look at **Preview**; leave Buyer name and Buyer mobile empty | "Place of supply: Gujarat (the company's own state)"; Taxable `₹200.00`, CGST `₹12.00`, SGST `₹12.00`, Other charges `₹0.00`, Round-off `₹0.00`, Total `₹224.00`; the switch **B2B invoice** is off and disabled: "B2C (no GSTIN)" |
| 15 | **Save invoice** | "Invoice saved: INV/2627/00001." The invoice: Buyer "Cash customer", Status "Issued", Type B2C, Supply "Intra-state (CGST and SGST)", Due date D-1; "Rates are without GST. Rupees Two Hundred Twenty Four Only". **There is no Cancel invoice button**: an invoice can be cancelled only on its own invoice date. A cash bill makes its own receipt when it is saved: **Outstanding** `₹0.00` and, under Receipts, **Cash** `₹224.00` |

## 5. B. Customer, inter-state B2B credit bill, short stock

| # | Do | Expected |
|---|----|----------|
| 16 | **Sales invoices**, **New invoice**, Bill type **Credit**. Scan `8901234567890`, then **Save invoice** | Refused under Customer: "Choose a customer for this bill type (Credit)." No walk-in fields |
| 17 | **New customer** (in the form): Name `Sahyadri Traders`, GSTIN `27SSSSS5555S1ZN`, Mobile `9876500000`, Email `buyer@sahyadri.example.test`, Payment terms (days) `15`; Billing address: Address line 1 `7 Test Market`, City `Pune`, Pincode `411001`; **Save customer** | While typing the GSTIN, **State** becomes Maharashtra, locked ("Taken from the GSTIN."). The dialog closes, "Customer: Sahyadri Traders" is chosen, and the invoice is **not** saved |
| 18 | Look at the form | "GSTIN for this sale" says "Empty uses the customer's: 27SSSSS5555S1ZN". Preview: "Place of supply: Maharashtra (from the buyer's GSTIN)", **IGST** instead of CGST and SGST; B2B invoice on, "B2B (suggested from GSTIN)" |
| 19 | Set **Quantity** to `20`; **Save invoice** | Before saving, the line says "Only 13 left" and the preview says "The totals are not shown while a line is short of stock or its batch has expired." On save: "The invoice was not saved." (13 = 3 of `MP-EARLY` + 10 of `MP-LATE`; the 4 expired do not count). No number is used up |
| 20 | Set **Quantity** to `5` | Two batch rows: `MP-EARLY` 3 pcs at `₹100.00`, then `MP-LATE` 2 pcs at `₹100.00` |
| 21 | Scan `8901234567906` (Jeera Khakhra). Line 2: Quantity `10`, then **Discount %** `10` | Rate `50`; Discount (₹) becomes `50.00` |
| 22 | **Add charge**: Label `Packing`, Amount (₹) `40.50`, GST rate `12 %`. Open **Transport details**: Transporter name `Sample Roadlines`, Vehicle number `GJ01AB1234`, E-way bill number `123456789012` | Preview: Taxable `₹950.00`, IGST `₹87.36`, Other charges `₹40.50`, Round-off `₹0.14`, Total `₹1,078.00` |
| 23 | **Save invoice** | "Invoice saved: INV/2627/00002." Due date 15 days from today; Type B2B. **Lines**: Mango Pickle in two rows, `MP-EARLY` 3 pcs, Taxable `₹300.00`, IGST `₹36.00`, Total `₹336.00`; `MP-LATE` 2 pcs, `₹200.00`, `₹24.00`, `₹224.00`; Khakhra 10 pcs, Discount `₹50.00`, Taxable `₹450.00`, IGST `₹22.50` (5 %), Total `₹472.50`; Packing `₹40.50`, IGST `₹4.86`. Totals as in the preview. "Rupees One Thousand Seventy Eight Only" |
| 24 | **New invoice**, set Invoice date to **D-1**, scan `8901234567906` | The preview cannot be calculated; saving is refused under Invoice date: the date is before the date of the last invoice. Leave with **Cancel** and discard |

## 6. C. Wholesale bill within the state, MRP, place of supply (Nina)

| # | Do | Expected |
|---|----|----------|
| 25 | Menu **Customers**, **New customer**: Name `Surat Kirana Stores`, GSTIN `24KKKKK4444K1ZZ`, Customer type **Wholesale**, Payment terms (days) `7`; **Save customer** | "Customer added." Both customers are listed; `Sahyadri Traders` shows its mobile and GSTIN; the filter Type **Wholesale** shows only Surat Kirana Stores. (A GSTIN with a wrong last character is refused: "Enter a valid GSTIN.") |
| 26 | **Sales invoices**, **New invoice**, Bill type **Wholesale**. In **Customer** type `Surat` and click the match. Type `Mango` in Scan or search product | The match reads "8 pcs to sell. Batch MP-LATE, expires ...". Click it. Set Quantity `2`: Rate is `90` (wholesale price). Preview: Gujarat (from the buyer's GSTIN), Taxable `₹180.00`, CGST `₹10.80`, SGST `₹10.80`, Round-off `₹0.40`, Total `₹202.00` |
| 27 | Change **Rate** to `180`; **Save invoice** | Refused under Rate: "Above MRP ₹200.00" (180 + 12 % = 201.60). Then type `90` again |
| 28a | Under Preview, **Change**, choose `Maharashtra (27)` under Place of supply; then choose **Decide automatically** | With Maharashtra: "(chosen here)", IGST `₹21.60`, Total `₹202.00`. Back: CGST and SGST |
| 28b | Switch **B2B invoice** off and on again; **Save invoice** | "B2C", then "B2B". "Invoice saved: INV/2627/00003." Total `₹202.00`, "Rupees Two Hundred Two Only", Due date 7 days from today |

## 7. D. Ship-to and cancellation (Nina)

| # | Do | Expected |
|---|----|----------|
| 29a | **New invoice** (Cash). Scan `8901234567906`, Quantity `3`. Tick **Ship to a different address**: Shipping address `3 Sample Lane, Pune`, Shipping state `Maharashtra (27)` | "Place of supply: Maharashtra (from the shipping address)", IGST `₹7.50`, Total `₹158.00` |
| 29b | Untick **Ship to a different address**; **Save invoice** | CGST `₹3.75`, SGST `₹3.75`, Round-off `₹0.50`, Total `₹158.00`. "Invoice saved: INV/2627/00004." |
| 29c | Menu **Stock on hand**, finished goods | Jeera Khakhra `7 pcs` |
| 29d | Open `INV/2627/00004`, **Cancel invoice**, Reason `no`; then Reason `Billed by mistake`; **Cancel invoice** | First: "Enter a reason of at least 3 characters." Then "Invoice cancelled."; a red box "Cancelled on ..." with the reason; no Cancel button any more. Jeera Khakhra is `10 pcs` again. The cash receipt this bill made (`₹158.00`) stays on record, marked **Void** (step 63) |

## 8. E. Invoice settings and the printed invoice (Nina)

| # | Do | Expected |
|---|----|----------|
| 30a | Menu **Company**, tab **Profile**: under **Logo** upload `docs\demo\data\MS-2.1\delivery-photo.png` (any small made-up picture will do); **Save profile** | A logo preview; saved |
| 30b | Tab **Bank**: Bank name `Sample Bank`, Branch `Test Branch`, IFSC `ABCD0123456`, Account holder `Maple Pantry Foods`, Account number `000123456789`; **Save bank details** | "Bank details saved." |
| 30c | Tab **Invoices**: UPI ID for payment QR `sample@examplebank`, Invoice terms (two lines) `Goods once sold are not taken back.` and `Subject to Ahmedabad jurisdiction.`, **Print bank details on invoices** on; Invoice template **Standard (A4)**; **Save invoice settings** | "Invoice settings saved." |
| 31 | **Sales invoices**, `INV/2627/00002`, **Print / PDF**, **Download A4** | `INV-2627-00002.pdf`: logo, "Tax Invoice", "Original for recipient"; both GSTINs; Place of supply Maharashtra (27); "Invoice type: B2B", "Bill type: Credit"; HSN, batch and expiry on each line; a rate table with 5% (taxable `450.00`, IGST `22.50`) and 12% (taxable `540.50`, IGST `64.86`); Other charges `40.50`, Round-off `0.14`, Grand total (INR) `1078.00`; amount in words; transport details; terms; bank details with the full account number; a QR "Scan to pay by UPI"; "Authorised signatory". The logo stays inside the page. **Do not pay with the QR** (the UPI ID is made up) |
| 32 | **Print / PDF**, **Download thermal (80 mm)** | A narrow receipt with the same facts. A line reads like `10 pcs x 50.00 - 50.00 = 472.50 (incl. GST)`: the result includes GST and the line ends with `(incl. GST)` |
| 33 | **Print / PDF**, **Print** | The file is saved and also opened in a new tab (allow the pop-up), in A4 |
| 34 | **Company**, **Invoices**: Invoice template **Thermal (80 mm receipt)**, save; on the invoice choose **Print**, then **Download A4**. Set the template back to **Standard (A4)** and save | **Print** gives the narrow receipt; **Download A4** still gives A4 |
| 35 | Open `INV/2627/00004`, **Download A4** | Title "Tax Invoice – Cancelled"; no UPI QR |

## 9. F. Sharing (Nina, on `INV/2627/00002`)

The links start with `http://localhost:5000/v1/shared/invoices/`. They open only on this computer: **a phone cannot open a localhost link.** That is expected here; on a real server the address is the server's public https address.

| # | Do | Expected |
|---|----|----------|
| 36 | **Share** | "Share invoice INV/2627/00002", tabs **Link**, **WhatsApp**, **SMS**, **Email**; "No links yet." |
| 37 | Tab **Link**, Link expires after **7 days**, **Create link**, **Copy link**. Paste it into the private window, not signed in | "Link created. Copy it now: it is not shown again." then "Link copied." The PDF of the invoice opens without sign-in. Keep this tab and the address for step 41 |
| 38 | Tab **WhatsApp** | Mobile number `9876500000`. **Prepare message** shows the invoice number, date, company, `₹1078.00` and a link; **Copy message** copies it. **Open WhatsApp** is optional: it opens WhatsApp's site with the message. **Do not press send**: the number is made up and may belong to a real person |
| 39 | Tab **SMS**, **Prepare message** | The message, and on a computer "Open this on a phone or copy the message." |
| 40 | Tab **Email** (To is `buyer@sahyadri.example.test`), **Send email**; open Mailpit | "Email sent." Mail: subject "Invoice INV/2627/00002 from Maple Pantry Foods", sender name Maple Pantry Foods, reply-to `office@maple.example.test`, a link, no attachment. Its link opens the PDF |
| 41 | Under **Shared links**: **Revoke** on the Link row, **Revoke link**. Reload the tab of step 37 | "Revoke this link?" then "Link revoked."; the row says "Revoked". The reloaded address shows only an error text with "This link is no longer valid" (plain text, no invoice data). The mail's link still opens |
| 42 | Close and reopen **Share** | The list shows the channels, expiry dates and how often each was opened ("Opened 1 time" or more); no link address is shown again |

## 10. Reconciliation: stock and amounts

Menu **Sales invoices**:

| Invoice | Buyer | Status | Taxable | Charges | CGST | SGST | IGST | Round-off | Total |
|---------|-------|--------|---------|---------|------|------|------|-----------|-------|
| `INV/2627/00001` | Cash customer | Issued | 200.00 | 0.00 | 12.00 | 12.00 | 0.00 | 0.00 | **224.00** |
| `INV/2627/00002` | Sahyadri Traders | Issued | 950.00 | 40.50 | 0.00 | 0.00 | 87.36 | 0.14 | **1,078.00** |
| `INV/2627/00003` | Surat Kirana Stores | Issued | 180.00 | 0.00 | 10.80 | 10.80 | 0.00 | 0.40 | **202.00** |
| `INV/2627/00004` | Cash customer | Cancelled | 150.00 | 0.00 | 3.75 | 3.75 | 0.00 | 0.50 | 158.00 |
| **Issued only** | | | **1,330.00** | **40.50** | **22.80** | **22.80** | **87.36** | **0.54** | **1,504.00** |

Check: 1,330.00 + 40.50 + 22.80 + 22.80 + 87.36 + 0.54 = 1,504.00. The numbers run 00001 to 00004 with no gap, although saves were refused in between.

| Stock | How | Must be |
|-------|-----|---------|
| Mango Pickle on hand | 19 - 2 (00001) - 5 (00002) - 2 (00003) | `10 pcs` |
| its batches | `MP-EARLY` 5 - 2 - 3; `MP-LATE` 10 - 2 - 2; `MP-OLD` untouched | 0, `6`, `4` |
| Jeera Khakhra on hand | 20 - 10 (00002) - 3 + 3 (00004 cancelled) | `10 pcs` |
| Ledger tab of each product | the newest movement's Balance | `10` |

| # | Do | Expected |
|---|----|----------|
| 43 | **Sales invoices**: filter Status **Cancelled**, then Invoice type **B2B** with Status **All statuses** | Only 00004; then 00002 and 00003. **Number or buyer** `Sahya` finds 00002 |
| 44 | A saved invoice keeps its rates: **Products**, `Mango Pickle 500 g`, **Use company default** off, Tax rate `GST 18%`, **Save product**; open `INV/2627/00001`; then set the product back to **Use company default** and save | The invoice still shows `(6 %)` CGST and SGST and `₹224.00` |

## 11. G. Permissions

| # | Do | Expected |
|---|----|----------|
| 45 | As Nina: **Roles**, **Add role**: Name `Cashier`; tick **View** and **Create** in the rows **Customers** and **Sales invoices**; **Save role**. **Staff**, **Add staff**: Full name `Meera Demo`, Email `meera@maple.example.test`, role `Cashier`; **Add staff member** | "Role saved."; Meera is listed |
| 46 | In the private window set Meera's password from the Mailpit mail "Set your Kalagee password", sign in as Meera | Her menu has **Sales invoices** and **Customers**, no Stock, Products or Purchasing |
| 47 | Meera: **New invoice** (Cash), scan `8901234567906`, **Save invoice** | "Invoice saved: INV/2627/00005.", `₹53.00` (50 + 1.25 + 1.25, Round-off 0.50). Jeera Khakhra is now 9 |
| 48 | Meera: on that invoice | **Print / PDF** and **Share** are there; **no Cancel invoice** (it needs Edit). Under **Customers** there is no editing of an existing customer ("You can see this customer but not change it.") |
| 49 | Sign Meera out; sign in as Ravi (role `Buyer`) | No **Sales** group. `http://localhost:5173/sales/invoices` and `/sales/customers` show "No access" |

## 12. H. A second company sees none of it

| # | Do | Expected |
|---|----|----------|
| 50 | Sign Ravi out; sign in as `admin@demo-spice.example.test` (the password you set in `DevSeed__Password`, MS-2.1 section 2) | Dashboard of Demo Spice House |
| 51 | **Sales invoices**, then **Customers** | "No invoices yet.", "No customers yet." |
| 52 | **New invoice**: type `8901234567890` and press Enter; in Customer type `Sahyadri` | `No product matches "8901234567890".`; "No customer found." Leave with **Cancel** |
| 53 | Copy the address of `INV/2627/00002` from Nina's window into the private window | "The invoice could not be loaded." (the API answers "not found") |

A share link that is still valid opens for **anyone who has it**, signed in as any company or not signed in: that is its purpose. Revoke it when it should stop.

## 13. I. Payments, advance and receipts (Nina)

From here on the script continues the same sitting and the same data. It assumes steps 1 to 53 are done, **including Meera's bill 00005 (step 47)**; without it Jeera Khakhra stock is one higher, the B2C turnover is `₹50.00` lower and numbers shift by one. Receipt numbers (`RCT/2627/nnnnn`) start with the receipts of the cash bills, so yours may differ by one or two: compare the amounts.

| # | Do | Expected |
|---|----|----------|
| 54 | Sign in as Nina. **Sales invoices**, open `INV/2627/00002` (Sahyadri Traders) | Outstanding `₹1,078.00`; a **Record payment** button; no payments listed yet |
| 55 | **Record payment**. The form "Record payment" opens on the page **Customer payments** with Sahyadri Traders chosen and a table of **Open invoices** (only 00002). Amount (₹) `500`, Mode **UPI**, Reference `UPI-REF-500`; in the row of `INV/2627/00002` type `500` under "Amount for INV/2627/00002" | Below the table: "Nothing left over". Payment date is today |
| 56 | **Save payment**. Then open `INV/2627/00002` again | "Payment recorded: RCT/2627/nnnnn." The payment page shows Mode UPI, Amount `₹500.00`, Set against invoices `₹500.00`, Advance `₹0.00`. The invoice: Outstanding **`₹578.00`** (1,078 - 500) and a table **Receipts** with **UPI** and `₹500.00` |
| 57 | On `INV/2627/00002` (dated today): **Cancel invoice**, Reason `Should be refused`, **Cancel invoice** | The dialog stays open: "A receipt has been set against the invoice, so it cannot be cancelled." Press Escape. The invoice is unchanged, Outstanding `₹578.00` |
| 58 | Menu **Customer payments**, **Record payment**: choose Customer `Sahyadri Traders`, Amount (₹) `1000`, Mode **Bank**, Reference `NEFT-1000`. Leave the invoice amounts empty | "Advance after saving: ₹1,000.00 (estimate)". **Save payment**: the payment page shows Advance **`₹1,000.00`** and Set against invoices `₹0.00` |
| 59 | On that page, **Settle invoices from advance**: in "Amount for INV/2627/00002" type `300`; press the button **Settle invoices from advance** | "Invoices settled from the advance." and "Advance available: ₹700.00." Advance `₹700.00`, Set against invoices `₹300.00`. On the invoice: Outstanding **`₹278.00`** (578 - 300) |
| 60 | **Record payment** once more: Customer Sahyadri, Amount `100`, Mode Cash; in the invoice row type `150`. Do not save; leave with the menu | "The amounts add up to more than ₹100.00." and saving is refused. Nothing is recorded |
| 61 | Menu **Customer payments** | The list holds: the Bank payment `₹1,000.00` and the UPI payment `₹500.00` (Sahyadri Traders), and the receipts of the cash bills as **Cash customer** (steps 62 and 63). Open a row: its number, mode, amount and what it was set against |

Check: invoice 00002 of `₹1,078.00` has `₹500.00` (UPI) and `₹300.00` (from the Bank advance) set against it, so `₹278.00` is outstanding; the Bank payment of `₹1,000.00` keeps `₹700.00` as an advance for later.

## 14. J. Cash bills: automatic receipt, Void marker and the cancel rules (Nina)

| # | Do | Expected |
|---|----|----------|
| 62 | Open `INV/2627/00001` (the first cash bill, dated D-1) | Outstanding `₹0.00`; under **Receipts**: **Cash** `₹224.00`, made when the bill was saved. No **Record payment** button (nothing is owed) and no **Cancel invoice** (not today's bill) |
| 63 | Open `INV/2627/00004` (cancelled in step 29d), then **Customer payments** | The invoice is Cancelled. Its cash receipt (`₹158.00`) is listed with a red **Void** mark; opened, its Status is Void. A void receipt counts nowhere: not in the ledger, ageing or any total |
| 64 | **Sales invoices**, **New invoice** (Cash). Scan `8901234567906`, Quantity `2`. **Paid by** **Card**, **Payment reference** `CARD-0001`. **Save invoice** | Preview before saving: Taxable `₹100.00`, CGST `₹2.50`, SGST `₹2.50`, Round-off `₹0.00`, Total `₹105.00`. "Invoice saved: INV/2627/00006." Outstanding `₹0.00`; Receipts: **Card** `₹105.00`. Jeera Khakhra on hand `7 pcs` |
| 65 | On `INV/2627/00006` (same day): **Cancel invoice**, Reason `Customer changed mind`, **Cancel invoice**. Then **Customer payments** and **Stock on hand** | "Invoice cancelled." although a receipt exists: it is the bill's own receipt. That card receipt (`₹105.00`) now shows **Void**. Jeera Khakhra is `9 pcs` again. The number 00006 is not reused |

**When can an invoice be cancelled?** The rules, all seen in this script:

| Case | Result | Where you saw it |
|------|--------|------------------|
| A cash bill on its own invoice date, with only its own automatic receipt | Cancel works; the receipt becomes **Void**; the stock comes back | Steps 29d and 65 |
| Any invoice on a later day | No **Cancel invoice** button | Steps 15 and 62 |
| An invoice with a receipt you set against it (part payment, or settled from an advance), even on its own day | Refused: "A receipt has been set against the invoice, so it cannot be cancelled." | Step 57 |
| An invoice with a credit note | No button; the page says "This invoice has a credit note and cannot be cancelled." | Step 76 |
| An invoice made from a delivery challan | No button; the page says "This invoice is from a delivery challan and cannot be cancelled. Raise a credit note instead." | Step 84 |

## 15. K. Customer ledger, receivable ageing, turnover, "Created on device" (Nina)

| # | Do | Expected |
|---|----|----------|
| 66 | **Customers**, `Sahyadri Traders`, tab **Ledger** | Opening balance `₹0.00`. Rows in time order: invoice `INV/2627/00002` `₹1,078.00` (balance `1,078.00`); the UPI payment `₹500.00` (mode shown **UPI**, balance `578.00`); the Bank payment `₹1,000.00` (mode **Bank**, balance `-422.00`). Closing balance **`-₹422.00`**, shown as a minus: you owe the customer (the advance of `₹700.00` less the `₹278.00` still owed). Settling from the advance does not add a row: it only re-sorts money already paid |
| 67 | Menu **Receivable ageing** (**As of** is today) | Table, one row per customer, columns Not due, 1 to 30 days, 31 to 60 days, 61 to 90 days, Over 90 days, Unallocated credit, Net owed. **Sahyadri Traders**: Not due `₹278.00`, Unallocated credit `₹700.00`, Net owed `-₹422.00`. **Surat Kirana Stores**: Not due `₹202.00`, Net owed `₹202.00`. Table "Totals of all customers": Not due `₹480.00`, Unallocated credit `₹700.00`, Net owed **`-₹220.00`** (480 - 700). Cash bills owe nothing and do not appear |
| 68 | Set **As of** to **D+10** | Sahyadri still Not due `₹278.00` (due D+15). Surat's `₹202.00` (due D+7) is 3 days late: it moves to **1 to 30 days**. Totals: Not due `₹278.00`, 1 to 30 days `₹202.00`, Unallocated `₹700.00`, Net `-₹220.00` |
| 69 | Set **As of** to **D+100**, then back to today | Sahyadri's `₹278.00` is 85 days late: **61 to 90 days**. Surat's `₹202.00` is 93 days late: **Over 90 days**. Unallocated `₹700.00` and Net `-₹220.00` do not change with the date |
| 70 | **Sales invoices**: look at the card **Turnover** above the list, then **Show months** | **B2B** `₹1,170.50`, **B2C** `₹250.00`, **Total** `₹1,420.50`. The month table adds up to the same total (two rows if D-1 fell in the previous month) |
| 71 | **Customers**, `Surat Kirana Stores`, tab **Ledger** | Opening balance `₹0.00`; one row, invoice `INV/2627/00003` `₹202.00`; Closing balance `₹202.00` (nothing paid yet) |
| 72 | On the page of `Sahyadri Traders` (tab Details) click **Record payment** | The page **Customer payments** opens with the form and Sahyadri Traders already chosen (the same form as step 55). Leave without saving |

Turnover is the taxable value without GST and without round-off, charges included, of issued invoices in the financial year: B2B `990.50` (950.00 + the packing charge 40.50, invoice 00002) + `180.00` (00003); B2C `200.00` (00001) + `50.00` (00005). The cancelled 00004 and 00006 are not counted. Credit notes will take their taxable value off later (step 89).

**"Created on device" and the offline sync (API only).** An invoice made on a phone without a connection is uploaded later with `POST /v1/sync/sales-invoices` (permission Sales invoices: Create, up to 50 invoices per call, each accepted with its final server number, or returned as a conflict when stock would go negative, or rejected; the same invoice sent twice gives one invoice; a device time older than 7 days or ahead of the server is rejected). The app that sends it is built in PH-6, and **no screen of the admin uploads invoices, so this cannot be clicked through here**. The invoice view of such an invoice would show "Created on device" (the phone's time and "device reference DEV-...") next to "Synced" (the server's time). All of it is proven by automatic tests; to see them run (Docker running):

```powershell
dotnet test Kalgee.sln --filter "Batch=WB-2.2.3"
```

`tests/Kalgee.IntegrationTests/Sales/SalesSyncTests.cs` holds the cases (queue of three with one conflict, replay, racing uploads, device-time limits). The screen part is `UI-T-106` in `apps/admin/src/features/sales/receipts.test.tsx`; the real-API run is the last part of `apps/admin/e2e-live/sales.live.spec.ts`.

## 16. L. Credit notes (Nina)

Sales returns are on `INV/2627/00002` (inter-state, B2B): one credit note takes back 2 Mango Pickle (batch `MP-EARLY`, put back in stock) and 1 Jeera Khakhra (damaged, not put back). Per unit the invoice has Mango taxable `100.00` + IGST `12.00`, and Jeera taxable `45.00` (after the discount) + IGST `2.25`.

| # | Do | Expected |
|---|----|----------|
| 73 | Open `INV/2627/00002`, **Return goods** | A form "Credit note" with one group per invoiced line: Mango Pickle (batch `MP-EARLY`) "Sold 3 pcs, returned 0", Mango Pickle (batch `MP-LATE`) "Sold 2 pcs, returned 0", Jeera Khakhra "Sold 10 pcs, returned 0"; each with **Quantity to return** and **Put back in stock** (on by default) |
| 74 | In the `MP-EARLY` group Quantity to return `2` (leave **Put back in stock** on). In Jeera Khakhra: `1` and **untick Put back in stock**. Reason `Two jars came back, one packet damaged` | The estimate under the form: taxable `₹245.00` + tax `₹26.25` = `₹271.25` (200.00 + 45.00; 24.00 + 2.25) |
| 75 | **Save credit note** | "Credit note saved: CN/2627/00001." The note: Buyer Sahyadri Traders, Type **B2B** (inherited from the invoice), Taxable `₹245.00`, IGST `₹26.25`, Round-off `-₹0.25`, Total **`₹271.00`**. Lines: Mango `2`, stock **Put back**; Jeera `1`, **Not restocked**. The packing charge of the invoice is not returned |
| 76 | **Stock on hand**, then reopen `INV/2627/00002` | Mango Pickle `12 pcs`, and the Ledger of the product shows the 2 back in batch **`MP-EARLY`** (`2`, not `MP-LATE`). Jeera Khakhra still `9 pcs` (the damaged one is not counted). On the invoice: the lines show returned `2` and `1`, a **Credit notes** section with `CN/2627/00001`, **Outstanding `₹7.00`** (278 - 271: the note reduces what the invoice owes), **no Cancel invoice** button and the sentence "This invoice has a credit note and cannot be cancelled." |
| 77 | **Return goods** again. In the `MP-EARLY` group (now "Sold 3 pcs, returned 2") type `2`; **Save credit note** | A message on that line: you cannot return more than sold minus already returned. Nothing is saved, stock and quantities unchanged. Leave with **Cancel** |
| 78 | Menu **Credit notes**, open `CN/2627/00001`, **Download PDF** | The list shows the note (Invoice 00002, Type B2B, Total `₹271.00`). The page shows the same figures; the file `CN-2627-00001.pdf` opens: note number, invoice number, buyer, lines, taxable `245.00`, IGST `26.25`, round-off, total `271.00` |
| 79 | Open `INV/2627/00001` (the B2C cash bill of 2 Mango, CGST 12.00 and SGST 12.00), **Return goods**, Quantity to return `1`, Put back in stock on, Reason `One jar returned`; **Save credit note** | Estimate taxable `₹100.00` + tax `₹12.00`. "Credit note saved: CN/2627/00002." Type **B2C**, Taxable `₹100.00`, CGST `₹6.00`, SGST `₹6.00`, Total **`₹112.00`**. Mango Pickle `13 pcs`; batch `MP-EARLY` is at `3` (the batch it came from). No money is paid back by the system: cash refunds are not built; the note only reduces what the customer owes |

Rounding of a note (per OQ-100 above): step 75 adds to 271.25 and rounds to 271.00; each further note is rounded on its own. The CA decides whether the last note of an invoice should take the remainder instead.

## 17. M. Delivery challans (Nina)

Goods sent on approval leave your stock but are not sold: no invoice, no ledger entry. Only what the buyer keeps is invoiced; the rest comes back to the same batches. Sent: 3 Mango Pickle and 4 Jeera Khakhra to Sahyadri Traders; kept: 2 and 2; returned: 1 and 2.

| # | Do | Expected |
|---|----|----------|
| 80 | Menu **Delivery challans**, **New challan**. **Purpose** **On approval** (if the list does not take a mouse click, press the arrow-down key and Enter), Customer `Sahyadri`: click the match. In **Scan or search product** type `8901234567890`, Enter: Quantity `3` (the batch is `MP-EARLY`, the earliest to expire, with exactly 3 left). Scan `8901234567906`: Quantity `4`. Notes `For approval at the buyer`. **Save challan** | A note says the stock leaves now. "Delivery challan saved: DC/2627/00001." Status **Open**; the page says "Not a tax invoice". Table of lines: Mango `MP-EARLY` Sent `3`, Invoiced `0`, Returned `0`, Open `3`; Jeera Sent `4`, Open `4`; a column **Value (information)**. **Stock on hand**: Mango Pickle `10 pcs` (`MP-EARLY` is `0`), Jeera Khakhra `5 pcs`. **Sales invoices** has no new invoice (the last is still 00006) |
| 81 | **New challan**, scan `8901234567906`, Quantity `100`; **Save challan**. Leave with the menu and discard | A message on the line: more than the stock; nothing is saved. Jeera Khakhra stays `5 pcs` |
| 82 | Open `DC/2627/00001`, **Invoice sold units**. In the form "Invoice from challan": Bill type **Credit**; **Quantity sold**: Mango `2`, Jeera `2`. Look at **Preview** | Rates come from the challan: `100` and `50`. Preview: Place of supply Maharashtra (from the buyer's GSTIN), Taxable `₹300.00` (200.00 + 100.00), IGST `₹29.00` (24.00 + 5.00), Round-off `₹0.00`, Total `₹329.00` |
| 83 | **Save invoice** | "Invoice saved: INV/2627/00007." Type B2B, Due date 15 days from today, `₹329.00`. **Stock on hand** has not moved: Mango `10 pcs`, Jeera `5 pcs`. The challan: Invoiced `2` and `2`, Open `1` and `2`; Status still **Open**; "Invoices of this challan" lists 00007. Try **Invoice sold units** again with Mango `2` (only 1 is open): a message on the line, nothing saved |
| 84 | Open `INV/2627/00007` | Under the buttons: "This invoice is from a delivery challan and cannot be cancelled. Raise a credit note instead." **There is no Cancel invoice button.** **Return goods** is offered |
| 85 | Back on `DC/2627/00001`, **Return unsold**. In the dialog "Return unsold stock" enter Mango `1` and Jeera `1`; confirm with the button that starts with **Return** | "Unsold stock returned." Returned `1` and `1`, Open `0` and `1`; Status still **Open** (Jeera has 1 open). Mango Pickle `11 pcs`, batch `MP-EARLY` `1` (the same batch it left from); Jeera Khakhra `6 pcs` |
| 86 | **Return unsold** again: Jeera `1` | "Unsold stock returned." Status **Closed**; Open `0` everywhere; the buttons **Invoice sold units** and **Return unsold** are gone. Jeera Khakhra `7 pcs`. Trying to invoice or return on a closed challan is refused by the server (covered by an automatic test) |
| 87 | **Download PDF** on the challan; menu **Delivery challans** | The file (for example `DC-2627-00001.pdf`) opens with the challan number, consignee, lines and "Not a tax invoice". The list shows `DC/2627/00001`, Sahyadri Traders, Purpose On approval, Status **Closed**, Value (information) |

## 18. N. Sales tax summary: B2B and B2C apart (Nina)

| # | Do | Expected |
|---|----|----------|
| 88 | Menu **Sales tax summary** | It opens on **last month** (From date the first and To date the last day of the previous month): this month's figures are not in it, so it shows only what was made last month (nothing, in a fresh database). **Change the dates**: **From date** **D-1**, **To date** today |
| 89 | Read the table "Sales tax summary" (rows B2B and B2C, each with Invoices, Credit notes and Net; then Total) and the note about cancelled invoices. Then open **Sales invoices** and its **Turnover** card | As in the table below. Cancelled invoices left out: `2` (00004 and 00006). Turnover card: B2B `₹1,225.50`, B2C `₹150.00`, Total **`₹1,375.50`**: the Net taxable of the summary (invoices less credit notes) |

| | Count | Taxable | CGST | SGST | IGST | Total |
|---|---|---|---|---|---|---|
| B2B invoices: 00002, 00003, 00007 | 3 | 1,470.50 | 10.80 | 10.80 | 116.36 | 1,609.00 |
| B2B credit notes: CN 1 | 1 | 245.00 | 0.00 | 0.00 | 26.25 | 271.00 |
| **B2B net** | | **1,225.50** | 10.80 | 10.80 | 90.11 | **1,338.00** |
| B2C invoices: 00001, 00005 | 2 | 250.00 | 13.25 | 13.25 | 0.00 | 277.00 |
| B2C credit notes: CN 2 | 1 | 100.00 | 6.00 | 6.00 | 0.00 | 112.00 |
| **B2C net** | | **150.00** | 7.25 | 7.25 | 0.00 | **165.00** |
| **Together** | | **1,375.50** | 18.05 | 18.05 | 90.11 | **1,503.00** |

Check: taxable 1,225.50 + 150.00 = 1,375.50; total 1,338.00 + 165.00 = 1,503.00. Taxable of an invoice includes its charges (00002: 950.00 + 40.50 = 990.50). Round-offs make up the rest: 1,375.50 + 18.05 + 18.05 + 90.11 = 1,501.71, and the round-offs are 0.79 (B2B) + 0.50 (B2C) = 1.29 (1,501.71 + 1.29 = 1,503.00).

## 19. Reconciliation of payments, returns and challans

| Invoice | Total | Set against it | Credit note | Outstanding |
|---------|-------|----------------|-------------|-------------|
| `INV/2627/00001` (cash, B2C) | 224.00 | 224.00 own receipt | 112.00 (CN 2, goods back, no cash paid out) | 0.00 (no customer to offset) |
| `INV/2627/00002` Sahyadri | 1,078.00 | 500.00 UPI + 300.00 from advance | 271.00 | **7.00** |
| `INV/2627/00003` Surat | 202.00 | 0.00 | 0.00 | **202.00** |
| `INV/2627/00004`, `00006` | cancelled | receipts Void | | 0.00 |
| `INV/2627/00005` (Meera) | 53.00 | 53.00 own receipt | 0.00 | 0.00 |
| `INV/2627/00007` (challan) | 329.00 | 0.00 | 0.00 | **329.00** |

Check for Sahyadri: ledger 1,078.00 - 500.00 - 1,000.00 - 271.00 + 329.00 = **-364.00**, and ageing agrees: Not due 336.00 (7.00 + 329.00), Unallocated credit 700.00, Net owed `-364.00`. With Surat: totals Not due `₹538.00`, Unallocated `₹700.00`, Net `-₹162.00` (538 - 700). (The credit note of 00001 has no customer, so it is in no ledger.)

| Stock | How | Must be |
|-------|-----|---------|
| Mango Pickle on hand | 10 (end of section 10) + 2 (CN 1) + 1 (CN 2) - 3 (challan) + 1 (returned unsold) | `11 pcs` |
| its batches | `MP-EARLY` 0 + 2 + 1 - 3 + 1; `MP-LATE`; `MP-OLD` | `1`, `6`, `4` |
| Jeera Khakhra on hand | 9 (after 00005) - 2 + 2 (00006 cancelled) + 0 (CN 1, damaged) - 4 (challan) + 1 + 1 (returned unsold) | `7 pcs` |
| Ledger tab of each product | the newest movement's Balance | `11` and `7` |

The kept 2 + 2 units were invoiced on 00007 and did not move stock again.

## 20. O. Permissions for payments, returns and challans

| # | Do | Expected |
|---|----|----------|
| 90 | As Nina: **Roles**, **Add role**: Name `Collector`; tick only **View** in the rows **Customers**, **Sales invoices**, **Customer receipts**, **Sales returns** and **Delivery challans**; **Save role**. **Staff**, **Add staff**: Full name `Kiran Demo`, Email `kiran@maple.example.test`, role `Collector`; **Add staff member**. In the private window set Kiran's password from the Mailpit mail and sign in as Kiran | "Role saved."; Kiran is listed |
| 91 | Kiran: look at the menu, then **Customer payments**, an invoice with an outstanding amount (`INV/2627/00003`), a payment page, `CN/2627/00001` and `DC/2627/00001` | Menu: Sales invoices, Customers, **Customer payments**, **Receivable ageing**, **Credit notes**, **Delivery challans**, **Sales tax summary**. Everything can be read. **No** Record payment button (page and invoice), no "Settle invoices from advance", no **Return goods**, no **New challan**, no **Invoice sold units** or **Return unsold**, no **Cancel invoice** |
| 92 | Sign Kiran out; sign in as Meera (role `Cashier`) | Menu: Sales invoices, Customers and **Sales tax summary** (it needs only the right to see invoices); **no** Customer payments, Receivable ageing, Credit notes or Delivery challans. `http://localhost:5173/sales/receipts`, `/sales/ageing`, `/sales/credit-notes` and `/sales/challans` show "No access". On an invoice: no **Record payment**, no **Return goods**, no ledger tab on a customer |
| 93 | Sign Meera out; sign in as Ravi (role `Buyer`) | None of the five addresses above and `/sales/tax-summary` opens: "No access" |

## 21. P. A second company sees none of it

| # | Do | Expected |
|---|----|----------|
| 94 | Sign Ravi out; sign in as `admin@demo-spice.example.test`. Menu **Customer payments**, **Receivable ageing**, **Credit notes**, **Delivery challans**, **Sales invoices** (card Turnover) | Empty lists ("No credit notes yet.", no payments, no challans, ageing without a customer); Turnover B2B `₹0.00`, B2C `₹0.00`, Total `₹0.00`. (If an entry is missing, the sample company's plan lacks that module: give it a plan with the three modules as in section 3 steps 1 and 2, or skip that line) |
| 95 | **Sales tax summary**, From date **D-1**, To date today | All counts `0` and all amounts `₹0.00`, cancelled invoices `0`. Nina's `₹1,503.00` is not in it |
| 96 | Copy the addresses of the Bank payment, `CN/2627/00001`, `DC/2627/00001` and Sahyadri's ledger (`/sales/customers/<id>?tab=ledger`) from Nina's window into this window | Each shows a not-found or "could not be loaded" text without the number or any amount |

## 22. If something fails

| Symptom | What to do |
|---------|------------|
| `start.cmd` reports a migration error, or saving an invoice or opening one fails with a server error right after the upgrade | The database holds an earlier version of a migration. `.\stop.cmd`, `docker compose -f docker-compose.dev.yml down -v` (deletes local data), `start.cmd`, then "Start fresh" |
| No **Sales** menu, or "No access" for Nina | The company is still on a plan without the modules (steps 1 to 3). Sign out and in again after the upgrade |
| No **Customer payments**, **Receivable ageing** or **Ledger** tab on a customer | The plan lacks **Customer receipts**. Upgrade the plan with it (steps 1 and 2) |
| No **Credit notes** or no **Return goods** | The plan lacks **Sales returns**; or the invoice is cancelled or already fully returned |
| No **Delivery challans** | The plan lacks **Delivery challans** |
| **Upgrade** is not offered in step 2 | The company has no running plan: use **Assign plan** with `Selling six` |
| Step 9: the product is not under Stock on hand, or no **Opening stock** | Check the product was saved and is Active. Opening stock is closed once an item has other movements: use an adjustment |
| Step 12 takes `MP-LATE` or `MP-OLD` | Check the three expiry dates of step 9 |
| Totals differ by the GST | **Prices include tax** must be off (step 4) and the product rates as in steps 7 and 8 |
| Numbers are not 00001 onwards | Invoices existed already in this company; compare amounts only |
| Step 12: the back date is refused | An invoice dated today already exists; skip the back date (the numbers stay the same, but 00001 then has a Cancel button) |
| Step 57 lets you cancel, or step 65 refuses | A payment was set against the invoice (step 57 must refuse), or the bill is not from today (step 65 needs the day of the bill) |
| Ageing shows nothing late | The **As of** date is today. Set it to **D+10** or **D+100** (steps 68, 69): the script cannot create invoices that are really that old |
| The Sales tax summary shows zeros | It opens on last month. Set **From date** and **To date** (step 88) |
| Credit note estimate and saved note differ by a paisa | The screen estimates; the saved note gives the last quantity of a line the remainder, so both its taxable and tax add up exactly. The saved figures are the final ones |
| The **Purpose** list of a new challan does not take the click | Use the keyboard: arrow down, Enter. A known item to look at (it worked with the keyboard in the automatic live run) |
| Figures differ by one unit or `₹50.00` | Meera's bill 00005 (step 47) was not made. Compare with that difference |
| The PDF has no bank details | **Print bank details on invoices** off, no bank name, or the master key is not set (section 1, step 2) |
| The share link does not open | It opens only on this computer, and only while the API runs. A revoked or expired link says "This link is no longer valid". More than 30 opens a minute are refused for a moment |
| Mailpit shows no mail | Refresh it. Check that the `mailpit` container runs in Docker |
| Any other difference | Stop at the first one, note the step number and what you see, and send it |

## 23. Not shown by this script

- **Offline sync and "Created on device" on screen** (WB-2.2.3): API only, see section 15; proven by automatic tests, not by a click. The phone app is built in PH-6.
- **Overdue invoices of real age** (ageing buckets are shown with the **As of** date, not with invoices that are 10 or 45 days old: the series does not allow back-dating), and the real clock of a 10-days-late invoice (automatic test with a fake clock).
- **Cash refunds, cheque clearing, bank reconciliation, payment reminders to customers, sales debit notes**: not built (later releases or WB-2.3.4). A credit note reduces the balance; no money is sent back.
- **The residue of several notes against one invoice** (OQ-100, up to ₹0.50 per note, a question for the CA): described in the rounding paragraph above, not produced here.
- **Turnover with brought-forward amounts and popups, the 6-digit HSN check** (built and switched off), **the GST ledger and CA pack**, **exhibition stall billing and stock transfers**: WB-3.4.1 to WB-3.4.3 and PH-3.
- **The text inside the credit note and challan PDFs** is for you to read once; the automatic tests check it.
- The final MS-2.2 journey and regression (WB-2.2.5).
- **The CA review of the invoice layout** and of the CA items in `Initial-Requirement/Phase-2/Milestone-2/Batch-1/requirement.md` (numbering, rounding, MRP, place of supply, offline numbering) and OQ-100: still open.
- Opening a link on a phone, sending a real WhatsApp, SMS or email, scanning with a real scanner or camera, printing on a real thermal printer.
- A link expiring (the shortest is 1 day), the limit of 200 invoice emails a day, the restart of numbering on 1 April, two people selling the last units or settling the last amount at once: covered by automatic tests or not testable in one sitting.
- e-Invoice (IRN) and e-way bill filing, sending through your own WhatsApp or SMS provider, offers and coupons: later releases or batches.

## 24. Accept or report

If everything works, say that WB-2.2.1, WB-2.2.2, WB-2.2.3 and WB-2.2.4 pass your check. If not, send the step number and what you saw. When you are done, `.\stop.cmd` stops the apps.

| Item | Result (pass / fail, date, note) |
|------|----------------------------------|
| Section 3: modules (with Customer receipts, Sales returns, Delivery challans), items, tax, stock (steps 1 to 10) | |
| Section 4, A: walk-in bill, earliest batch, expired skipped (steps 11 to 15) | |
| Section 5, B: B2B inter-state, short stock, split, discount, charge, back date (steps 16 to 24) | |
| Section 6, C: wholesale, MRP, place of supply, B2B switch (steps 25 to 28b) | |
| Section 7, D: ship-to and cancellation (steps 29a to 29d) | |
| Section 8, E: settings, A4, thermal (incl. GST), print, cancelled print (steps 30a to 35) | |
| Section 9, F: link, WhatsApp, SMS, email, revoke (steps 36 to 42) | |
| Section 10: reconciliation, all rows equal (steps 43, 44) | |
| Section 11, G: cashier and buyer rights (steps 45 to 49) | |
| Section 12, H: second company sees nothing (steps 50 to 53) | |
| Section 13, I: part payment, advance, settle from advance, over-allocation refused (steps 54 to 61) | |
| Section 14, J: cash receipt, Void on same-day cancel, cancel rules (steps 62 to 65) | |
| Section 15, K: ledger, ageing on three dates, turnover (steps 66 to 70); sync tests run (section 15) | |
| Section 16, L: credit notes, Put back in stock on and off, B2B and B2C, PDF, refusal (steps 73 to 79) | |
| Section 17, M: challan, invoice in part, not cancellable, return unsold, closed, PDF (steps 80 to 87) | |
| Section 18, N: sales tax summary, B2B and B2C apart (steps 88, 89) | |
| Section 19: reconciliation of payments, returns, challans and stock, all rows equal | |
| Section 20, O: Collector, Cashier and Buyer rights (steps 90 to 93) | |
| Section 21, P: second company sees nothing (steps 94 to 96) | |
| CA review of the invoice layout; CA answer on OQ-100 (rounding of credit notes) | |
| Signed (name, date) | |
