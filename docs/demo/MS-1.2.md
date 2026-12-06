# Demo script: milestone MS-1.2 (Subscriptions and platform administration)

About 40 minutes, on your own computer with your local database. All names and numbers below are made up. No email leaves your computer: every mail is caught by Mailpit.

You will show: the Super Admin makes a plan and gives it to a company, issues and collects an invoice; the plan limit blocks; the subscription goes through reminder, grace and suspension and comes back on payment; then the platform screens.

Text in `<angle brackets>` is for you to replace. Never write a real password or key into a file of this project.

## 1. Before you start (once)

1. Docker Desktop is running. The Super Admin user secrets are set (see [MS-1.1.md](MS-1.1.md), section 1).
2. **Database.** If your local database ran this code before it was finished, recreate it: an earlier version of one migration (`Offboarding`) changed afterwards. This deletes your local data:

   ```powershell
   .\stop.cmd
   ```
   ```powershell
   docker compose -f docker-compose.dev.yml down -v
   ```

3. **Master key** (needed to save provider keys). Run once in the project folder and keep it: saved keys can only be read with the same key. If you have already set it, skip this step: running it again replaces the key.

   ```powershell
   $b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); dotnet user-secrets set "Secrets:MasterKey" ([Convert]::ToBase64String($b)) --project src/Kalgee.Api
   ```

## 2. Start

1. Double-click `start.cmd`. Wait until the browser opens http://localhost:5173.
2. Open Mailpit in a second tab: http://localhost:8025.
3. One browser holds only one sign-in. Use the normal window for the Super Admin and a **private (incognito) window** for Asha, so both stay signed in. Open Asha's links from Mailpit in the private window (copy the link).

## 3. Plan, company and subscription

| # | Do (as Super Admin) | Expected |
|---|----|----------|
| 1 | **Plans**, **New plan**; name `Five staff`; under Monthly: Price `999`, Grace days `3`, Staff limit `5`, tick **Staff** and **Roles**; **Create plan** | "Five staff" is listed |
| 2 | **Companies**, **New company**: `Green Leaf Traders`, GSTIN `24BBBBB1111B1ZT`, Address `12 Market Road`, City `Ahmedabad`, Pincode `380001`, Contact email `office@greenleaf.example.test`, phone `+91 79 4000 0000`; **Create company** | The company page, status "Trial" |
| 3 | Tab **Company Admin**, **Create Admin**: `Asha Shah`, `asha@greenleaf.example.test`, role **Company Admin – full** | **Reset credentials** appears |
| 4 | Tab **Subscription**, **Assign plan**: plan `Five staff`, reason `First plan` | History shows "Assigned" |

## 4. Invoice and manual payment

| # | Do | Expected |
|---|----|----------|
| 5 | **Billing**, tab **Billing settings**: Legal name `Example Platform Services`, GSTIN `24AAAAA0000A1Z8`, Address `1 Sample Street, Ahmedabad 380001`, SAC code `998314`, GST rate `18`, Invoice number prefix `KLG`; **Save billing settings** | "Billing settings saved." (made-up values; real ones come from your CA) |
| 6 | Tab **Invoices**, **Issue invoice**: company `Green Leaf Traders`, period start = the subscription's start date (today) | A numbered invoice, `KLG...`, is listed as due |
| 7 | Download its PDF | Legal name, GSTIN, SAC, tax split and total are correct. **Ask your CA to check this layout** |
| 8 | **Record payment for** that invoice: method **Bank transfer**, reference `NEFT demo 1`; **Record payment** | Status "Paid" |
| 9 | **User menu**, **Sign out** | Sign-in page |

## 5. The plan limit

| # | Do | Expected |
|---|----|----------|
| 10 | In Mailpit open "Set your Kalagee password" for Asha, set a password, sign in | Dashboard of Green Leaf Traders |
| 11 | **Roles**, **Add role** `Store assistant` with **Staff: View**; **Save role** | Listed |
| 12 | **Staff**, **Add staff** five times (`Staff 1` to `Staff 5`, emails `staff1@greenleaf.example.test` ...), role `Store assistant` | All five added |
| 13 | Add a sixth | Refused: "5 in use, the plan allows 5. Upgrade the plan..." |
| 14 | **Subscription** in the menu | The company's invoice, "Paid", with PDF download. **Pay now** appears only on a due invoice (from step 15 on); without Razorpay keys, clicking it says "Online payment is not set up yet..." and the button goes away |

## 6. Reminder, grace, suspension, reactivation

The computer's clock cannot be moved, so move this demo company's dates instead. **Local demo database only.** Keep Asha's browser tab open.

Paste this once in PowerShell, in the project folder. It defines the helper `Move-Demo` (if you changed `POSTGRES_USER` or `POSTGRES_DB` in `.env`, change them here too):

```powershell
function Move-Demo([int]$Days) {
  $company = "(select id from companies where name = 'Green Leaf Traders')"
  $today = "(now() at time zone 'Asia/Kolkata')::date"
  $shift = "(select end_date - ($today + ($Days)) from subscriptions where company_id = $company)"
  @"
begin;
update subscription_invoices set period_start = period_start - $shift, period_end = period_end - $shift where company_id = $company;
update subscriptions set start_date = start_date - $shift, end_date = end_date - $shift where company_id = $company;
commit;
"@ | docker compose -f docker-compose.dev.yml exec -T postgres psql -U kalgee -d kalgee_dev -v ON_ERROR_STOP=1
}
```

The daily jobs run when the API starts, so after every move run `.\stop.cmd` and then `.\start.cmd`.

| # | Do | Expected after the restart |
|---|----|----------|
| 15 | `Move-Demo 3`, restart | Asha's bell shows "Your subscription ends in 3 days"; Mailpit has the reminder; a renewal invoice is due (Super Admin, **Billing**) |
| 16 | `Move-Demo -1`, restart; refresh Asha's tab | Banner: the subscription has expired, renew now. Sign-in still works (grace) |
| 17 | `Move-Demo -4`, restart; refresh Asha's tab | Sign-in page. Signing in says "Your company's access is suspended." |
| 18 | As Super Admin: **Billing**, tab **Invoices**, **Record payment for** the due invoice | Invoice "Paid"; company page, tab **Subscription**: status "Active" and a later end date |
| 19 | Sign in as Asha | Works; no expiry banner |

## 7. Platform screens (as Super Admin)

| # | Do | Expected |
|---|----|----------|
| 20 | **Platform dashboard** | Company counts, revenue by plan (your paid invoices), signups, subscriptions ending soon. Under **Reports**, the three reports (revenue, churn, plan distribution) follow the **From** and **To** dates |
| 21 | **Announcements**, **New announcement**: type **Maintenance**, title `Planned maintenance`, any message, keep the prefilled start; **Create announcement** | State "Running" |
| 22 | In Asha's private window, sign in (or reload) | The notice is on top. It stays after a page reload until **Dismiss**; then it is gone |
| 23 | As Super Admin, **Global categories**, **New category** `Packaged snacks`, compliance profile **Food (FSSAI)**; **Create category**. Add a second one, `Chips`, with parent `Packaged snacks` and a profile (required). Then **Delete** `Packaged snacks` and confirm **Delete category** | The profile's fields are shown in the window when you choose it; both are listed; deleting the parent is refused: "Delete or move its sub-categories first." |
| 24 | **Settings**, tab **Online payments**: type a made-up key ID `demo-key-1234567`; **Save Online payments settings** | The field is replaced by "Saved, ends in 4567" and a **Replace** button; the value is never shown again |
| 25 | **Activity log**; choose company `Green Leaf Traders` | Your actions with time and person; companies and admin roles appear by **name**. Ids of invoices, subscriptions and plans still show as ids (not part of this milestone) |
| 26 | Company page of `Green Leaf Traders`, **Log in as this company**, reason `Demo check`, **Start login-as**. Open **Staff**, `Staff 1`, **History**; then **Roles**, `Store assistant`, **History**. When done, **End** in the top banner | Company and role appear by name, not as ids; "Unknown" only where nothing exists to name. (The company page itself has no History button) |
| 27 | Create a second company `Closing Co`: GSTIN `27CCCCC2222C1Z8`, Address `8 Mill Lane`, City `Pune`, Pincode `411001`, Contact email `office@closing.example.test`, phone `+91 20 4000 0000`. On its page **Offboard**: type the name and a reason, **Start offboarding** | Company "Suspended"; log in as, edit, delete and offboard are hidden and **Reactivate** is greyed out. **Offboarding** lists it as "Requested" |
| 28 | `.\stop.cmd`, `.\start.cmd`; **Offboarding** | "Export ready"; **Download** gives a zip of CSV files with no passwords or keys; a deletion date is shown and nothing is deleted yet |
| 29 | **Cancel request**, then confirm **Cancel offboarding** | "Cancelled"; the company stays suspended and can be reactivated from its page |

Deletion after the retention date is covered by automated tests only (it needs the date to pass).

## 8. Online payment with Razorpay (BE-M-001, only you can do this)

Not tested by automation: no real Razorpay account was used.

1. In **Settings**, tab **Online payments**, save your Razorpay **test** key ID, key secret and a webhook secret you choose.
2. Start a public tunnel to the API, and in the Razorpay test dashboard add a webhook to `<tunnel-address>/v1/webhooks/razorpay` with the same secret and the events `payment.captured`, `order.paid`, `payment.failed`.
3. Issue an invoice, sign in as the Company Admin, **Subscription**, **Pay now**, pay with a Razorpay test method.
4. Expected: "Waiting for confirmation", then Paid, and the subscription end date moves.
5. If the Checkout window does not open, check the browser console for a blocked frame: the list of allowed addresses for the checkout is an assumption (see the test report).

## 9. Accept or report

If everything works, say that you accept MS-1.2. If not, send the step number and what you saw.
