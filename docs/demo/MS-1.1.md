# Demo script: milestone MS-1.1 (Foundation and access)

About 15 minutes, on your own computer with your local database. All names, addresses and numbers below are made up. No email leaves your computer: every mail is caught by Mailpit.

You will show: the platform owner (Super Admin) creates a company; its Company Admin signs in, creates a staff role and a staff member; the staff member sees only what the role allows.

Text in `<angle brackets>` is for you to replace. Never write a real password into a file of this project.

## 1. Before you start (once)

1. Docker Desktop is running. The .NET 10 SDK, Node.js and Google Chrome are installed.
2. Open PowerShell in the project folder and tell the API who the Super Admin is. These two values are stored in "user secrets", outside the project folder:

   ```powershell
   dotnet user-secrets set "Seed:SuperAdmin:Email" "<your-super-admin-email>" --project src/Kalgee.Api
   dotnet user-secrets set "Seed:SuperAdmin:Password" "<a-password-you-choose>" --project src/Kalgee.Api
   ```

   The password has 8 to 128 characters and is not the email address. The account is created when the API starts. If an account with that email already exists, its password is **not** changed: use "Forgot your password?" on the sign-in page and open the mail in Mailpit.

## 2. Start

1. Double-click `start.cmd`. Wait until the browser opens http://localhost:5173.
2. Open a second tab with Mailpit: http://localhost:8025.

Expected: the sign-in page "Sign in". If the Super Admin cannot sign in, look for "Super Admin not seeded" in the API window.

Optional check, in PowerShell in the project folder, while the apps run:

```powershell
$env:SMOKE_EMAIL = '<your-super-admin-email>'
$env:SMOKE_PASSWORD = '<your-super-admin-password>'
.\smoke.cmd
```

Expected: "SMOKE PASS" and `1 passed`. Without the two variables the sign-in step fails and says what to set; `$env:SMOKE_SKIP_SIGNIN = '1'` leaves it out on purpose. If the sign-in fails, smoke does not try again for 15 minutes, so that it cannot lock the account.

## 3. The Super Admin creates a company

| # | Do | Expected |
|---|----|----------|
| 1 | In the app, enter the Super Admin email and password, click **Sign in** | Page "Dashboard". Top bar: "Platform administration". Menu: Dashboard, Companies, Company Admin roles, Profile |
| 2 | Menu **Companies**, then **New company** | The company form |
| 3 | Company name `Sunrise Foods`; GSTIN `24AAAAA0000A1Z5`; Address line 1 `12 Market Road`; City `Ahmedabad`; Pincode `380001`; Contact email `office@sunrise.example.test`; Contact phone `+91 79 4000 0000`. Click **Create company** | Refused under GSTIN: "The check character of the GSTIN is wrong. Check the number." |
| 4 | Change the GSTIN to `24AAAAA0000A1Z8` | PAN fills in as `AAAAA0000A`, State shows "Gujarat" |
| 5 | Click **Create company** | Page "Sunrise Foods" with the status "Trial" |
| 6 | Tab **Company Admin** | "This company has no Company Admin yet." |
| 7 | **Create Admin**; Full name `Kiran Patel`; Email `kiran@sunrise.example.test`; Admin role **Company Admin – full**; click **Create Admin** | Kiran Patel's details with the button **Reset credentials**. There is no way to add a second Admin |
| 8 | Top right **User menu**, then **Sign out** | Sign-in page |

Running the demo again on the same database: a GSTIN, a PAN and an email can be used once, even after a company is deleted. Use GSTIN `24BBBBB1111B1ZT` (second run) or `27CCCCC2222C1Z8` (third run), and other emails for Kiran and Meena.

## 4. The Company Admin creates a role and a staff member

| # | Do | Expected |
|---|----|----------|
| 9 | In Mailpit, open the mail "Set your Kalagee password" to `kiran@sunrise.example.test` and click its link | Page "Set your password" |
| 10 | Choose a password (8 characters or more) in **New password** and **Confirm new password**, click **Set password** | Sign-in page: "Password set. Please sign in." |
| 11 | Sign in as `kiran@sunrise.example.test` | Dashboard. Top bar: "Sunrise Foods". Menu: Dashboard, Staff, Roles, Profile (no Companies) |
| 12 | Menu **Roles**, then **Add role**; Name `Store assistant`; in the row "Staff" tick **View** only; click **Save role** | The list shows "Store assistant" |
| 13 | Menu **Staff**, then **Add staff**; Full name `Meena Iyer`; Email `meena@sunrise.example.test`; tick **Store assistant**; click **Add staff member** | Meena Iyer is listed as "Invitation sent" |
| 14 | **User menu**, **Sign out** | Sign-in page |

## 5. The staff member sees only what the role allows

| # | Do | Expected |
|---|----|----------|
| 15 | In Mailpit, open the mail to `meena@sunrise.example.test`, click the link, set a password | "Password set. Please sign in." |
| 16 | Sign in as `meena@sunrise.example.test` | Menu: **Dashboard, Staff, Profile** only |
| 17 | Menu **Staff** | The staff list, with no **Add staff**, **Edit** or **Deactivate** |
| 18 | Type `http://localhost:5173/roles` in the address bar and press Enter | "You don't have access to this page." |
| 19 | **User menu**, **Sign out** | Sign-in page |

## 6. More to show: history, login-as, suspend

| # | Do | Expected |
|---|----|----------|
| 20 | Sign in as Kiran; **Staff**; **Edit** next to Meena Iyer; change Full name to `Meena R Iyer`; **Save changes** | The list shows the new name |
| 21 | **Edit** again, click **History** | Who changed what and when, old and new value; nothing can be edited. Close with Esc, then sign out |
| 22 | Sign in as the Super Admin; **Companies**; **Sunrise Foods**; **Log in as this company**; Reason `Support call`; **Start login-as** | Dashboard with the banner "You are acting as Sunrise Foods (Super Admin). Every change is recorded." |
| 23 | **Staff**; **Edit** next to Meena R Iyer; change the name back to `Meena Iyer`; **Save changes**; **Edit** again; **History** | The newest entry names the Super Admin and shows "via login-as". Close with Esc |
| 24 | In the banner click **End** | Back on the "Sunrise Foods" company page |
| 25 | **Suspend**; Reason `Payment overdue`; **Suspend company**; then sign out | Status "Suspended" |
| 26 | Try to sign in as Kiran | "Your company's access is suspended." |
| 27 | Sign in as the Super Admin; **Companies**; **Sunrise Foods**; **Reactivate**; Reason `Payment received`; **Reactivate company** | The status returns to "Trial" (what it was before); the tab **Status history** lists both reasons |
| 28 | Sign out, sign in as Kiran | Dashboard of "Sunrise Foods" again |

## 7. Optional: ready-made demo companies

The tool `tools/DevSeed` adds two made-up companies, "Demo Grains Co" and "Demo Spice House", each with a Company Admin and one staff member (role "Store assistant": view staff and roles). It works only with a database on this computer, after `start.cmd` has run. In PowerShell in the project folder:

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ConnectionStrings__Default = 'Host=localhost;Port=5432;Database=kalgee_dev;Username=kalgee'
$env:PGPASSWORD = '<the PGPASSWORD value of the api app in run\run.json>'
$env:DevSeed__Password = '<one-password-for-all-demo-accounts>'
dotnet run --project tools/DevSeed
```

Expected: two "Created ..." lines with the sign-in emails (`admin@demo-grains.example.test`, `staff@demo-grains.example.test`, `admin@demo-spice.example.test`, `staff@demo-spice.example.test`). A second run says "The demo companies are already there." The company history tab of these two companies is empty, because the tool does not record who created them.

## 8. Finish

Double-click `stop.cmd`. The data stays in your local database for the next time.

## If something does not work

| Symptom | What to do |
|---------|------------|
| "Too many attempts. Try again in 15 minutes." | Five wrong passwords lock an account for 15 minutes. More than 10 sign-ins in one minute from one computer are also refused for a moment. Wait |
| No mail in Mailpit | Refresh Mailpit; the mail can take a few seconds. Check that Docker shows the `mailpit` container as running |
| A browser tab shows a crash page ("Aw, Snap!") | Reload it. Automated walks in Chrome and Edge saw this with the app and Mailpit open side by side, never with the app alone |
| The link in the mail says it is invalid or expired | An invite link works once, for 72 hours. Use "Forgot your password?" |
| `start.cmd` reports a database migration error, or the database holds companies inserted by hand during early development | The database has to be created again. **This deletes all its data**, so only do it if you do not need it: `docker compose -f docker-compose.dev.yml down -v`, then `start.cmd` |
