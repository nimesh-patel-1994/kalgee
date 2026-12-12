# Demo script: Phase 1 (from company creation to alerts)

This is the demo of work batch WB-1.4.4 and of the whole of Phase 1 (gate G-P). The steps build on each other, so run them in order.

About 60 minutes, on your own computer with your local database. All names and numbers below are made up. No email leaves your computer: every mail is caught by Mailpit.

You will show: the Super Admin creates a company and gives it a plan; its Company Admin sets it up; products are created and imported; stock comes in, is adjusted with an approval, is valued, raises alerts and gets barcode labels; a staff user sees only what the role allows.

Text in `<angle brackets>` is for you to replace. Never write a real password or key into a file of this project.

The products and stock part also runs automatically (`tests/Kalgee.IntegrationTests/Journeys/ProductsAndStockJourneyTests.cs`). The earlier scripts go deeper into their own parts: [MS-1.1.md](MS-1.1.md) (sign-in, roles, login-as, suspend), [MS-1.2.md](MS-1.2.md) (billing, invoices, renewal, offboarding), [MS-1.3.md](MS-1.3.md) (settings, masters, tax, imports).

## 1. Before you start (once)

1. Docker Desktop is running. The Super Admin user secrets are set (see [MS-1.1.md](MS-1.1.md), section 1) and `Secrets:MasterKey` if you want to save keys (see [MS-1.3.md](MS-1.3.md), section 1).
2. If the apps are still running, stop them with `.\stop.cmd`.
3. Recommended: start on an empty database, so that names, the GSTIN and the numbers below are free. This deletes your local data:

   ```powershell
   docker compose -f docker-compose.dev.yml down -v
   ```

4. The file you import is `docs\demo\data\PH-1\products.csv`. Upload it as it is; do not open and save it in Excel first.
5. Have a small picture (PNG, JPEG or WebP, under 2 MB) of your own for the product image.

## 2. Start

1. Double-click `start.cmd` and wait until the browser opens http://localhost:5173.
2. Open Mailpit in a second tab: http://localhost:8025.
3. Use the normal window for the Super Admin and a private (incognito) window for the company users. Copy links from Mailpit into the window of the person they are for.

## 3. The Super Admin creates the company (normal window)

| # | Do | Expected |
|---|----|----------|
| 1 | Sign in as the Super Admin. **Plans**, **New plan**: Plan name `Phase one`; under Monthly: Price (INR) `999`, Staff limit `5`, Product limit `100`; under Modules tick **Staff**, **Roles**, **Audit trail**, **Categories**, **Brands**, **Units**, **Suppliers**, **Tax**, **Products**, **Stock**, **Raw materials**, **Packing items**, **Labels**, **Alerts**; **Create plan** | "Phase one" is listed |
| 2 | **Companies**, **New company**: Company name `Blue Lantern Foods`, GSTIN `24FFFFF5555F1Z5`, Address line 1 `5 Sample Lane`, City `Ahmedabad`, Pincode `380001`, Contact email `office@bluelantern.example.test`, Contact phone `+91 79 4000 0000`; **Create company** | The company page, status "Trial" |
| 3 | Tab **Company Admin**, **Create Admin**: Full name `Nisha Demo`, Email `nisha@bluelantern.example.test`, Admin role **Company Admin – full**; **Create Admin** | Nisha's details |
| 4 | Tab **Subscription**, **Assign plan**: Plan `Phase one`, Billing cycle Monthly, Reason `First plan`; **Assign plan** | "Plan assigned." |

## 4. The Company Admin sets up the company (private window)

| # | Do | Expected |
|---|----|----------|
| 5 | In Mailpit open "Set your Kalagee password" for Nisha, set a password, sign in | Dashboard of Blue Lantern Foods |
| 6 | **Company**, tab **Alerts**: keep the alert days (30, 15, 7), Approval value (₹) `1000`; **Save alert settings** | "Alert settings saved." |
| 7 | **Tax**, tab **Defaults**: Default rate **GST 12%**; **Save tax defaults** | CGST 6, SGST 6, IGST 12. "Tax defaults saved." |
| 8 | **Units**, **New unit** twice: code `pcs`, name `Pieces`, Decimals `0`; code `kg`, name `Kilograms`, Decimals `3` | Both are listed |
| 9 | **Categories**, **New category** twice: `Snacks` with compliance profile **Food (FSSAI)**; `General` with **Other** | Both are listed |

## 5. Products (Nisha)

| # | Do | Expected |
|---|----|----------|
| 10 | **Products**, **New product**: Name `Sample Butter Biscuit 200 g`, SKU `BIS-001`, Barcode `2000000000015`, Category `Snacks`, Unit `pcs`, MRP `100`, Selling price `105`, HSN `123`; leave the food fields empty; **Create product** | Refused: the food fields are required, the selling price is above the MRP, the HSN code is wrong |
| 11 | Fill the food fields with any made-up text, Selling price `95`, HSN `2106`; **Create product** | The product is saved |
| 12 | On the product, **Add images**, choose your picture and save | The picture is shown |
| 13 | **Products**, **Import**, choose `products.csv`; **Upload and check** | "2 rows: 1 valid, 1 invalid". The row of the steel tin is invalid: the HSN code is required |
| 14 | **Fix** that row: hsnCode `7310`; **Save row**; **Re-validate**; **Confirm import**; **Import** | "2 rows: 2 valid, 0 invalid", then "2 created". Three products are listed |
| 15 | **Tax**, tab **Defaults**: Default rate **GST 18%**; **Save tax defaults**; **Change rate** | "Default rate changed. Products that followed it: 2." |
| 16 | Open `Sample Butter Biscuit 200 g`, then `Steel Storage Tin 1 L` | The biscuit is at 9 + 9 (18%); the tin keeps its own 5% |

## 6. Stock with batches and an approval (Nisha and a staff user)

| # | Do | Expected |
|---|----|----------|
| 17 | **Stock on hand**, finished goods, open the biscuit, **Opening stock**: batch `B-10`, quantity `40`, unit cost `50`, expiry date 10 days from today; add a second line `B-20`, quantity `40`, unit cost `50`, expiry 20 days from today; save | "Opening stock" posted. On hand 80, two batches, `B-10` first |
| 18 | **Roles**, **Add role** `Stock keeper`: Stock **View** and **Edit**. **Staff**, **Add staff** `Ravi Demo`, `ravi@bluelantern.example.test`, role `Stock keeper`. Set Ravi's password from Mailpit (use a second private window or sign out and in) | Ravi can sign in |
| 19 | As Ravi: **Stock on hand**, the biscuit, **Adjust**: Direction **Reduce**, quantity `30`, reason `Damaged in store`; save | "Stock used" shows batch `B-10` (first to expire first). The adjustment is sent for approval (value ₹1,500 is above ₹1,000); on hand stays 80 |
| 20 | As Nisha: **Approvals**, **Approve** the request | On hand 50: `B-10` has 10, `B-20` has 40. The ledger of the item shows the adjustment of -30 |

## 7. Raw material and labels (Nisha)

| # | Do | Expected |
|---|----|----------|
| 21 | **Raw materials**, **New raw material**: Code `RM-FLOUR`, Name `Sample Flour`, Unit `kg` | Listed with 0 on hand |
| 22 | **Stock in** on it: quantity `10`, unit cost `50`. Again: quantity `30`, unit cost `60` | On hand 40. Price history: Latest price ₹60, Average price (by quantity) ₹57.50 |
| 23 | **Labels**, **New label**: Name `Front label`, Product the biscuit, Size `200 g`, Language `English`, Unit `pcs`. **Stock in** `100` at `1` | Label stock 100 |
| 24 | Open the label's stock, **Record wastage**: reason **Misprint**, quantity `20`; save | Label stock 80; **Wastage** lists the 20 misprinted labels |

## 8. Alerts, value and barcode labels (Nisha)

| # | Do | Expected |
|---|----|----------|
| 25 | **Stock on hand**, the biscuit, **Minimum stock**: Minimum `100`, Reorder quantity `100`; save | The item is below its minimum |
| 26 | `.\stop.cmd`, then `.\start.cmd` (the daily jobs run at start and every 15 minutes); sign in again and open **Alerts** | One low-stock alert for the biscuit; an expiry alert for `B-10` (15 days) and one for `B-20` (30 days). The bell has a "Stock alerts" notice (one a day: if the job already ran today after step 17, the notice was sent then) |
| 27 | **Valuation** | At cost ₹4,880 (biscuits 2,500, flour 2,300, labels 80); at selling price ₹4,750 (50 biscuits at ₹95; raw material and labels have no selling price) |
| 28 | **Products**, the biscuit, **Print labels**: 10 labels, layout A4 sheet; **Print** | A PDF `labels-<date>.pdf` with 10 labels: name, barcode, `2000000000015` and the MRP. Print it at 100% ("actual size") and, if you have a scanner or a phone, scan one code. Label stock is unchanged |

## 9. Access and usage

| # | Do | Expected |
|---|----|----------|
| 29 | As Nisha: **Roles**, **Add role** `Product viewer`: Products **View** only. **Staff**, **Add staff** `Tara Demo`, `tara@bluelantern.example.test`, that role; set her password and sign in as Tara | **Products** lists 3 products, with no **New product**, **Import**, edit or delete. Opening a product shows it read-only, with **Print labels** |
| 30 | As the Super Admin: **Companies**, `Blue Lantern Foods`, tab **Usage** | Products 3 |

## 10. Open decisions for you

1. Done: **Adjustments** now lists wastage requests too, with a Type column.
2. Alerts raised later on the same day are not notified again (as the specification says). Change it?
3. Re-size of the batches not started yet (measured: 11.1 points per batch). Not applied; it is decided at the Phase 2 re-plan.
4. Label layouts (A4 with 24 labels, 50 x 25 mm roll) are a first guess. Name your label printer and paper.
5. Decisions taken for you that you have not confirmed yet are listed under "Decisions taken for the developer" in `docs/HANDOFF.md` (tax defaults for the Company Admin only, side-menu headings in capitals, a units import that changes a conversion needs the delete right, one import worker without a per-company cap, and others).
6. Still with you: the CA's check of the invoice layout and the seeded GST rates, the manual checks in the test reports, commit and push.
7. Done: a role with Products view only opens a product read-only.
8. The daily clean-up removes files nothing uses after 24 hours, also replaced photos and logos; older history entries then lose the file name. Accept it?
9. Security: the old development sign-in key stays in git history and `run/run.json` holds the local database password. Accept both as development-only values (SEC-001)?

## 11. Accept or report

If everything works, say that you accept Phase 1 (gate G-P). If not, send the step number and what you saw. When you are done, `.\stop.cmd` stops the apps.
