# UI Scope of Work — ERPKalagee

> What the frontend builder must deliver. Stack comes from `SystemDesign.md` header.
> Owned by the `ui-scope` skill.
> Header `frontend`: `react` for `apps/admin` (role admin) and `apps/storefront` (role storefront). **PH-1 touches only `apps/admin`**; the storefront section starts in PH-4 (UI-first, WB-4.2.1, OQ-1 in SystemDesign). Profile: `stack-react`. Decisions: SD-108 (shadcn/ui on Tailwind with design tokens, Hallmark lint), SD-109 (TanStack Query, React Hook Form + Zod, React Router, TanStack Table).
> MS-1.1 items are complete; MS-1.2 items are complete (G2 approved 2026-11-29); MS-1.3 and MS-1.4 items are one line each (`@WB-` tag), detailed at that milestone's G2. Every item lists the operationIds it uses from `api-contract.yaml`; no other calls are allowed.
> Default states for every screen item unless stated: **loading** (skeleton rows/fields, no layout shift), **empty** (plain sentence + primary action if permitted), **error** (problem `title`/`detail` in an inline alert with Retry; field errors from `errors`), **success** (toast for writes, data otherwise), **permission denied** (403 page for routes; controls hidden when the action is missing).

## App: admin (`apps/admin`)

## 1. Scope items

### MS-1.1 Foundation and access (full detail)

- UI-001 [IMPLEMENTED 2026-11-15 14:05] @PH-1 @WB-1.1.1 App scaffold, design system tokens and the responsive app shell
  - App: admin
  - Implements: REQ-NFR-004, REQ-NFR-011, TS-001, DES-001, DES-002, DES-003, DES-010, DES-012, DES-020, DES-021, DES-040
  - Uses API: getHealth (dev banner only)
  - Deliverables: Vite + React + TypeScript strict; Tailwind with tokens as CSS custom properties (`--color-primary-50..900`, `--color-on-primary`, neutrals, `--color-success/warning/danger`, `--font-body`, `--space-1..8`, `--radius-1..3`, type scale 12/14/16/20/24/32) mapped into the Tailwind theme; shadcn/ui components copied into `src/shared/ui` (button, input, select, checkbox, dialog, alert-dialog, dropdown-menu, sheet, table, tabs, toast/sonner, badge, skeleton, tooltip, form); `apps/admin/DESIGN.md` (tokens, the derived palette with WCAG AA contrast table to copy into `design-brief.md` §2, component rules); shell: top bar (wordmark "Kalgee", company name, bell placeholder, user menu), side menu (collapsible; becomes a sheet below 768 px), content area with page header and breadcrumb; empty dashboard page; 404 page.
  - States to handle: loading (route-level suspense skeleton), error (route error boundary with Retry), success.
  - Done when: AC REQ-NFR-004 #1 (Hallmark lint of the shell: no Floor finding) and Playwright smoke "shell loads" pass; shell usable at 375, 768 and 1280 px (UI-T-001, UI-T-002).
- UI-002 [IMPLEMENTED 2026-11-15 12:30] @PH-1 @WB-1.1.1 Generated API client, query client and problem-details handling
  - App: admin
  - Implements: REQ-NFR-009, TS-001
  - Uses API: all operations through the client generated from `docs/api-contract.yaml` (`openapi-typescript` types + `openapi-fetch`) into `src/api/` (never hand-edited)
  - Deliverables: one `QueryClient` (staleTime 30 s, retry only on network errors and 409 `stock-busy`/`refresh-race`), query-key factories per feature, `useXxxQuery`/`useXxxMutation` hooks per feature wrapping the client; `toProblem()` mapping problem+json to `{ code, title, detail, fieldErrors }`; `applyFieldErrors(form, problem)` for React Hook Form; `Idempotency-Key` generated once per form submission (kept across retries of the same submit); paging helpers binding TanStack Table to `page`/`pageSize` (max 100) and `sort`.
  - States to handle: n/a (infrastructure); errors surfaced as defined above.
  - Done when: UI-T-003 passes; `npm run lint` forbids `fetch` outside `src/api`.
- UI-003 [IMPLEMENTED 2026-11-28 19:49] @PH-1 @WB-1.1.2 Auth session layer and protected routes
  - App: admin
  - Implements: REQ-002, REQ-003, TS-002
  - Uses API: login, refreshToken, logout, getMe, getMyPermissions
  - Deliverables: `AuthProvider` holding the access token **in memory only**; middleware on the API client adds `Authorization`; on 401 `unauthenticated` it runs **one** shared (single-flight) `refreshToken` call with header `X-Requested-With: kalgee-admin` and retries the original request once; on refresh failure clears the query cache and goes to `/login?reason=expired`; on app start a silent refresh restores the session from the cookie; `ProtectedRoute` (signed in) and `SuperAdminRoute`/`CompanyRoute` (role kind) wrappers; logout clears cache and memory.
  - States to handle: loading (full-page spinner during the silent refresh), error (refresh failed → login with message), success.
  - Done when: UI-T-004 passes; no token in `localStorage`, `sessionStorage` or URLs (checked by test).
- UI-004 [IMPLEMENTED 2026-11-28 19:49] @PH-1 @WB-1.1.2 Login screen
  - App: admin
  - Implements: REQ-002, REQ-NFR-002, TS-002, DES-001, DES-010, DES-020
  - Uses API: login
  - Fields: "Email or mobile number", "Password" (show/hide toggle); sends `clientType: web`, `device: { name: <browser on OS>, platform: web }`. Zod: identifier required (email or 10-digit mobile with optional +91), password required.
  - States to handle: loading (button busy, fields disabled), error (401 → "The email/mobile number or password is wrong." without saying which; 429 `login-locked` → "Too many attempts. Try again in N minutes." from `Retry-After`; 403 `account-inactive` → "Your account is not active. Contact your administrator."; 403 `company-suspended` → "Your company's access is suspended."), success (redirect to the requested page or dashboard), empty n/a, permission n/a; `?reason=expired` shows "You were signed out after inactivity."
  - Done when: AC WB-1.1.2 #1 (mobile sign-in reaches the dashboard) and #2 (lockout message) pass in UI-T-005 and journey J-2.
- UI-005 [IMPLEMENTED 2026-11-28 19:49] @PH-1 @WB-1.1.2 Forgot password, reset password and set-password (invite) screens
  - App: admin
  - Implements: REQ-002, REQ-001, REQ-005, TS-002
  - Uses API: forgotPassword, resetPassword
  - Behaviour: forgot always shows "If an account exists for this email or mobile, we sent a link." Reset/set-password reads `token` from the URL, then removes it from the address bar (`history.replaceState`); new password + confirm (Zod: 8–128, equal); success → login with "Password set. Please sign in."
  - States to handle: loading, error (400 `invalid-reset-token` → "This link is invalid or has expired." with a link to request a new one; 429), success.
  - Done when: AC REQ-002 #2 passes in journey J-2 (link from Mailpit, old password refused); UI-T-006 passes.
- UI-006 [IMPLEMENTED 2026-11-28 19:49] @PH-1 @WB-1.1.2 Change password
  - App: admin
  - Implements: REQ-002, TS-002
  - Uses API: changePassword
  - States to handle: loading, error (422 `invalid-current-password` → field error on "Current password"), success (toast "Password changed. Other devices were signed out.").
  - Done when: UI-T-007 passes.
- UI-007 [IMPLEMENTED 2026-11-28 19:49] @PH-1 @WB-1.1.2 Active sessions page
  - App: admin
  - Implements: REQ-003, TS-002
  - Uses API: listSessions, revokeSession, logoutAll
  - Behaviour: table of device name, platform, signed in, last activity, "This device" badge; "Log out" per row (not on the current row), "Log out from all devices" with confirmation; after logout-all the user is on the login page.
  - States to handle: loading, empty (only the current session: "No other devices are signed in."), error, success, permission n/a.
  - Done when: AC WB-1.1.2 #3 (log out from all devices) passes in UI-T-008 and J-2.
- UI-008 [IMPLEMENTED 2026-11-28 19:49] @PH-1 @WB-1.1.2 Inactivity timer
  - App: admin
  - Implements: REQ-003, TS-002
  - Uses API: logout
  - Behaviour: timeout from `idleTimeoutMinutes` of the token response (default 30); activity = pointer, key, scroll, focus, shared across tabs with `BroadcastChannel`; at timeout calls `logout`, clears cache and memory and shows the login page with "You were signed out after inactivity." (server enforces it too, TS-002).
  - States to handle: success only (no visible state until timeout).
  - Done when: AC WB-1.1.2 #4 (30 min without activity → next click signs out) passes in UI-T-009.
- UI-009 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Permission-filtered menu, route guards, `usePermission` and the 403 page
  - App: admin
  - Implements: REQ-001, TS-003
  - Uses API: getMyPermissions, getMe
  - Behaviour: menu items declared once with `{ module, action: 'view' }` (or role kind for Company-Admin-only and Super Admin areas) and shown only when permitted; `usePermission(module, action)` hides create/edit/delete/export controls; routes check the same rule and render the 403 page ("You don't have access to this page."). UX only: the API enforces (SEC-UI-003).
  - States to handle: loading (menu skeleton), error (menu shows only Dashboard + Profile and an alert), success, permission denied (403 page).
  - Done when: AC WB-1.1.3 #1 (view-only role: create/edit/delete hidden; proven on Staff in MS-1.1, Products in WB-1.4.4) passes in UI-T-010 and J-3.
- UI-010 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Staff roles list and role form with permission matrix
  - App: admin
  - Implements: REQ-001, TS-003, DES-040
  - Uses API: listRoles, getRole, createRole, updateRole, deleteRole, listModules, getMyPermissions
  - Behaviour: list (name, description, users, actions); form with name, description and a matrix (rows = modules, columns = view/create/edit/delete/export; cells not supported by a module are absent; cells the Company Admin does not hold are disabled with tooltip "You can't grant a permission you don't have"; "view" auto-ticked when another action of the row is ticked); delete with confirmation (409 `role-in-use` → "Remove this role from N staff first."); 422 `permission-not-grantable` → matrix highlights the refused cells.
  - States to handle: loading, empty ("No roles yet. Create the first role."), error, success, permission denied.
  - Done when: AC WB-1.1.3 #2 (export cannot be granted) passes in UI-T-011 and J-3.
- UI-011 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Staff list and staff form
  - App: admin
  - Implements: REQ-001, TS-003
  - Uses API: listStaff, getStaff, createStaff, updateStaff, deactivateStaff, activateStaff, listRoles, uploadFile
  - Behaviour: list with search, status filter (invited/active/inactive), role filter, server paging and sort; form: full name, email, mobile, roles (multi-select), photo; status badge; Deactivate/Activate with confirmation dialog; invited users show "Invitation sent".
  - States to handle: loading, empty ("No staff yet." + "Add staff" if `staff:create`), error (409 `email-taken`/`mobile-taken` → field errors; 422 `plan-limit-reached` from WB-1.2.2 handled by UI-023), success, permission denied.
  - Done when: AC REQ-001 #3 (deactivated user cannot sign in) passes in J-3; UI-T-012 passes.
- UI-012 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Profile page
  - App: admin
  - Implements: REQ-001, TS-003
  - Uses API: getMe, updateMe, uploadFile, getFile
  - Behaviour: photo (upload ≤ 2 MB PNG/JPEG/WebP, preview), full name editable; email and mobile shown read-only with "Ask your administrator to change these."; links to Change password (UI-006) and Active sessions (UI-007).
  - States to handle: loading, error (413 → "The file is larger than 2 MB."; 415 → "Use a PNG, JPEG or WebP image."), success.
  - Done when: UI-T-013 passes.
- UI-013 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Record history drawer (audit trail viewer)
  - App: admin
  - Implements: REQ-004, REQ-NFR-005, TS-004
  - Uses API: listAuditLog
  - Behaviour: "History" button on staff, role and (Super Admin) company detail opens a side sheet listing entries newest first: time, user (with "via login-as" badge), action, and per changed field old → new; masked values show "hidden"; read-only, no edit control anywhere.
  - States to handle: loading, empty ("No changes recorded yet."), error, success, permission denied (button hidden without `audit:view`).
  - Done when: AC REQ-NFR-005 (no edit control) and AC WB-1.1.3 #3 (who, when, old and new) visible in UI-T-014.
- UI-014 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Super Admin: Company Admin roles
  - App: admin
  - Implements: REQ-001, TS-003
  - Uses API: listAdminRoles, getAdminRole, createAdminRole, updateAdminRole, deleteAdminRole, listModules
  - Behaviour: same list/matrix components as UI-010 (shared `PermissionMatrix`), no ceiling (Super Admin holds all); system role read-only; 409 `role-in-use`/`system-role` messages.
  - States to handle: default set.
  - Done when: UI-T-015 passes.
- UI-015 [IMPLEMENTED 2026-11-29 03:12] @PH-1 @WB-1.1.4 Super Admin: company list with filters
  - App: admin
  - Implements: REQ-005, TS-005
  - Uses API: listCompanies
  - Behaviour: TanStack Table with server paging; columns name, GSTIN, state, status badge (Trial, Active, Expired, Suspended), Company Admin, created; search (name/GSTIN), status filter, "Show deleted" toggle; row → detail; "New company" button.
  - States to handle: loading, empty ("No companies yet. Create the first company."), empty-with-filters ("No company matches these filters." + Clear filters), error, success, permission denied.
  - Done when: UI-T-016 passes.
- UI-016 [IMPLEMENTED 2026-11-29 03:12] @PH-1 @WB-1.1.4 Super Admin: company form (create and edit, GSTIN/PAN correction)
  - App: admin
  - Implements: REQ-005, REQ-006, REQ-085, TS-005
  - Uses API: createCompany, updateCompany, getCompany, listGstStates, uploadFile
  - Behaviour: name, logo, GSTIN (upper-cased as typed; Zod: format + checksum + state code, same algorithm as the server, shared test vectors), PAN (must match GSTIN chars 3–12; pre-filled from the GSTIN), state shown read-only from the GSTIN, address, contact email and phone, currency (INR), timezone (Asia/Kolkata), financial-year start (April), initial status (Trial/Active, create only); edit mode shows a warning on GSTIN/PAN fields "Corrections are recorded in the audit trail."
  - States to handle: loading, error (field error on invalid GSTIN, nothing submitted; 409 `gstin-taken`/`pan-taken` → field errors "Another company already uses this GSTIN/PAN."; 409 `conflict-version` → "This company was changed by someone else. Reload."), success (to detail).
  - Done when: AC WB-1.1.4 #1 and #2 pass in UI-T-017 and J-4.
- UI-017 [IMPLEMENTED 2026-11-29 03:12] @PH-1 @WB-1.1.4 Super Admin: company detail (status actions, history, Company Admin, usage)
  - App: admin
  - Implements: REQ-005, REQ-007, TS-005, TS-006
  - Uses API: getCompany, changeCompanyStatus, listCompanyStatusHistory, deleteCompany, getCompanyAdmin, createCompanyAdmin, updateCompanyAdmin, resetCompanyAdminCredentials, listAdminRoles, getCompanyUsage, listAuditLog (via UI-013 while impersonating only)
  - Behaviour: header with status badge and actions Suspend / Reactivate (dialog with required reason), Delete (typed confirmation of the company name); tabs Profile, Company Admin (create form when none: name, email, mobile, admin role; when present: details, Edit, "Reset credentials" with confirmation "The current password stops working at once."; no second-Admin action exists), Status history (paged), Usage (users, products, orders this month, storage).
  - States to handle: loading, empty (no Admin yet: "This company has no Company Admin yet." + Create), error (409 `company-admin-exists`, 422 `invalid-status-transition` as alerts), success, permission denied.
  - Done when: AC REQ-005 #1, #2, #3 visible in UI-T-018 and J-4.
- UI-018 [IMPLEMENTED 2026-11-29 03:12] @PH-1 @WB-1.1.4 'Login as' a company and the impersonation banner
  - App: admin
  - Implements: REQ-007, TS-006
  - Uses API: startImpersonation, endImpersonation, getMe, getMyPermissions
  - Behaviour: "Log in as this company" on the detail page (reason required) → the app switches its API client to the impersonation token (kept in memory, separate from the Super Admin session) and navigates to the company dashboard; a non-dismissible banner on every page: "You are acting as <company> (Super Admin). Every change is recorded. [End]"; End or token expiry returns to the company detail with the Super Admin session.
  - States to handle: loading, error (403/404 alerts), success.
  - Done when: AC WB-1.1.4 #4 (audit names the Super Admin and the company) checked through UI-013 in J-4; UI-T-019 passes.
- UI-019 [IMPLEMENTED 2026-11-29 08:50] @PH-1 @WB-1.1.5 MS-1.1 integration: milestone journey, Hallmark audit and accessibility pass of all MS-1.1 screens
  - App: admin
  - Implements: REQ-NFR-004, REQ-001 to REQ-007, TS-007
  - Uses API: as UI-001 to UI-018
  - Done when: J-5 passes; Hallmark audit has no Floor finding; axe checks of every MS-1.1 route have no serious or critical violation (UI-T-020); demo script `docs/demo/MS-1.1.md` steps work.

### MS-1.2 Subscriptions and platform administration (full detail, G2 approved 2026-11-29)
Every item: App admin; states loading, empty, error, success and permission denied unless stated. Mocked browser tests carry the tag `@WB-1.2.x`; each batch's "Done when" runs that tag.

- UI-020 [IMPLEMENTED 2026-11-29 17:52] @PH-1 @WB-1.2.1 Super Admin plan list and plan form
  - Implements: REQ-008, TS-008
  - Uses API: listPlans, createPlan, getPlan, updatePlan, archivePlan
  - Behaviour: list with type filter and "show archived"; form with type and up to three cycles (price, trial days, grace days, limits, API limit, eCommerce, modules); empty limit shows "Unlimited"; eCommerce disabled for the Inventory type; archive asks for confirmation.
  - Done when: UI-T-021 passes.
- UI-021 [IMPLEMENTED 2026-11-29 17:52] @PH-1 @WB-1.2.1 Company subscription panel on company detail
  - Implements: REQ-009, TS-008
  - Uses API: getCompanySubscription, applySubscriptionAction, listSubscriptionEvents, listPlans
  - Behaviour: current plan, status badge, dates, grace and limits; only the actions valid for the status, each with a dialog and required reason; history list; "No plan" state with Assign.
  - Done when: UI-T-022 passes.
- UI-022 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.2 Notification bell, list and preferences
  - Implements: REQ-123, TS-009
  - Uses API: listNotifications, getUnreadNotificationCount, markNotificationRead, markAllNotificationsRead, getNotificationPreferences, updateNotificationPreferences
  - Behaviour: bell with unread count (refreshed every 60 s and on focus); panel with newest first, mark one or all read, link to the target; email switches on the profile; hidden during login-as and for the Super Admin.
  - Done when: UI-T-023 passes.
- UI-023 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.2 Plan-limit messages, module gating of the menu and expiry banner
  - Implements: REQ-010, REQ-009, TS-009
  - Uses API: getMyPermissions, createStaff, activateStaff, getCompanyUsage
  - Behaviour: 422 `plan-limit-reached` shows used, maximum and the upgrade hint; menu follows permissions (already intersected with modules); company in `expired` shows a renewal banner; 429 shows "Too many requests" with the wait time; Super Admin usage card shows maximums.
  - Done when: UI-T-024 passes.
- UI-024 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.2 Super Admin billing: billing settings, invoices, manual payment, history, PDF
  - Implements: REQ-011, TS-010
  - Uses API: getPlatformSettings, updatePlatformSettings, listSubscriptionInvoices, issueSubscriptionInvoice, getSubscriptionInvoice, downloadSubscriptionInvoicePdf, recordManualPayment, listCompanyPayments
  - Behaviour: billing settings form (billing section only in this batch) with "complete these first" when missing; invoice list with company and status filters; issue dialog; payment dialog pre-filled with the amount due; paid badge; payment history on company detail.
  - Done when: UI-T-025 and UI-T-058 pass.
- UI-025 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Company Admin invoices and "Pay now"
  - Implements: REQ-011, TS-022
  - Uses API: listMySubscriptionInvoices, downloadMySubscriptionInvoicePdf, createSubscriptionRazorpayOrder
  - Behaviour: page `/settings/subscription` (Company Admin) with invoices and download; "Pay now" loads Razorpay Checkout only on click; success shows "Waiting for confirmation" and refetches until paid or 60 s; closed or failed checkout allows retry; button hidden when online payment is not configured (422).
  - Done when: UI-T-026 and UI-T-059 pass.
- UI-026 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Platform dashboard and reports
  - Implements: REQ-013, TS-011
  - Uses API: getPlatformDashboard, getPlatformReport
  - Behaviour: count tiles, revenue by plan, signups, expiring-soon list linking to companies; three reports with a date range, as tables.
  - Done when: UI-T-027 passes.
- UI-027 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Announcement management and display until dismissed
  - Implements: REQ-014, TS-011
  - Uses API: listAnnouncements, createAnnouncement, updateAnnouncement, listActiveAnnouncements, dismissAnnouncement
  - Behaviour: Super Admin list and form with start and end; company users see banners (maintenance first) with Dismiss; text rendered as text.
  - Done when: UI-T-028 passes.
- UI-028 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Global categories with compliance profile
  - Implements: REQ-015, TS-011
  - Uses API: listGlobalCategories, createGlobalCategory, updateGlobalCategory, deleteGlobalCategory, listComplianceProfiles
  - Behaviour: two-level list; form with parent and profile; profile fields shown read-only; delete refused message.
  - Done when: UI-T-029 passes.
- UI-029 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Platform settings with write-only secrets
  - Implements: REQ-016, TS-011
  - Uses API: getPlatformSettings, updatePlatformSettings
  - Behaviour: one tab per section; secret fields empty with "Saved, ends in 1234" and Replace; secret values cleared from form state after saving.
  - Done when: UI-T-030 passes.
- UI-030 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Super Admin activity log
  - Implements: REQ-004, REQ-007, TS-011
  - Uses API: listPlatformAuditLog, listCompanies
  - Behaviour: filters company, actor and date range; same entry rendering as the History panel.
  - Done when: UI-T-031 passes.
- UI-031 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Company offboarding
  - Implements: REQ-017, TS-011
  - Uses API: startOffboarding, listOffboardingRequests, downloadOffboardingExport, cancelOffboarding
  - Behaviour: start dialog needs the typed company name and reason; list with status and deletion date; download when exported; cancel with confirmation until deleted.
  - Done when: UI-T-032 passes.
- UI-032 [IMPLEMENTED 2026-11-30 09:39] @PH-1 @WB-1.2.4 MS-1.2 integration: journey J-6, Hallmark and axe pass of the new screens
  - Implements: REQ-008 to REQ-017, TS-020
  - Uses API: those above
  - Done when: UI-T-033 passes, axe has no serious or critical finding and Hallmark no Floor finding.
- UI-057 [IMPLEMENTED 2026-11-30 09:39] @PH-1 @WB-1.2.4 History panel shows names for referenced ids (rest of BUG-004)
  - Implements: REQ-004, REQ-NFR-005, TS-023
  - Uses API: listAuditLog, listPlatformAuditLog
  - Behaviour: label in place of the id; "Unknown" when there is none.
  - Done when: UI-T-060 passes.

### WB-1.3.0 Slate theme and required fields (before the MS-1.3 screens)
- UI-060 [IMPLEMENTED 2026-12-05 15:58] @PH-1 @WB-1.3.0 Slate tokens for light and dark, token contrast check for both themes — REQ-148, TS-024, DES-010, DES-012
  - Done when: UI-T-061 passes.
- UI-061 [IMPLEMENTED 2026-12-05 15:58] @PH-1 @WB-1.3.0 Theme switch (Light / Dark / System) in the top bar and on the sign-in pages; shell, side menu and shared components restyled; features moved off raw palette steps; `DESIGN.md` updated with the rule of DES-014 — REQ-148, TS-024
  - Done when: UI-T-062 and UI-T-063 pass.
- UI-062 [IMPLEMENTED 2026-12-05 16:05] @PH-1 @WB-1.3.0 Required marks and highlight on every existing form — REQ-149, TS-024, DES-013
  - Done when: UI-T-064 and UI-T-065 pass.
- UI-063 [IMPLEMENTED 2026-12-05 15:58] @PH-1 @WB-1.3.0 Both-theme check: existing unit and browser suites green, axe on the main screens in light and dark at 375 and 1280 px — REQ-148, REQ-149
  - Done when: UI-T-066 passes.

### MS-1.3 Company setup and master data (item level)
- UI-033 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.1 Company settings tabs (profile, bank, invoice template and numbering, alerts and notifications, stock rules read-only, RMC basis) — REQ-059, TS-012; getCompanyProfile, updateCompanyProfile, getCompanySettings, updateCompanySettings, uploadFile
- UI-034 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.1 Master Configuration table (toggle, active state, key fields masked to last 4, "keys needed" message; Company Admin only) — REQ-060, REQ-NFR-008, TS-012; getMasterConfiguration, updateMasterConfigurationFeature
- UI-035 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.1 Company subscription page (plan, usage vs limits, renewal date, invoices) — REQ-059, TS-012; getMySubscription, listMySubscriptionInvoices
- UI-036 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.2 Categories (own editable, global read-only badge, compliance profile) — REQ-020, TS-013; listCategories, createCategory, updateCategory, deleteCategory, listComplianceProfiles
- UI-037 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.2 Brands — REQ-020, TS-013; listBrands, createBrand, updateBrand, deleteBrand
- UI-038 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.1 Units and conversions (with a conversion check) — REQ-020, TS-013; listUnits, createUnit, updateUnit, listUnitConversions, createUnitConversion, convertUnits
- UI-039 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.2 Suppliers (GSTIN check, state derived, payment terms) — REQ-020, REQ-085, TS-013; listSuppliers, createSupplier, getSupplier, updateSupplier
- UI-040 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.2 Tax settings page — REQ-021, REQ-062, TS-014; listTaxSystems, listTaxRates, listHsnCodes, getCompanyTaxDefaults, updateCompanyTaxDefaults

- UI-041 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.3 Import wizard (template, upload, preview grid with row errors, fix, re-validate, confirm) — REQ-022, TS-015; downloadImportTemplate, uploadImport, getImportJob, listImportRows, fixImportRow, revalidateImport, confirmImport
- UI-042 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.3 Export buttons on master lists (xlsx/csv, needs `export`) — REQ-022, TS-015; exportEntity
- UI-058 [NEW 2026-11-29 14:40] @PH-1 @WB-1.3.3 Default change dialog with 'apply to selected' and tax rate change history — REQ-062, TS-014; applyTaxDefaultToProducts, listTaxRateChanges
- UI-043 [NEW 2026-11-14 11:00] @PH-1 @WB-1.3.4 MS-1.3 integration: journey J-7, Hallmark and axe pass — REQ-059, REQ-060, REQ-020 to REQ-022, REQ-062, TS-020

### MS-1.4 Products and the stock engine (item level)
- UI-044 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.1 Product list (search, category filter, visible-on-website badge) — REQ-023, TS-016; listProducts
- UI-045 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.1 Product form with prices (selling ≤ MRP), tax pre-filled from default, HSN, dynamic compliance section by category profile, images — REQ-023, REQ-083, REQ-084, REQ-126, TS-016; createProduct, getProduct, updateProduct, deleteProduct, setProductImages, uploadFile, listCategories, listUnits, listHsnCodes, getCompanyTaxDefaults, listComplianceProfiles
- UI-059 [NEW 2026-11-29 14:40] @PH-1 @WB-1.4.1 Product import through the wizard — REQ-084, TS-019; uploadImport (products)
- UI-046 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.2 Opening stock entry (lots for RM/packing/labels, batches for finished goods) — REQ-024, REQ-032, TS-017; postOpeningStock, listStockItems
- UI-047 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.2 Adjustment form (add/reduce, reason required, FEFO preview or chosen batch, "needs approval" notice) — REQ-026, REQ-025, REQ-033, TS-017; createStockAdjustment, previewStockAllocation, getStockItem, listStockAdjustments
- UI-048 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.2 Approval inbox (Company Admin) — REQ-026, TS-017; listApprovals, approveRequest, rejectRequest
- UI-049 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.2 Stock on hand by item and batch/lot, and the movement ledger — REQ-024, REQ-032, REQ-033, TS-017; listStockItems, getStockItem, listStockMovements
- UI-050 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.3 Raw materials master with stock view, stock-in and price history — REQ-031, TS-018; listRawMaterials, createRawMaterial, updateRawMaterial, getRawMaterialPriceHistory, postStockReceipt
- UI-051 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.3 Packing items master with stock view and stock-in — REQ-037, TS-018; listPackingItems, createPackingItem, updatePackingItem, postStockReceipt
- UI-052 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.3 Labels master with stock view; wastage/spoilage/misprint entry and wastage list — REQ-037, REQ-031, TS-018; listLabels, createLabel, updateLabel, recordWastage, listWastage, uploadFile
- UI-053 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.3 Alerts list, dashboard widgets (low stock, expiring), batch-wise expiry view, minimum stock settings — REQ-027, REQ-037, TS-019; listAlerts, acknowledgeAlert, listBatchExpiry, setStockThresholds
- UI-054 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.3 Valuation view (cost and selling price per stock type) — REQ-028, TS-019; getStockValuation
- UI-055 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.3 Print labels dialog (barcode/QR, count) — REQ-029, TS-019; getProductBarcode, printBarcodeLabels
- UI-056 [NEW 2026-11-14 11:00] @PH-1 @WB-1.4.4 Phase integration: journey J-8, Products view-only check, Hallmark and axe pass of all PH-1 screens — REQ-001, REQ-023 to REQ-033, TS-020

## 2. Screens and navigation
| Screen | Route | Roles allowed | Notes |
|--------|-------|---------------|-------|
| Login | `/login` | anonymous | UI-004 |
| Forgot password | `/forgot-password` | anonymous | UI-005 |
| Reset / set password | `/reset-password?token=` | anonymous | UI-005 (invite links use the same route) |
| Dashboard | `/` | signed in | empty in PH-1 until WB-1.4.3 widgets |
| Profile | `/profile` | signed in | UI-012 |
| Change password | `/profile/password` | signed in | UI-006 |
| Active sessions | `/profile/sessions` | signed in | UI-007 |
| Staff list / form | `/staff`, `/staff/new`, `/staff/:userId` | `staff:view` (create/edit per action) | UI-011 |
| Roles list / form | `/roles`, `/roles/new`, `/roles/:roleId` | `roles:view` (per action) | UI-010 |
| Companies | `/platform/companies` | Super Admin (not while impersonating) | UI-015 |
| Company form | `/platform/companies/new`, `/platform/companies/:companyId/edit` | Super Admin | UI-016 |
| Company detail | `/platform/companies/:companyId` | Super Admin | UI-017, UI-018 |
| Company Admin roles | `/platform/admin-roles`, `/platform/admin-roles/:roleId` | Super Admin | UI-014 |
| Forbidden / Not found | `/403`, `*` | any | UI-009, UI-001 |
| Plans, Billing, Platform dashboard | `/platform/plans`, `/platform/billing`, `/platform/dashboard` | Super Admin | UI-020, UI-024, UI-026 |
| Announcements, Global categories, Settings, Activity, Offboarding | `/platform/announcements`, `/platform/categories`, `/platform/settings`, `/platform/activity`, `/platform/offboarding` | Super Admin | UI-027 to UI-031 |
| Subscription and invoices | `/settings/subscription` | Company Admin | UI-025, extended by UI-035 |
| MS-1.2 to MS-1.4 screens | `/platform/plans`, `/platform/billing`, `/platform/dashboard`, `/platform/announcements`, `/platform/categories`, `/platform/settings`, `/platform/activity`, `/platform/offboarding`, `/settings/*`, `/settings/master-configuration`, `/settings/subscription`, `/masters/{categories,brands,units,suppliers}`, `/settings/tax`, `/imports/:jobId`, `/products`, `/products/:productId`, `/stock`, `/stock/:stockItemId`, `/stock/opening`, `/stock/adjustments`, `/approvals`, `/raw-materials`, `/packing-items`, `/labels`, `/stock/wastage`, `/alerts`, `/stock/valuation` | per module permission; settings, Master Configuration, approvals, subscription: Company Admin only | fixed at each milestone's G2 |


Menu order (Company users): Dashboard, Products, Stock, Raw materials, Packing, Labels, Masters, Staff, Roles, Settings (Company Admin). Super Admin: Platform dashboard, Companies, Plans, Billing, Global categories, Announcements, Company Admin roles, Activity log, Settings.

## 3. Design system and UX rules
- Tokens: DES-010 (Slate teal), DES-011 (no accent), DES-012 (light and dark), DES-013 (required fields), DES-014 (new screens use theme roles and shared components), DES-020 (Inter, bundled), DES-021 (type scale), spacing `--space-1..8` (4 px steps), radii `--radius-1..3`; never hard-coded values (UI-REV-002). The wordmark "Kalgee" stands in for the logo (DES-002).
- Layout (DES-040): side menu + top bar + content; data-dense tables with sticky header, server paging (25 default, choices 25/50/100), filters above the table; forms in one column on phones, two columns from 1024 px; destructive actions always confirm in an alert dialog.
- Breakpoints: `sm` 640, `md` 768 (side menu becomes a sheet below), `lg` 1024, `xl` 1280. Tables scroll horizontally below `md` with the first column sticky; every action reachable at 375 px (REQ-NFR-004 AC 2).
- Status badges share one mapping (company Trial/Active/Expired/Suspended, user Invited/Active/Inactive) so web and the PH-6 app use the same words and colours (DES-041).
- Accessibility: WCAG 2.2 AA: labels on every input, errors linked with `aria-describedby`, focus moved to the first error on submit, visible focus ring token, keyboard access to the matrix (arrow keys), target size ≥ 24 px, toasts announced politely, no information by colour alone (badges have text).
- Copy: plain English, sentence case, numbers formatted for en-IN (₹, lakh grouping) through one formatter.

## 4. Coding standards
- Layout (`stack-react`): `apps/admin/src/app` (providers, router, shell), `src/features/<feature>/` (`auth`, `shell`, `access` (permissions, roles), `staff`, `profile`, `audit`, `platform-companies`, `platform-roles`; later `subscriptions`, `notifications`, `settings`, `masters`, `tax`, `imports`, `products`, `stock`, `alerts`), each with `api.ts` (query keys + hooks), `components/`, `routes.tsx`, `schemas.ts` (Zod), tests next to the code; `src/shared/ui` (shadcn copies), `src/shared/lib` (formatters, `toProblem`, GSTIN check), `src/api` (generated).
- Server state only in TanStack Query (SD-109); client state limited to auth tokens (memory), UI toggles and the impersonation context. Mutations invalidate their feature keys.
- Forms: React Hook Form + Zod, one schema per form, types inferred from the schema; server field errors mapped with `applyFieldErrors`.
- Tables: TanStack Table in manual (server) paging/sorting mode; sort keys only from the operation's enum.
- Routing: React Router data routes, lazy-loaded per feature, an error boundary per route.
- Generated client regenerated by `npm run api:generate` from `docs/api-contract.yaml`; CI fails if the generated files differ.
- Lint: ESLint (typescript-eslint strict, react-hooks, jsx-a11y), `no-restricted-globals: fetch` outside `src/api`, `no-restricted-syntax` for hex colours in `className`/style; Prettier.
- Tests: Vitest + React Testing Library + MSW handlers built from the contract shapes (`src/test/msw/*`), `@axe-core/playwright` in journeys; each test tagged with its `UI-T-nnn` in the name.

## 5. Code review guidelines
- UI-REV-001 No `fetch`/axios outside `src/api`; components use feature hooks that wrap the generated client; only operationIds that exist in `api-contract.yaml`.
- UI-REV-002 No hard-coded colours, fonts or spacing outside the design tokens (DES-010..DES-021); Tailwind classes use theme tokens only.
- UI-REV-003 Every screen handles loading, empty, error, success and permission denied as listed on its item.
- UI-REV-004 Forms use React Hook Form + Zod; server `errors` mapped to fields; submit disabled while pending; one `Idempotency-Key` per submission.
- UI-REV-005 TanStack Query: key factories, invalidation after mutations, no server data copied into React state or context.
- UI-REV-006 Accessibility (WCAG 2.2 AA): labels, focus management, keyboard support, contrast, no colour-only meaning; axe clean in journeys.
- UI-REV-007 Lazy routes and an error boundary per route; no unnecessary `useEffect` (derived values instead).
- UI-REV-008 Visibility uses `usePermission(module, action)` from `getMyPermissions`, never role-name string checks; hidden controls are UX only (SEC-UI-003).
- UI-REV-009 TypeScript strict, no `any`, no non-null assertions on API data.
- UI-REV-010 Tables use server paging with `pageSize` ≤ 100 and whitelisted sort keys.
- UI-REV-011 Hallmark lint has no Floor finding on changed screens.
- UI-REV-012 Tokens: access token in memory only, refresh by cookie, nothing in web storage or URLs; reset tokens removed from the address bar (SEC-UI-001).
- UI-REV-013 No `dangerouslySetInnerHTML`; server text (announcements, audit values) rendered as text (SEC-UI-002).
- UI-REV-014 No secrets in `VITE_*` variables; only `VITE_API_URL` (SEC-UI-005).
- UI-REV-015 Impersonation banner present on every route while impersonating; impersonation token never persisted (SEC-UI-006, SEC-008).
- UI-REV-016 The production build works under the CSP of SEC-UI-004: no inline scripts, no `eval`, third-party scripts only from the allow-listed origins (SEC-UI-004).
- UI-REV-017 New or changed components use semantic theme roles and `src/shared/ui`, and are readable in light and dark (DES-014).
- UI-REV-018 Every required field passes `required` to its label; optional and not-applicable fields do not (DES-013).
- Security items: see `security.md` section "Frontend".

## 6. Unit and component test scenarios
| ID | Target | Scenario | Expected | Covers |
|----|--------|----------|----------|--------|
| UI-T-001 | AppShell | render at 375, 768, 1280 px | menu as sheet below 768, side menu above; all menu items reachable (AC REQ-NFR-004 #2) | UI-001 |
| UI-T-002 | Lint rule | a component with `#ff0000` / `px` literal in className | lint error | UI-001 |
| UI-T-003 | toProblem / applyFieldErrors | 400 with `errors.gstin`; 403; 500 without body | field error on gstin; forbidden problem; generic message with traceId | UI-002 |
| UI-T-004 | AuthProvider | 401 on two parallel requests; refresh fails | one refresh call, both retried once; on failure cache cleared and redirect to `/login?reason=expired`; no token in storage | UI-003 |
| UI-T-005 | LoginForm | empty submit; mobile "9800000000"; MSW 401; MSW 429 Retry-After 900; MSW 200 | field errors; accepted; generic wrong-credentials text; "Try again in 15 minutes" (AC WB-1.1.2 #2); navigates to dashboard (AC WB-1.1.2 #1) | UI-004 |
| UI-T-006 | Forgot / Reset | forgot submit (any outcome); mismatched passwords; MSW 400 `invalid-reset-token`; token in URL | same neutral message; field error; expired-link message; token removed from location after load | UI-005 |
| UI-T-007 | ChangePasswordForm | MSW 422 `invalid-current-password`; success | field error on current; success toast | UI-006 |
| UI-T-008 | SessionsPage | 3 sessions incl. current; log out one; log out all | current badge, no button on current; row removed; redirected to login (AC WB-1.1.2 #3) | UI-007 |
| UI-T-009 | useInactivityTimer (fake timers) | 30 min no activity; activity at 29 min | logout called and login page with message (AC WB-1.1.2 #4); timer reset | UI-008 |
| UI-T-010 | Menu + guards | permissions `staff:view` only | Staff visible, Roles hidden, "Add staff"/Edit/Deactivate hidden; `/roles` → 403 page (AC WB-1.1.3 #1 on Staff) | UI-009 |
| UI-T-011 | PermissionMatrix | admin lacks `export`; tick create; MSW 422 `permission-not-grantable` | export cells disabled with tooltip (AC WB-1.1.3 #2); view auto-ticked; refused cells highlighted | UI-010 |
| UI-T-012 | StaffForm / StaffList | invalid email; MSW 409 `email-taken`; empty list with/without `staff:create`; deactivate | field errors; "Add staff" only with permission; confirm dialog then badge Inactive | UI-011 |
| UI-T-013 | ProfilePage | upload 3 MB file (MSW 413); success | "larger than 2 MB"; new photo shown | UI-012 |
| UI-T-014 | HistoryDrawer | entries with masked field and impersonation flag; empty | old → new values, "hidden", "via login-as" badge; no edit control (AC REQ-NFR-005) | UI-013 |
| UI-T-015 | AdminRolesPage | system role; MSW 409 `role-in-use` | read-only; message shown | UI-014 |
| UI-T-016 | CompaniesList | filters with no match; status filter changes query params | empty-with-filters state; request has `status` and resets page to 1 | UI-015 |
| UI-T-017 | CompanyForm | `24AAAAA0000A1Z5` (bad checksum); `24AAAAA0000A1Z8`; MSW 409 `gstin-taken` | field error, no request (AC WB-1.1.4 #2); PAN pre-filled, state Gujarat; field error (AC WB-1.1.4 #1) | UI-016 |
| UI-T-018 | CompanyDetail | suspend without reason; with reason; company with Admin | submit disabled; badge Suspended and history row (AC REQ-005 #2); no "Create Admin" action | UI-017 |
| UI-T-019 | Impersonation | start; navigate two pages; End; token expiry | banner on both pages; back to company detail; expiry ends it | UI-018 |
| UI-T-020 | Accessibility (Playwright + axe) | every MS-1.1 route | no serious/critical violations | UI-019 |
| UI-T-021 | PlanForm | three cycles with price, trial days, limits | valid payload; missing price error (AC REQ-008 #1) | UI-020 |
| UI-T-022 | SubscriptionPanel | upgrade action | new limits and history row shown (AC WB-1.2.1 #2) | UI-021 |
| UI-T-023 | NotificationBell | new unread notification opened | listed unread, then read (AC REQ-123 #1) | UI-022 |
| UI-T-024 | Limit message | MSW 422 `plan-limit-reached` on createStaff | limit and upgrade hint shown (AC WB-1.2.2 #1) | UI-023 |
| UI-T-025 | BillingPage | record manual payment | invoice Paid, payment in history (AC REQ-011 #3) | UI-024 |
| UI-T-026 | PayNow | Razorpay checkout success callback | invoice refetched as paid | UI-025 |
| UI-T-027 | PlatformDashboard | 10 / 7 / 3 fixture | tiles show 10, 7, 3; expiring list (AC REQ-013) | UI-026 |
| UI-T-028 | AnnouncementBanner | maintenance notice; dismiss | shown until dismissed (AC WB-1.2.3 #3) | UI-027 |
| UI-T-029 | GlobalCategories | create with Food profile | profile saved and shown | UI-028 |
| UI-T-030 | PlatformSettings | reload after saving a key | masked value only (AC REQ-016 #1) | UI-029 |
| UI-T-031 | ActivityLog | filter by company | only that company's Super Admin actions (AC REQ-004 #2) | UI-030 |
| UI-T-032 | Offboarding | export finished, retention in future | download enabled, deletion date shown (AC WB-1.2.3 #4) | UI-031 |
| UI-T-033 | Journey J-6 | subscription lifecycle | passes | UI-032 |
| UI-T-034 | SettingsTabs | stock rules section | FEFO and no-negative shown read-only (AC REQ-059 #1) | UI-033 |
| UI-T-035 | MasterConfiguration | WhatsApp on without keys; staff user | "keys needed", inactive (AC WB-1.3.1 #1); 403 page (AC REQ-060 #3) | UI-034 |
| UI-T-036 | SubscriptionPage | 3 of 5 staff | "3 of 5" and renewal date (AC REQ-059 #2) | UI-035 |
| UI-T-037 | Categories | global row | read-only badge, no edit (AC WB-1.3.2 #1) | UI-036 |
| UI-T-038 | Brands | duplicate name 409 | field error | UI-037 |
| UI-T-039 | Units | 1 box = 12 pcs, convert 2 | 24 pcs shown (AC WB-1.3.1 #3) | UI-038 |
| UI-T-040 | SupplierForm | invalid GSTIN | field error, nothing sent (AC REQ-085 #1) | UI-039 |
| UI-T-041 | TaxDefaultDialog | change default with 'apply to selected' | selected products listed; payload correct (AC WB-1.3.3 #1) | UI-058 |
| UI-T-042 | ImportWizard | preview with one invalid row; confirm | invalid row marked, others valid (AC WB-1.3.3 #3); confirm disabled after success | UI-041 |
| UI-T-043 | ExportButton | without `export` permission | hidden | UI-042 |
| UI-T-044 | Journey J-7 | company setup from zero | passes | UI-043 |
| UI-T-045 | ProductList | hidden product | badge "Hidden on website" | UI-044 |
| UI-T-046 | ProductForm | Food category; MRP 100 selling 105; HSN 123 | FSSAI fields required (AC WB-1.4.1 #1); errors (AC #2, #3) | UI-045 |
| UI-T-047 | OpeningStockForm | finished good vs raw material | batch fields vs lot fields | UI-046 |
| UI-T-048 | AdjustmentForm | no reason; value above approval; MSW 422 `insufficient-stock` | error; "needs approval" notice; message with item and available qty (AC REQ-025 #2) | UI-047 |
| UI-T-049 | ApprovalInbox | approve; MSW 422 on approve | removed from pending; failure shown | UI-048 |
| UI-T-050 | StockDetail | two batches | quantity and price per batch in FEFO order (AC REQ-032 #2) | UI-049 |
| UI-T-051 | PriceHistory | lots at 50 and 60 | latest 60 and average shown (AC WB-1.4.3 #1) | UI-050 |
| UI-T-052 | PackingItems | stock-in | on hand updates | UI-051 |
| UI-T-053 | WastageForm | 20 misprinted labels | listed in wastage (AC WB-1.4.3 #2) | UI-052 |
| UI-T-054 | AlertsWidget | one low-stock alert | shown once | UI-053 |
| UI-T-055 | Valuation | 10 units cost 50 / selling 80 | 500 and 800 (AC REQ-028) | UI-054 |
| UI-T-056 | PrintLabelsDialog | count 10 | PDF requested with 10 (AC REQ-029) | UI-055 |
| UI-T-057 | Journey J-8 | product to alerts; Products view-only staff | passes; create/edit/delete hidden (C-1) | UI-056 |
| UI-T-058 | BillingSettings | issue with settings missing; then saved | "complete these first"; invoice issued | UI-024 |
| UI-T-059 | CompanyInvoices | online payment not configured; checkout closed | no pay button; retry offered | UI-025 |
| UI-T-060 | HistoryDrawer | entry with labels; id without label | names shown; "Unknown" | UI-057 |
| UI-T-061 | Token check | both themes | every required pair meets AA | UI-060 |
| UI-T-062 | ThemeStore | no choice on a dark device; pick Light and reload; pick System; broken stored value | dark; stays light; key removed; follows device | UI-061 |
| UI-T-063 | AppShell and Login | open the theme switch by keyboard | three choices, current one marked, theme changes | UI-061 |
| UI-T-064 | FormField | required and optional; blur and submit empty | `aria-required`, mark only on required; accessible name unchanged; highlight only after blur or submit; nothing sent | UI-062 |
| UI-T-065 | Conditional field | condition off then on | mark appears only when it applies | UI-062 |
| UI-T-066 | Playwright theme pass | main screens, light and dark, 375 and 1280 px | no axe violation, no sideways page scroll | UI-063 |

E2E journeys (Playwright, run by the tester; Mailpit API used for emailed links):
- J-1 (WB-1.1.1) Shell smoke: start page loads, menu opens on a phone viewport.
- J-2 (WB-1.1.2) Sign in with mobile → dashboard; log out; forgot → reset via Mailpit link → old password refused, new works; two browser contexts → log out from all devices → both signed out.
- J-3 (WB-1.1.3) Company Admin creates a role "Viewer" with `staff:view`, creates a staff user, staff sets password from the invite, signs in and sees only permitted menu items without create/edit controls; Company Admin deactivates the staff user → sign-in refused.
- J-4 (WB-1.1.4) Super Admin creates a company (invalid GSTIN refused, valid accepted, duplicate refused), creates its Company Admin, Admin sets password and signs in; Super Admin logs in as the company, edits a staff record, history shows the Super Admin and the company.
- J-5 (WB-1.1.5) MS-1.1 milestone journey: Super Admin creates company → Company Admin signs in → creates a staff role and user → staff sees only the permitted menu; plus axe and Hallmark audit.
- J-6 (WB-1.2.4) Super Admin creates a plan with 5 staff and assigns it; invoice issued and paid; the 6th staff user is refused; with the clock moved the company goes to grace (banner, reminder) and then suspended (sign-in refused); a recorded payment reactivates it. J-7 (WB-1.3.4) Company setup from zero including imports. J-8 (WB-1.4.4) Product → opening stock → adjustment with approval → valuation → alerts.

## App: storefront (`apps/storefront`)
Not in PH-1 (no `@PH-1` requirement uses it). Its scope is written at the start of PH-4 (UI-first, WB-4.2.1).
