# Demo script: milestone MS-2.2, what is built so far (Sales: customers, sales invoices, invoice documents)

On your own computer with your local database. All names and numbers below are made up. No email leaves your computer: every mail is caught by Mailpit.

This script covers **WB-2.2.1** (customers, sales invoices with first-expiry-first batches, place of supply, B2B and B2C, cancel) and **WB-2.2.2** (A4 and thermal invoice, download, share link, WhatsApp, SMS, email, revoke, invoice settings). **Payments and receipts, the customer ledger and ageing, sales returns and credit notes, and delivery challans are not built yet** (WB-2.2.3 and WB-2.2.4). This is not the final demo of MS-2.2, and WB-2.2.2 stays open until your CA has checked the invoice layout.

You will show: a walk-in cash bill by barcode that takes the batch expiring first and skips the expired one; an inter-state B2B credit bill with a quick-added customer, a quantity split over two batches, a discount and another charge; a refusal when stock is short; an intra-state wholesale bill with the wholesale price and an MRP refusal; a cancellation that returns the stock; the printed invoice with logo, terms, bank details and UPI QR; a link that opens without sign-in and stops after revoking; an email in Mailpit; a cashier and a staff member without rights; and a second company that sees none of it.

Text in `<angle brackets>` is for you to replace. Never write a real password or key into a file of this project.

Parts of this flow also run automatically: `apps/admin/e2e/sales-invoices.spec.ts` (`@WB-2.2.1`), `apps/admin/e2e/sales-documents.spec.ts` (`@WB-2.2.2`) and `apps/admin/e2e-live/sales.live.spec.ts` (real API, throwaway database). Those tests use their own data: the numbers in this script are worked out from the calculation rules, and checking them is part of the test.

Money is shown as `₹1,078.00` on screen and as `1078.00` in the PDF. Invoice numbers (`INV/2627/00001`) carry the financial year of the invoice date (2026-27 for dates from April 2026 to March 2027); in another year the middle part differs.

**Dates used below.** Work them out once and note them: **D-1** = yesterday, **D+30**, **D+60**, **D+90** = 30, 60 and 90 days after today. Do the whole script on one day (cancelling depends on it).

## 1. Before you start (once)

1. Docker Desktop is running, and you are on the branch that holds this work (`feature/ms-2.2-sales`). The Super Admin user secrets are set (see [MS-1.1.md](MS-1.1.md), section 1).
2. For the bank details on the printed invoice (step 28), the secret-store master key must be set (see [MS-1.3.md](MS-1.3.md), section 1, "Master key"). If it is already set, do not set it again.
3. Stop the apps if they are running, so that the new code and database changes are used:

   ```powershell
   .\stop.cmd
   ```

4. **Database.** `start.cmd` applies the new migrations (`Ms22SalesInvoices`, `Ms22InvoiceDocuments`) by itself and keeps your data. But if your local database **already applied an earlier version** of one of them (the apps were started while this milestone was still being built), or of the first `Ms21PurchaseBills`, it must be recreated. After `.\stop.cmd`:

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
| 1 | Sign Nina out if she is signed in; sign in as the Super Admin. Menu **Plans**, **New plan**: Plan name `Selling six`; under Monthly: Price (INR) `999`, Staff limit `5`; under Modules tick **Staff**, **Roles**, **Units**, **Suppliers**, **Tax**, **Stock**, **Raw materials**, **Alerts**, **Purchase orders**, **Goods receipts**, **Purchase bills**, **Purchase returns**, **Supplier payments**, and also **Categories**, **Products**, **Customers** and **Sales invoices**; **Create plan** | "Plan created." |
| 2 | Menu **Companies**, `Maple Pantry Foods`, tab **Subscription**, **Upgrade**: Plan `Selling six`, Billing cycle Monthly, Reason `Add sales`; **Upgrade plan** | "Plan upgraded." (Editing `Buying six` would not be enough: a running subscription keeps its terms) |
| 3 | **User menu**, **Sign out**. Sign in as Nina | The menu has the group **Sales** with **Sales invoices** and **Customers**, and **Products** and **Categories** |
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
| 15 | **Save invoice** | "Invoice saved: INV/2627/00001." The invoice: Buyer "Cash customer", Status "Issued", Type B2C, Supply "Intra-state (CGST and SGST)", Due date D-1; "Rates are without GST. Rupees Two Hundred Twenty Four Only". **There is no Cancel invoice button**: an invoice can be cancelled only on its own invoice date |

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
| 29d | Open `INV/2627/00004`, **Cancel invoice**, Reason `no`; then Reason `Billed by mistake`; **Cancel invoice** | First: "Enter a reason of at least 3 characters." Then "Invoice cancelled."; a red box "Cancelled on ..." with the reason; no Cancel button any more. Jeera Khakhra is `10 pcs` again |

## 8. E. Invoice settings and the printed invoice (Nina)

| # | Do | Expected |
|---|----|----------|
| 30a | Menu **Company**, tab **Profile**: under **Logo** upload `docs\demo\data\MS-2.1\delivery-photo.png` (any small made-up picture will do); **Save profile** | A logo preview; saved |
| 30b | Tab **Bank**: Bank name `Sample Bank`, Branch `Test Branch`, IFSC `ABCD0123456`, Account holder `Maple Pantry Foods`, Account number `000123456789`; **Save bank details** | "Bank details saved." |
| 30c | Tab **Invoices**: UPI ID for payment QR `sample@examplebank`, Invoice terms (two lines) `Goods once sold are not taken back.` and `Subject to Ahmedabad jurisdiction.`, **Print bank details on invoices** on; Invoice template **Standard (A4)**; **Save invoice settings** | "Invoice settings saved." |
| 31 | **Sales invoices**, `INV/2627/00002`, **Print / PDF**, **Download A4** | `INV-2627-00002.pdf`: logo, "Tax Invoice", "Original for recipient"; both GSTINs; Place of supply Maharashtra (27); "Invoice type: B2B", "Bill type: Credit"; HSN, batch and expiry on each line; a rate table with 5% (taxable `450.00`, IGST `22.50`) and 12% (taxable `540.50`, IGST `64.86`); Other charges `40.50`, Round-off `0.14`, Grand total (INR) `1078.00`; amount in words; transport details; terms; bank details with the full account number; a QR "Scan to pay by UPI"; "Authorised signatory". The logo stays inside the page. **Do not pay with the QR** (the UPI ID is made up) |
| 32 | **Print / PDF**, **Download thermal (80 mm)** | A narrow receipt with the same facts. A line reads like `10 pcs x 50.00 - 50.00 = 472.50`: the result includes GST and is marked (incl. GST) |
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

## 13. If something fails

| Symptom | What to do |
|---------|------------|
| `start.cmd` reports a migration error, or saving an invoice or opening one fails with a server error right after the upgrade | The database holds an earlier version of a migration. `.\stop.cmd`, `docker compose -f docker-compose.dev.yml down -v` (deletes local data), `start.cmd`, then "Start fresh" |
| No **Sales** menu, or "No access" for Nina | The company is still on a plan without the modules (steps 1 to 3). Sign out and in again after the upgrade |
| **Upgrade** is not offered in step 2 | The company has no running plan: use **Assign plan** with `Selling six` |
| Step 9: the product is not under Stock on hand, or no **Opening stock** | Check the product was saved and is Active. Opening stock is closed once an item has other movements: use an adjustment |
| Step 12 takes `MP-LATE` or `MP-OLD` | Check the three expiry dates of step 9 |
| Totals differ by the GST | **Prices include tax** must be off (step 4) and the product rates as in steps 7 and 8 |
| Numbers are not 00001 onwards | Invoices existed already in this company; compare amounts only |
| Step 12: the back date is refused | An invoice dated today already exists; skip the back date (the numbers stay the same, but 00001 then has a Cancel button) |
| The PDF has no bank details | **Print bank details on invoices** off, no bank name, or the master key is not set (section 1, step 2) |
| The share link does not open | It opens only on this computer, and only while the API runs. A revoked or expired link says "This link is no longer valid". More than 30 opens a minute are refused for a moment |
| Mailpit shows no mail | Refresh it. Check that the `mailpit` container runs in Docker |
| Any other difference | Stop at the first one, note the step number and what you see, and send it |

## 14. Not shown by this script

- **Payments, receipts, customer ledger, receivable ageing, turnover and offline sync** (WB-2.2.3), **sales returns, credit notes, delivery challans and tax totals** (WB-2.2.4): not built. A cash bill creates no receipt yet, and the UPI QR always asks for the full total.
- The final MS-2.2 journey and regression (WB-2.2.5).
- **The CA review of the invoice layout** and of the CA items in `Initial-Requirement/Phase-2/Milestone-2/Batch-1/requirement.md` (numbering, rounding, MRP, place of supply, offline numbering): still open.
- Opening a link on a phone, sending a real WhatsApp, SMS or email, scanning with a real scanner or camera, printing on a real thermal printer.
- A link expiring (the shortest is 1 day), the limit of 200 invoice emails a day, the restart of numbering on 1 April, two people selling the last units at once: covered by automatic tests or not testable in one sitting.
- e-Invoice (IRN) and e-way bill filing, sending through your own WhatsApp or SMS provider, offers and coupons: later releases or batches.

## 15. Accept or report

If everything works, say that WB-2.2.1 and WB-2.2.2 pass your check. If not, send the step number and what you saw. When you are done, `.\stop.cmd` stops the apps.

| Item | Result (pass / fail, date, note) |
|------|----------------------------------|
| Section 3: modules, items, tax, stock (steps 1 to 10) | |
| Section 4, A: walk-in bill, earliest batch, expired skipped (steps 11 to 15) | |
| Section 5, B: B2B inter-state, short stock, split, discount, charge, back date (steps 16 to 24) | |
| Section 6, C: wholesale, MRP, place of supply, B2B switch (steps 25 to 28b) | |
| Section 7, D: ship-to and cancellation (steps 29a to 29d) | |
| Section 8, E: settings, A4, thermal, print, cancelled print (steps 30a to 35) | |
| Section 9, F: link, WhatsApp, SMS, email, revoke (steps 36 to 42) | |
| Section 10: reconciliation, all rows equal (steps 43, 44) | |
| Section 11, G: cashier and buyer rights (steps 45 to 49) | |
| Section 12, H: second company sees nothing (steps 50 to 53) | |
| CA review of the invoice layout | |
| Signed (name, date) | |
