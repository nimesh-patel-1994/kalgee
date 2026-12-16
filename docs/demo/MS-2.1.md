# Demo script: milestone MS-2.1 (Purchasing: orders, receiving, bills, payments and returns)

About 80 minutes, on your own computer with your local database. All names and numbers below are made up. No email leaves your computer: every mail is caught by Mailpit.

You will show: stock of a raw material falls below its minimum and raises an alert; the alert becomes a purchase order; a staff order above the approval value waits and the Company Admin approves it (another one is rejected and cancelled); the goods arrive in two parts (a scanned code, a delivery photo, an over-receipt refused); a purchase bill is entered on the first receipt at a higher rate, a duplicate supplier bill number is refused, a direct bill adds stock and carries the supplier's PDF; payments are part-paid, paid in advance and settled from the advance; 5 units go back to the supplier with a debit note; the supplier ledger, the payable ageing and the bill PDF agree; staff without rights are kept out; a second company sees none of it; and the ready-made sample data of "Demo Grains Co" is checked against known numbers.

Text in `<angle brackets>` is for you to replace. Never write a real password or key into a file of this project.

The same flow runs automatically: `tests/Kalgee.IntegrationTests/Journeys/PurchasingJourneyTests.cs` (scenario BE-T-194, over HTTP on a throwaway database) and `apps/admin/e2e/journey-purchasing.spec.ts` (`@MS-2.1`, J-9, on the production build with a mocked API). Sections 5 to 11 below use the numbers of the first one, so the totals in section 11 are the ones that test asserts.

Money is shown as `₹1,176.25`. Quantities are in kg. The document numbers (`PO/2627/00001`) carry the financial year of today's date (2026-27 for dates from April 2026 to March 2027); in another year the middle part differs, the rest is the same.

## 1. Before you start (once)

1. Docker Desktop is running. The Super Admin user secrets are set (see [MS-1.1.md](MS-1.1.md), section 1).
2. If the apps are still running from before, stop them, so that the new code and the new database changes are used:

   ```powershell
   .\stop.cmd
   ```

3. **Database.** `start.cmd` applies the new database changes (the migrations named `Ms21...`: `Ms21PurchaseOrders`, `Ms21PurchaseUploadPurposes`, `Ms21GoodsReceipts`, `Ms21PurchaseBills`, `Ms21PayablesAndReturns`) by itself. But if your local database already applied the **first** version of `Ms21PurchaseBills` (migration id `20261214072001`, applied while the milestone was still being built), recreate it. This deletes your local data. Run it after `.\stop.cmd`:

   ```powershell
   docker compose -f docker-compose.dev.yml down -v
   ```

4. The two files you will upload are in the project folder under `docs\demo\data\MS-2.1\`: `delivery-photo.png` (a small made-up picture, for the goods receipt) and `supplier-bill-SM-2.pdf` (a made-up one-page "supplier bill", for the direct bill). Upload them as they are.
5. Your own test sign-in (the one in `CLAUDE.local.md`) is for a local database only. If you use it as the Super Admin and it does not exist in this database, use the Super Admin of MS-1.1 section 1. This script never needs to name it.

Running the demo again on the same database: a GSTIN, a PAN, an email address and a plan name can be used once. Use the company `Maple Pantry Foods 2` with GSTIN `24HHHHH7777H1ZB`, the plan `Buying six 2`, and emails `nina2@...`, `ravi2@...`, `tara2@...` (everything else in the script stays the same).

## 2. Start

1. Double-click `start.cmd`. Wait until the browser opens http://localhost:5173.
2. Open Mailpit in a second tab: http://localhost:8025.
3. One browser holds only one sign-in. The script uses two windows:
   - **normal window**: the Super Admin first (section 3), then, from step 6 on, **Nina**, the Company Admin;
   - **private (incognito) window**: **Ravi** (buyer staff), later **Tara**, later the Admin of the second company.

   Open each mail link from Mailpit in the window of the person it is for (copy the link).
4. **Sample data** (needed for sections 14 and 15). In PowerShell in the project folder, after `start.cmd` has run (the same tool as in MS-1.1 section 7):

   ```powershell
   $env:DOTNET_ENVIRONMENT = 'Development'
   $env:ConnectionStrings__Default = 'Host=localhost;Port=5432;Database=kalgee_dev;Username=kalgee'
   $env:PGPASSWORD = '<the PGPASSWORD value of the api app in run\run.json>'
   $env:DevSeed__Password = '<one-password-for-all-demo-accounts>'
   dotnet run --project tools/DevSeed
   ```

   Expected: two "Created ..." lines for "Demo Grains Co" and "Demo Spice House" with their sign-in emails, then "Created sample purchasing records for Demo Grains Co." and "Sign in with the password you set in DevSeed__Password.". A second run says "The demo companies are already there." and creates nothing more. If the demo companies already existed from an earlier run, you get only the "sample purchasing records" line (and "The demo companies are already there."). The tool refuses a database that is not on this computer.

## 3. The Super Admin makes the plan and the company (normal window)

| # | Do | Expected |
|---|----|----------|
| 1 | Sign in as the Super Admin. Menu **Plans**, **New plan**: Plan name `Buying six`; under Monthly: Price (INR) `999`, Staff limit `5`; under Modules tick **Staff**, **Roles**, **Units**, **Suppliers**, **Tax**, **Stock**, **Raw materials**, **Alerts**, **Purchase orders**, **Goods receipts**, **Purchase bills**, **Purchase returns** and **Supplier payments**; **Create plan** | "Buying six" is listed. (Apart from Staff and Roles, a module you do not tick is not available to the company) |
| 2 | Menu **Companies**, **New company**: Company name `Maple Pantry Foods`, GSTIN `24GGGGG6666G1ZQ`, Address line 1 `22 Sample Road`, City `Ahmedabad`, Pincode `380001`, Contact email `office@maple.example.test`, Contact phone `+91 79 4000 0000`; **Create company** | The company page, status "Trial". State "Gujarat" comes from the GSTIN |
| 3 | Tab **Company Admin**, **Create Admin**: Full name `Nina Demo`, Email `nina@maple.example.test`, Admin role **Company Admin – full**; **Create Admin** | Nina's details and **Reset credentials** |
| 4 | Tab **Subscription**, **Assign plan**: Plan `Buying six`, Billing cycle Monthly, Reason `First plan`; **Assign plan** | "Plan assigned." The history shows "Assigned" |
| 5 | **User menu**, **Sign out** | The sign-in page. The Super Admin is not needed any more |

## 4. Nina sets up the company, the items and the buyer (normal window; Ravi in the private window)

| # | Do | Expected |
|---|----|----------|
| 6 | In Mailpit open "Set your Kalagee password" for `nina@maple.example.test`, copy its link into the normal window, enter **New password** and **Confirm new password** (your choice), **Set password**; sign in as Nina | Dashboard of Maple Pantry Foods. The menu has the group **Purchasing** with Purchase orders, Goods receipts, Purchase bills, Purchase returns, Supplier payments and Payable ageing, and **Approvals** under Stock |
| 7 | Menu **Company**, tab **Alerts**: Approval value (₹) `5000`, Purchase order approval value (₹) `1000`; **Save alert settings** | "Alert settings saved." (A purchase order above ₹1,000 submitted by staff now needs the Company Admin) |
| 8 | Menu **Units**, **New unit**: Code `kg`, Name `Kilogram`, Decimals `3`; **Create unit** | `kg` is listed |
| 9 | Menu **Suppliers**, **Add supplier**: Name `Meghna Mills`, State `Gujarat`, Payment terms (days) `30`; **Create supplier** | "Supplier added." The supplier has two tabs, **Details** and **Ledger** |
| 10 | Menu **Raw materials**, **New raw material**: Code `RM-FLOUR`, Name `Test Flour`, Unit `Kilogram (kg)`, Default supplier `Meghna Mills`; **Create raw material** | "Raw material created." Listed with 0 on hand |
| 11 | **New raw material** again: Code `RM-SUGAR`, Name `Test Sugar`, Unit `Kilogram (kg)`, Default supplier `No supplier`; **Create raw material** | Listed |
| 12 | On the row of `Test Flour`: **Stock in**: Quantity (kg) `1`, Unit cost (₹) `50`; **Save stock in** | "Stock added. On hand: 1 kg." |
| 13 | On the same row **Stock**, then **Minimum stock**: Minimum (kg) `10`, Reorder quantity (kg) `100`; **Save minimum** | "Minimum stock saved." On hand "1 kg" with the badge "Below minimum" |
| 14 | Menu **Roles**, **Add role**: Name `Buyer`; tick **View** in the rows Alerts, Purchase orders, Suppliers, Raw materials, Tax and **Stock**, and also **Create** and **Edit** in the row Purchase orders; **Save role** | "Role saved." (This role may raise and edit purchase orders. It may not receive goods, see bills, payments or approvals) |
| 15 | Menu **Staff**, **Add staff**: Full name `Ravi Demo`, Email `ravi@maple.example.test`, role `Buyer`; **Add staff member** | Ravi is listed |
| 16 | In Mailpit open "Set your Kalagee password" for Ravi, copy its link into the **private window**, set a password, sign in as Ravi | Ravi's menu has **Alerts**, **Raw materials**, **Purchase orders**, **Suppliers** and **Tax**; no Approvals, no Goods receipts, no Purchase bills, no Settings group items other than Tax |

## 5. A. From the low-stock alert to an approved order

The alert job runs when `start.cmd` starts the API and then every 15 minutes. Steps 14 to 16 usually take long enough for it to have run.

| # | Do | Expected |
|---|----|----------|
| 17 | As Ravi (private window): menu **Alerts** | One open alert: item `Test Flour`, Alert "Low stock", Details "1 on hand, minimum 10", and a **Create PO** button. If the list is empty, wait a few minutes and reload; or run `.\stop.cmd` then `.\start.cmd` (the job runs at start) and sign in again |
| 18 | **Create PO** on that row | The draft order `PO/2627/00001` opens: status "Draft"; Supplier `Meghna Mills` (the item's default supplier, so no question is asked); Supply "Intra-state (CGST and SGST)"; one line `Test Flour`, Ordered `100 kg` (the reorder quantity), Rate `₹50.00` (the last price), subtotal and total `₹5,000.00`. Buttons **Submit**, **Edit**, **Cancel order**. (An item without a default supplier asks "Choose a supplier" first) |
| 19 | **Submit** | "Sent for approval; the Company Admin decides." Status "Waiting for approval", and "Waiting for the Company Admin to approve or reject it." Ravi has no **Approve**, **Reject**, **Submit** or **Edit** here |
| 20 | As Nina (normal window): menu **Approvals** (it shows a count of 1), tab **Purchase orders** | The table "Purchase orders to approve": `PO/2627/00001`, `Meghna Mills`, `₹5,000.00`, with **Approve** and **Reject**. (Mailpit may also hold a mail about the request) |
| 21 | **Approve** on that row, then **Approve** in the window "Approve this purchase order?" ("PO/2627/00001, Meghna Mills, total ₹5,000.00.") | "Approved: PO/2627/00001." The list says "No purchase order waits for your approval." |
| 22 | Menu **Purchase orders** | `PO/2627/00001` with status "Approved" and total `₹5,000.00`. Open it: the button **Receive goods** is there. (If Nina had submitted the order herself it would have been approved at once; only staff orders above the value wait) |

### Rejected and cancelled orders

| # | Do | Expected |
|---|----|----------|
| 23 | As Ravi: **Purchase orders**, **New purchase order**: Supplier `Meghna Mills`; Item `Test Sugar (RM-SUGAR)`, Quantity (kg) `11`, Rate (₹) `100`, GST rate `0 %`; **Save draft** | "Draft purchase order created." `PO/2627/00002`, total `₹1,100.00` (above ₹1,000) |
| 24 | **Submit** | Status "Waiting for approval" |
| 25 | As Nina: **Approvals**, tab **Purchase orders**, **Reject** on `PO/2627/00002`; Note `Price too high`; **Reject order** | "Purchase order rejected." The list is empty again |
| 26 | As Ravi: reload `PO/2627/00002` | Status "Draft" and the red text "Rejected: Price too high". **Submit**, **Edit** and **Cancel order** are offered (he could edit the price and send it again) |
| 27 | **Cancel order**, and **Cancel order** in the window "Cancel this purchase order?" | "Purchase order cancelled." Status "Cancelled"; in **Purchase orders** the filter Status **Cancelled** lists it. (An approved order that nothing was received on can be cancelled the same way) |

## 6. B. Receiving the goods (Nina, normal window)

| # | Do | Expected |
|---|----|----------|
| 28 | Menu **Purchase orders**, open `PO/2627/00001`, **Receive goods** | The page "Receive goods". The block `Test Flour` says "RM-FLOUR. Ordered 100, received 0, open 100 kg" |
| 29 | In **Scan or type code** type `XYZ` and press Enter | "No line for this code." |
| 30 | Type `RM-FLOUR` and press Enter (a barcode scanner does exactly this: it types the code and Enter) | The cursor moves into **Quantity (kg)** of the Test Flour block. Type `60` |
| 31 | **Challan number** `CH-1001`. Under **Add photos** choose `docs\demo\data\MS-2.1\delivery-photo.png` | A thumbnail under "Delivery photos" with **Remove**; the hint reads "1 of 10 added." Leave **Lot number** (it says "Automatic if empty") and **Expiry date** empty |
| 32 | **Receive goods** | "Goods received: GRN/2627/00001." The receipt page: Purchase order `PO/2627/00001`, Supplier `Meghna Mills`, Challan number `CH-1001`; line Test Flour, `60 kg`, Unit cost `₹50.00`, an automatic lot number, Billed `0`; the section "Photos" shows the picture; a **Create bill** button |
| 33 | Click the link `PO/2627/00001` | Status "Partly received". Test Flour: Ordered `100 kg`, Received `60`, Billed `0`, Open `40`. Under "Goods receipts": `GRN/2627/00001`. **Receive goods** is still offered |
| 34 | Menu **Raw materials**, **Stock** on Test Flour | On hand `61 kg` (1 + 60), the badge "Below minimum" is gone (the alert closes at the next job run). Under Lots: 60 kg at unit cost `₹50.00` and 1 kg at `₹50.00` |
| 35 | Back to `PO/2627/00001`, **Receive goods**, scan `RM-FLOUR` (Enter), type quantity `45`; **Receive goods** | Refused under the quantity: "Only 40 kg are open on this line." Nothing is received |
| 36 | Change the quantity to `40`; **Receive goods** | "Goods received: GRN/2627/00002." Click `PO/2627/00001`: status "Closed", Received `100`, Open `0`, and no **Receive goods** button. Menu **Goods receipts** lists `GRN/2627/00001` and `GRN/2627/00002` |

## 7. C. The purchase bill and the direct bill (Nina)

| # | Do | Expected |
|---|----|----------|
| 37 | Menu **Goods receipts**, open `GRN/2627/00001`, **Create bill** | The page "New purchase bill" with the note "Stock is added from the goods receipt; this bill records price and tax." Supplier `Meghna Mills`, Against goods receipt `GRN/2627/00001...`, one line "Line 1: Test Flour" with Quantity (kg) `60` and Rate (₹) `50` (the order's rate) |
| 38 | **Supplier bill number** `SM-1`; change the line's **Rate (₹)** to `55` (the supplier billed more than the order said); **GST rate** `5 %` | The estimate shows CGST and SGST of `82.50` each and "Bill total with round-off: ₹3,465.00" |
| 39 | **Save bill** | "Bill saved: PB/2627/00001." The bill page: Supplier bill number `SM-1`, Due date 30 days from today (the supplier's payment terms), Goods receipt `GRN/2627/00001`; Items after discount `₹3,300.00`, CGST `₹82.50`, SGST `₹82.50`, Total `₹3,465.00`, Paid `₹0.00`, Debit notes `₹0.00`, Outstanding `₹3,465.00` |
| 40 | Menu **Raw materials**, **Price history** on Test Flour; then **Stock** on Test Flour | Price history: Latest price `₹55.00`. Stock: On hand `101 kg` (the bill adds no stock, the receipts did); the 60 kg lot now has unit cost `₹55.00`, the 40 kg lot and the 1 kg lot `₹50.00` |
| 41 | Menu **Purchase orders**, `PO/2627/00001`; then **Goods receipts**, `GRN/2627/00001` and `GRN/2627/00002` | The order: Received `100`, **Billed `60`**, Open `0`. `GRN/2627/00001`: Billed `60` and no **Create bill** (all billed). `GRN/2627/00002`: Billed `0` and **Create bill** is still offered (40 kg not yet billed) |
| 42 | Menu **Purchase bills**, **New bill** (a direct bill, no receipt): Supplier `Meghna Mills`; the note reads "Each line creates a new lot or batch."; Supplier bill number `SM-1`; Item `Test Sugar (RM-SUGAR)`, Quantity (kg) `20`, Rate (₹) `100`, GST rate `0 %`; **Save bill** | Refused under Supplier bill number: "This supplier bill number is already entered for this supplier." No bill is saved |
| 43 | Change the number to `SM-2`. Under **Attach the supplier's bill** choose `docs\demo\data\MS-2.1\supplier-bill-SM-2.pdf` (the hint says "PNG, JPEG or WebP up to 2 MB, or PDF up to 5 MB.") | "Attached: supplier-bill-SM-2.pdf" |
| 44 | **Save bill** | "Bill saved: PB/2627/00002." Total `₹2,000.00` (no tax), Outstanding `₹2,000.00`. Section "Attachment" has **Download bill (PDF)** and **Replace the attached file**. Optional: **Replace the attached file** with `delivery-photo.png`: "File attached." and the picture is shown; replace it again with the PDF |
| 45 | Menu **Raw materials**, **Stock** on Test Sugar. Then **Purchase bills** | Test Sugar: On hand `20 kg` in one new lot (automatic number) at unit cost `₹100.00`. The list has two bills; the filter Payment **Open** shows both |

## 8. D. Payments (Nina)

| # | Do | Expected |
|---|----|----------|
| 46 | Menu **Supplier payments**, **Record payment**: Supplier `Meghna Mills`, Amount (₹) `1000`, Mode `UPI`, Reference `UPI-DEMO-1` | Under "Open bills": `PB/2627/00001` (SM-1) Outstanding `₹3,465.00` and `PB/2627/00002` (SM-2) `₹2,000.00`, each with an "Amount for ..." box; below: "Advance after saving: ₹1,000.00 (estimate)". The payment date is today |
| 47 | In the box "Amount for PB/2627/00001" type `4000`; **Save payment** | Refused under that box: "More than the bill still owes (₹3,465.00)." Nothing is saved |
| 48 | Change it to `1200`; **Save payment** | "The amounts add up to more than ₹1,000.00." Nothing is saved |
| 49 | Change it to `1000` | "Nothing left over" |
| 50 | **Save payment** | "Payment recorded: PAY/2627/00001." The payment: Amount `₹1,000.00`, Set against bills `₹1,000.00`, Advance `₹0.00`; table "Allocations": `PB/2627/00001`, `₹1,000.00` |
| 51 | Menu **Purchase bills**, `PB/2627/00001` | Paid `₹1,000.00`, Outstanding **`₹2,465.00`** (a part payment: 3,465 less 1,000) |
| 52 | Menu **Supplier payments**, **Record payment**: Supplier `Meghna Mills`, Amount (₹) `3000`, Mode `Bank`, Reference `NEFT-DEMO-2`. Leave every "Amount for ..." box empty (do not use **Allocate oldest first**) | "Advance after saving: ₹3,000.00 (estimate)" |
| 53 | **Save payment** | "Payment recorded: PAY/2627/00002." Advance `₹3,000.00`; "Nothing is set against a bill yet." The section "Settle bills from advance" says "Advance available: ₹3,000.00." |
| 54 | In that section type `2500` in "Amount for PB/2627/00002"; **Settle bills from advance** | Refused: "More than the bill still owes (₹2,000.00)." |
| 55 | Change it to `2000`; **Settle bills from advance** | "Bills settled from the advance." "Advance available: ₹1,000.00." The table "Allocations" lists `PB/2627/00002`, `₹2,000.00` |
| 56 | Menu **Purchase bills**; filter Payment **Paid**, then **Open** | **Paid**: `PB/2627/00002` (Outstanding `₹0.00`). **Open**: `PB/2627/00001`. Menu **Supplier payments** lists the two payments; `PAY/2627/00002` shows Advance `₹1,000.00` |

## 9. E. Returning goods to the supplier (Nina)

| # | Do | Expected |
|---|----|----------|
| 57 | Menu **Purchase bills**, `PB/2627/00001`, **Return goods** | The form "Return goods": `Test Flour`, "Lot or batch" with its number, "Billed 60 kg, returned 0" |
| 58 | **Quantity to return (kg)** `5`, **Reason** `Damaged in transit` | The estimate reads "taxable ₹275.00 + tax ₹13.75 = ₹288.75." (5 x 55, with 5 % tax taken back at the bill's own rate) |
| 59 | **Save debit note** | "Debit note saved: DN/2627/00001." The bill: Debit notes `₹288.75`, Outstanding **`₹2,176.25`** (3,465.00 - 1,000.00 - 288.75). The section "Debit notes" lists `DN/2627/00001`, today's date, `₹288.75` |
| 60 | Open `DN/2627/00001` (or menu **Purchase returns**) | Supplier `Meghna Mills`, Purchase bill `PB/2627/00001`, Reason; line Test Flour, Quantity `5`, taxable `₹275.00`, tax `₹13.75`; totals Taxable `₹275.00`, CGST and SGST together `₹13.75`, Total `₹288.75` |
| 61 | Menu **Raw materials**, **Stock** on Test Flour, tab **Ledger** | On hand **`96 kg`** (1 + 60 + 40 - 5). The newest movement is the return, `-5`, with Balance `96`; the 60 kg lot has fallen to 55 kg |
| 62 | Back on `PB/2627/00001`, **Return goods**, Quantity `56` | Under the quantity: "Only 55 kg can still be returned." (more than the bill still allows). **Cancel** |

## 10. F. Ledger, ageing and the bill PDF (Nina)

| # | Do | Expected |
|---|----|----------|
| 63 | Menu **Suppliers**, `Meghna Mills`, tab **Ledger** (From = 30 days ago, To = today) | **Opening balance `₹0.00`** (nothing before the range). Table "Supplier ledger" with 5 rows: Bill `PB/2627/00001` Credit `₹3,465.00`; Bill `PB/2627/00002` Credit `₹2,000.00`; Payment `PAY/2627/00001` Debit `₹1,000.00`; Payment `PAY/2627/00002` Debit `₹3,000.00`; Debit note `DN/2627/00001` Debit `₹288.75`. **Closing balance `₹1,176.25`**; the Balance of the last row is `₹1,176.25`. (Rows of one day follow the order they were saved. The note under the table says an amount owed to the supplier is positive.) Settling the advance adds no row |
| 64 | Menu **Payable ageing**, "As of" today | Row `Meghna Mills` and the table "Totals of all suppliers": Not due `₹2,176.25`, 1 to 30 days `₹0.00`, Unallocated credit `₹1,000.00`, **Net owed `₹1,176.25`** |
| 65 | Change "As of" to today plus 45 days (type the date) | Not due `₹0.00`; **1 to 30 days `₹2,176.25`** (the bill fell due after 30 days, so it is 15 days overdue); Unallocated credit `₹1,000.00`; Net owed `₹1,176.25`. Click `Meghna Mills`: the supplier page opens on the Ledger tab |
| 66 | Open `PB/2627/00001`, **Download PDF** | A file `PB-2627-00001.pdf`. It shows the number `PB/2627/00001`, the supplier, and the total `3465.00`. **Ask your CA to check this layout before the milestone is closed** |

## 11. Reconciliation: the books agree

Check these by hand from the screens above. They are the same numbers the automatic journey asserts.

| What | How to read it | Must be |
|------|----------------|---------|
| Test Flour on hand | Stock page: 1 + 60 + 40 - 5; the Ledger tab: Balance of the newest movement | `96 kg` |
| Test Sugar on hand | Stock page; the Ledger tab: one movement of `+20` | `20 kg` |
| Bills of Meghna Mills | `PB/2627/00001` `₹3,465.00` + `PB/2627/00002` `₹2,000.00` | `₹5,465.00` |
| Payments | `PAY/2627/00001` `₹1,000.00` + `PAY/2627/00002` `₹3,000.00` | `₹4,000.00` |
| Debit notes | `DN/2627/00001` | `₹288.75` |
| Supplier balance | 5,465.00 - 4,000.00 - 288.75 | **`₹1,176.25`** = Closing balance of the ledger = last row's Balance |
| Bill `PB/2627/00001` outstanding | 3,465.00 - 1,000.00 paid - 288.75 returned | `₹2,176.25` |
| Bill `PB/2627/00002` outstanding | 2,000.00 - 2,000.00 settled from the advance | `₹0.00` |
| Advance not yet set against a bill | 3,000.00 - 2,000.00 | `₹1,000.00` (Unallocated credit of the ageing) |
| Payable ageing, Net owed | outstanding of all bills 2,176.25 - unallocated credit 1,000.00 | `₹1,176.25` = supplier balance |

## 12. Extra: a return larger than the lot (changes stock, so it comes after the reconciliation)

| # | Do | Expected |
|---|----|----------|
| 67 | Menu **Raw materials**, **Stock** on Test Sugar, **Record wastage**: Reason `Wastage`, Quantity (kg) `15`, Lot `FEFO (recommended)`; **Save wastage** | "Wastage recorded." On hand `5 kg` (the Company Admin's own wastage is not held for approval) |
| 68 | Menu **Purchase bills**, `PB/2627/00002`, **Return goods**: Quantity to return (kg) `6`, Reason `Limit test`; **Save debit note** | Refused under the quantity: "Only 5 kg left in lot or batch" followed by the lot number. The bill says 20 kg could be returned, but the lot no longer holds them. Nothing is saved. **Cancel** |

## 13. G. Staff without the rights

| # | Do | Expected |
|---|----|----------|
| 69 | As Ravi (private window, reload): look at the menu, then type `http://localhost:5173/purchasing/receipts` in the address bar. Repeat with `/purchasing/bills`, `/purchasing/payments`, `/purchasing/returns`, `/purchasing/ageing` and `/approvals` | The menu has no Goods receipts, Purchase bills, Purchase returns, Supplier payments, Payable ageing or Approvals. Each address shows the page "No access": "You don't have access to this page." |
| 70 | As Ravi: **Purchase orders**, open `PO/2627/00001`; then **Suppliers**, `Meghna Mills` | The order shows no section "Goods receipts" and no **Receive goods**. The supplier has no **Ledger** tab (the ledger needs the right to see supplier payments) |
| 71 | As Nina: **Roles**, **Add role**: Name `Stock viewer`, in the row Stock tick **View** only; **Save role**. **Staff**, **Add staff**: Full name `Tara Demo`, Email `tara@maple.example.test`, role `Stock viewer`; **Add staff member**. Menu **Subscription** | "Staff 2 of 5" |
| 72 | In the private window sign Ravi out (**User menu**, **Sign out**). Open "Set your Kalagee password" for Tara from Mailpit in that window, set a password, sign in as Tara | The menu has the Stock entries (Stock on hand, Adjustments, Wastage, Expiry, Valuation) but no Purchasing group and no Alerts |
| 73 | Type `http://localhost:5173/purchasing/orders` in the address bar | The page "No access" |

## 14. H. Another company sees none of it

| # | Do | Expected |
|---|----|----------|
| 74 | In the private window sign Tara out, then sign in as `admin@demo-spice.example.test` (Kabir Demo, the second sample company; the password you set in `DevSeed__Password`) | Dashboard of Demo Spice House |
| 75 | Open **Purchase orders**, **Goods receipts**, **Purchase bills**, **Purchase returns**, **Supplier payments**, **Payable ageing** and **Suppliers** | "No purchase orders yet.", "No goods receipts yet. ...", "No purchase bills yet.", "No purchase returns yet. ...", "No supplier payments yet.", "Nothing is owed to any supplier on this date.", and no suppliers. None of `Meghna Mills`, `PO/2627/00001` (of Maple) or the Maple bills is there |
| 76 | In Nina's window copy the address of `PO/2627/00001` (it ends in a long id) and open it in the private window | "The purchase order could not be loaded." (the API answers "not found": a company cannot even tell that another company's record exists). Do the same with an address of a bill |

## 15. I. The ready-made sample data (Demo Grains Co)

Made by the seed tool of section 2 step 4 through the same services as the app. Sign in as `admin@demo-grains.example.test` (Anika Demo) in the private window (sign Kabir out first), with the password you set in `DevSeed__Password`. This company has never had a plan, so every module is available. Today's date is used for all documents.

| # | Do | Expected |
|---|----|----------|
| 77 | **Suppliers** and **Raw materials** | Suppliers `Sample Mills` (payment terms 30 days, Gujarat) and `Test Sugar Traders` (15 days, Maharashtra). Raw materials `Sample Flour` (`RM-FLOUR`) and `Sample Sugar` (`RM-SUGAR`), unit `kg` |
| 78 | **Purchase orders** | `PO/2627/00001`, `Sample Mills`, total `₹8,000.00` (200 kg at 40, no tax), status "Partly received": Ordered `200 kg`, Received `120`, Billed `120`, Open `80` |
| 79 | **Goods receipts** | `GRN/2627/00001`, 120 kg |
| 80 | **Purchase bills** | `PB/2627/00001` (supplier bill `SM-1001`, `Sample Mills`): 120 kg at 41 = `₹4,920.00`, Paid `₹2,000.00`, Debit notes `₹410.00`, Outstanding **`₹2,510.00`**. `PB/2627/00002` (`TST-77`, `Test Sugar Traders`): 50 kg at 45 = `₹2,250.00`, unpaid, Outstanding `₹2,250.00` |
| 81 | **Supplier payments** and **Purchase returns** | `PAY/2627/00001`, `Sample Mills`, `₹2,000.00`, Mode Bank, reference `DEMO-UTR-1`. `DN/2627/00001` for 10 kg, `₹410.00`, reason "Damaged bags" |
| 82 | **Raw materials**, **Stock** on each | `Sample Flour` `110 kg` (120 - 10), a lot at unit cost `₹41.00`; `Sample Sugar` `50 kg` at `₹45.00` |
| 83 | **Suppliers**, `Sample Mills`, tab **Ledger**; then `Test Sugar Traders` | Sample Mills: Closing balance **`₹2,510.00`** (4,920 - 2,000 - 410). Test Sugar Traders: `₹2,250.00` |
| 84 | **Payable ageing**, "As of" today | Not due: Sample Mills `₹2,510.00`, Test Sugar Traders `₹2,250.00`; Unallocated credit `₹0.00`; Totals, **Net owed `₹4,760.00`** (2,510 + 2,250) |
| 85 | Change "As of" to today plus 50 days | Sample Mills (due after 30 days, 20 days overdue) `₹2,510.00` under 1 to 30 days; Test Sugar Traders (due after 15 days, 35 days overdue) `₹2,250.00` under 31 to 60 days; Net owed still `₹4,760.00` |
| 86 | Sign in as `staff@demo-grains.example.test` (Ravi Demo, role "Store assistant": view staff and roles only) | No Purchasing group in the menu; `/purchasing/orders` shows "No access" |

## 16. If something fails

| Symptom | What to do |
|---------|------------|
| The API does not start, or `start.cmd` reports a migration error | The database holds the first `Ms21PurchaseBills` migration (id `20261214072001`) or an older build. Run `.\stop.cmd`, then `docker compose -f docker-compose.dev.yml down -v`, then `start.cmd` again. This deletes your local data |
| The sample-data tool stopped part-way (error text on screen) | A re-run skips a company that already has a purchase order, so a half-seeded Demo Grains Co stays half-seeded. Reset the demo database (`docker compose -f docker-compose.dev.yml down -v`, then `.\start.cmd`) and run the tool again. |
| Step 17: no alert | The job has not run yet. Wait for the next 15-minute run, or `.\stop.cmd` and `.\start.cmd` and sign in again. Check step 13 saved the minimum (10) and that on hand is below it (1) |
| Step 20: nothing under **Purchase orders** in Approvals | The order was submitted by Nina herself (approved at once) or its total is not above the Purchase order approval value of step 7 (₹1,000). Total must be above ₹1,000 and the submitter a staff member |
| Step 18: a window "Choose a supplier" | The default supplier of step 10 was not saved. Choose `Meghna Mills`, **Create draft** |
| A document number differs (`PO/2526/...`) | The middle part is the financial year of today's date; compare the rest |
| A "No access" page for a menu entry you expect | The plan of the company does not include that module (step 1) or the role lacks the right (steps 14, 71). The Staff and Roles modules are always on |
| The seed tool says "Nothing seeded." | It needs `DOTNET_ENVIRONMENT=Development`, a connection string to a database on this computer and `DevSeed__Password`; the password must pass the password rules |
| The seed tool stops with an error while creating the sample records | The demo company has data of its own with the same unit code `kg`, supplier or item codes; the tool then cannot continue. Send me the error text. (A company that already has a purchase order is left untouched: no sample records are added) |
| Numbers differ from the ones in this script | Stop at the first difference, note the step number and what you see, and send it |
| Mailpit shows no mail | Refresh it; mails can take a few seconds. Check that the `mailpit` container runs in Docker |

## 17. Not shown by this script

- Device and mobile checks (barcode scanning with a real scanner or a phone camera; no mobile app exists in this milestone). The code is typed with Enter, which is what a keyboard-style scanner sends.
- **The CA review of the layout of the bill PDF** (step 66), and of tax handling of the debit note (reversal at the bill's rate), is still open.
- Bank reconciliation, cheque clearing and payment gateways: out of scope. A payment is only a record with a mode and a reference.
- Sales, invoicing, stock transfers, production use of the raw materials: not part of this milestone.
- Online payment for suppliers, email to suppliers, and any purchase order PDF: not built.
- Inter-state purchases (IGST): the script uses a Gujarat supplier for a Gujarat company. `Test Sugar Traders` in the sample data is in Maharashtra, but its order lines carry no tax.
- The live run of the browser journey J-9 against the real API and a throwaway database (the mocked run passes; this script is the live check).
- Concurrency (two people receiving the same order at once) and very large numbers of lines: covered by automatic tests only.

## 18. Accept or report

If everything works, say that you accept MS-2.1. If not, send the step number and what you saw. When you are done, `.\stop.cmd` stops the apps. The data stays in your local database for the next time.

| Item | Result (pass / fail, date, note) |
|------|----------------------------------|
| Section 3, 4: plan, company, items, buyer (steps 1 to 16) | |
| Section 5, A: alert, order, waiting, approval, reject, cancel (steps 17 to 27) | |
| Section 6, B: receiving in two parts, photo, over-receipt refused (steps 28 to 36) | |
| Section 7, C: bill at a higher rate, lot cost and price history, duplicate refused, attachment, direct bill (steps 37 to 45) | |
| Section 8, D: part payment, advance, settle, allocation errors (steps 46 to 56) | |
| Section 9, E: return, debit note, tax reversed, balance reduced (steps 57 to 62) | |
| Section 10, F: ledger, ageing, bill PDF (steps 63 to 66) | |
| Section 11: reconciliation, all rows equal | |
| Section 12: return larger than the lot refused (steps 67, 68) | |
| Section 13, G: staff without rights (steps 69 to 73) | |
| Section 14, H: second company sees nothing (steps 74 to 76) | |
| Section 15, I: sample data numbers (steps 77 to 86) | |
| CA review of the bill PDF layout (step 66) | |
| Decision: MS-2.1 accepted / not accepted | |
| Signed (name, date) | |
