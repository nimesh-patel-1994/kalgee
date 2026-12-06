# Demo script: milestone MS-1.3 (Company setup, masters, tax and imports)

About 35 minutes, on your own computer with your local database. All names and numbers below are made up. No email leaves your computer: every mail is caught by Mailpit.

You will show: a company is set up from zero. The Super Admin creates it and gives it a plan; its Company Admin fills in the settings, switches WhatsApp on, imports units, categories, brands and suppliers from files, exports the suppliers, sets the default tax and changes it; a staff user is kept out of Master Configuration.

Text in `<angle brackets>` is for you to replace. Never write a real password or key into a file of this project.

The same journey runs automatically (`tests/Kalgee.IntegrationTests/Journeys/CompanySetupJourneyTests.cs`). It also checks one thing that no screen shows yet: a sale from the company's state 24 (Gujarat) to a buyer in state 27 (Maharashtra) is taxed as IGST.

## 1. Before you start (once)

1. Docker Desktop is running. The Super Admin user secrets are set (see [MS-1.1.md](MS-1.1.md), section 1).
2. If the apps are still running from before, stop them, so that the new code and the new database changes are used:

   ```powershell
   .\stop.cmd
   ```

3. **Database.** `start.cmd` applies the new database changes (migrations named `Ms13...`) by itself. But if your local database ran an **earlier** version of `Ms13CatalogueAndTax` or `Ms13ImportExport` (you started the app while this milestone was still being built), recreate it. This deletes your local data. Run it after `.\stop.cmd`:

   ```powershell
   docker compose -f docker-compose.dev.yml down -v
   ```

4. **Master key** (`Secrets:MasterKey`, needed to save the bank account number and the WhatsApp key). If you set it for the MS-1.2 demo, skip this step: running it again replaces the key, and saved values can no longer be read. Otherwise run once in the project folder:

   ```powershell
   $b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); dotnet user-secrets set "Secrets:MasterKey" ([Convert]::ToBase64String($b)) --project src/Kalgee.Api
   ```

5. The files you will import are in the project folder under `docs\demo\data\MS-1.3\`: `units.csv`, `categories.csv`, `brands.csv`, `suppliers.csv`. Upload them as they are. Do not open and save them in Excel first: Excel can change phone numbers and codes.

## 2. Start

1. Double-click `start.cmd`. Wait until the browser opens http://localhost:5173.
2. Open Mailpit in a second tab: http://localhost:8025.
3. One browser holds only one sign-in. Use the normal window for the Super Admin and a **private (incognito) window** for the Company Admin. Open links from Mailpit in the window of the person they are for (copy the link).

Running the demo again on the same database: a GSTIN, a PAN, an email and a plan name can be used once. Use the company name `Lotus Kitchen Supplies 2` (also in step 5), GSTIN `24EEEEE4444E1ZK`, other email addresses and the plan name `Setup five 2` (and pick that plan in step 5).

## 3. The Super Admin creates the company (normal window)

| # | Do | Expected |
|---|----|----------|
| 1 | Sign in as the Super Admin. Menu **Plans**, **New plan**: Plan name `Setup five`; under Monthly: Price (INR) `999`, Staff limit `5`, and under Modules tick **Staff**, **Roles**, **Categories**, **Brands**, **Units**, **Suppliers** and **Tax**; **Create plan** | "Setup five" is listed. (Apart from Staff and Roles, which are always on, a module you do not tick is not available to the company) |
| 2 | Menu **Companies**, **New company**: Company name `Lotus Kitchen Supplies`, GSTIN `24DDDDD3333D1ZZ`, Address line 1 `18 Sample Street`, City `Ahmedabad`, Pincode `380001`, Contact email `office@lotus.example.test`, Contact phone `+91 79 4000 0000`; **Create company** | The company page, status "Trial". PAN and state "Gujarat" come from the GSTIN |
| 3 | Tab **Company Admin**, **Create Admin**: Full name `Meera Demo`, Email `meera@lotus.example.test`, Admin role **Company Admin – full**; **Create Admin** | Meera's details and **Reset credentials** |
| 4 | Menu **Global categories**. If `Food` is not listed: **New category**, Name `Food`, Compliance profile **Food (FSSAI)**; **Create category** | `Food` is listed |
| 5 | Menu **Companies**, open `Lotus Kitchen Supplies`, tab **Subscription**, **Assign plan**: Plan `Setup five`, Billing cycle Monthly, Reason `First plan`; **Assign plan** | "Plan assigned." The history shows "Assigned" |

## 4. The Company Admin sets up the company (private window)

| # | Do | Expected |
|---|----|----------|
| 6 | In Mailpit open "Set your Kalagee password" for `meera@lotus.example.test`, copy its link into the private window, enter **New password** and **Confirm new password** (your choice), **Set password**; then sign in as Meera | Dashboard of Lotus Kitchen Supplies. The menu has **Masters** (Categories, Brands, Units, Suppliers) and **Settings** (Company, Master Configuration, Subscription, Tax) |
| 7 | Menu **Company**, tab **Profile**: change Address line 2 to `Near Test Tower`; **Save profile** | "Profile saved." GSTIN, PAN, state and currency are shown as text and cannot be changed |
| 8 | Tab **Bank**: Bank name `Sample Bank`, Branch `Test Branch`, IFSC `ABCD0123456`, Account holder `Lotus Kitchen Supplies`, Account number `000555566667`; **Save bank details** | "Bank details saved." |
| 9 | Reload the page (F5) | Tab **Bank** shows Account number "Saved, ends in 6667" with **Replace**; the full number is nowhere |
| 10 | Tab **Invoices**: Invoice prefix `LKS`; **Save invoice settings** | "Invoice settings saved." Next number preview starts with `LKS/` and ends with `/00001` |
| 11 | Tab **Alerts**: Alert 1 `60`, Alert 2 `30`, Alert 3 `7`, Approval value (₹) `7500`; **Save alert settings** | "Alert settings saved." |
| 12 | Tab **Stock rules** | "First expiry, first out (FEFO)" and "No negative stock" are "Always on" and cannot be changed |
| 13 | Same tab: Raw material cost basis **Latest price**; **Save price basis** | "Price basis saved." |

## 5. WhatsApp and the subscription (Meera)

| # | Do | Expected |
|---|----|----------|
| 14 | Menu **Master Configuration**, row **WhatsApp**, **Configure**: Provider `Sample Provider`, Phone number ID `100200`, leave API key empty; **Save** | "WhatsApp saved." The row shows "Inactive" and "Switched off" |
| 15 | Turn the **WhatsApp** switch on | "WhatsApp switched on. It stays inactive: Keys needed." The row shows "Inactive" and "Keys needed" |
| 16 | **Configure** again: in **API key** type a made-up value of your own (at least 8 characters, no spaces, not a real key); **Save** | "WhatsApp saved." The row shows "Active" |
| 17 | **Configure** again | API key shows only "Saved, ends in ..." with the last 4 characters of what you typed, and **Replace**. Close the panel |
| 18 | Menu **Subscription** | Under "Your plan": Plan "Setup five", "Staff 0 of 5" and a renewal date |

## 6. Units from a file, with one wrong row (Meera)

| # | Do | Expected |
|---|----|----------|
| 19 | Menu **Units**, **Import**. Under "2. Upload" choose `docs\demo\data\MS-1.3\units.csv`; **Upload and check** | "7 rows: 6 valid, 1 invalid". Row 8 (the `crate` row) is "Invalid": "convertsTo: No saved unit and no valid row of the file has this code." |
| 20 | **Fix** on row 8. In the field **convertsTo** replace `pices` with `pcs`; leave everything else; **Save row** | "Row 8 is valid." |
| 21 | **Re-validate** | "7 rows: 7 valid, 0 invalid" |
| 22 | **Confirm import** | A window: "Import 7 valid rows; 0 invalid rows are skipped." |
| 23 | **Import** | "Import completed. 7 created, 0 updated, 0 unchanged, 0 skipped." |
| 24 | Try to confirm again: reload the page (F5) and look at **Confirm import** | The button is greyed out. **Back to units** lists exactly 7 units, each once |
| 25 | Under **Check a conversion**: Quantity `2`, From unit **Box (box)**, To unit **Pieces (pcs)**; **Convert** | "2 box = 24 pcs" |

## 7. Categories, brands and suppliers (Meera)

| # | Do | Expected |
|---|----|----------|
| 26 | Menu **Categories** | `Food` has the badge "Global" and no **Edit** or **Delete** |
| 27 | **New category**: Name `Dry Fruit Mixes`, Parent category **Food (global)**; **Create category** | The compliance profile "Food (FSSAI)" is filled in by itself. "Category created."; the new category is under `Food` and can be edited |
| 28 | **Import**, choose `categories.csv`; **Upload and check**; **Confirm import**; **Import** | "5 rows: 5 valid, 0 invalid", then "5 created". `Festive Sweets` and `Savoury Snacks` are under `Food`; `Pouches` and `Gift Boxes` under `Packing Supplies` |
| 29 | Menu **Brands**, **Import**, choose `brands.csv`; **Upload and check**; **Confirm import**; **Import** | "4 rows: 4 valid, 0 invalid", then "4 created". The four brands are listed |
| 30 | Menu **Suppliers**, **Import**, choose `suppliers.csv`; **Upload and check**; **Confirm import**; **Import** | "6 rows: 6 valid, 0 invalid", then "6 created". Six suppliers are listed; `Demo Old Vendor` is inactive |
| 31 | On **Suppliers**, with the search empty: **Export**, **CSV** | A file `suppliers-<date>.csv` is downloaded with a heading line and all 6 suppliers |

## 8. Default tax (Meera)

| # | Do | Expected |
|---|----|----------|
| 32 | Menu **Tax**, tab **Defaults**: Default rate **GST 12%**; **Save tax defaults** | CGST (%) 6, SGST (%) 6, IGST (%) 12. "Tax defaults saved." |
| 33 | Menu **Dashboard**, then **Tax** again | Default rate is still GST 12% (6 / 6 / 12) |
| 34 | Default rate **GST 18%**; **Save tax defaults** | A window "Change the default tax rate?" with Old rate "12% (CGST 6 + SGST 6)" and New rate "18% (CGST 9 + SGST 9)" |
| 35 | **Change rate** | CGST 9, SGST 9, IGST 18. "Default rate changed. Products that followed it: 0." (there are no products yet) |
| 36 | Tab **Rate history** | Newest row: date and time, Changed by `Meera Demo`, Old rate "12% (CGST 6 + SGST 6)", New rate "18% (CGST 9 + SGST 9)", Scope "Company default", Products affected 0. Below it the first save, with Old rate "Not set" |

## 9. A staff user is kept out

| # | Do | Expected |
|---|----|----------|
| 37 | As Meera: menu **Roles**, **Add role**: Name `Catalogue viewer`, in the row Categories tick **View** only; **Save role** | "Role saved." |
| 38 | Menu **Staff**, **Add staff**: Full name `Ravi Demo`, Email `ravi@lotus.example.test`, role `Catalogue viewer`; **Add staff member** | Ravi is listed |
| 39 | Menu **Subscription** | "Staff 1 of 5" |
| 40 | **User menu**, **Sign out**. In Mailpit open "Set your Kalagee password" for `ravi@lotus.example.test`, open its link in the private window, set a password and sign in as Ravi | The menu shows **Categories** but no **Settings** group with Company or Master Configuration |
| 41 | Type `http://localhost:5173/settings/master-configuration` in the address bar | The page "No access": "You don't have access to this page." |

## 10. Accept or report

If everything works, say that you accept MS-1.3. If not, send the step number and what you saw. When you are done, `.\stop.cmd` stops the apps.
