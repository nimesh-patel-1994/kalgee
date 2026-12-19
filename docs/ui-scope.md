# UI Scope of Work — ERPKalagee

> What the frontend builder must deliver. Stack comes from `SystemDesign.md` header.
> Owned by the `ui-scope` skill.
> Header `frontend`: `react` for `apps/admin` (role admin) and `apps/storefront` (role storefront). **PH-1 touches only `apps/admin`**; the storefront section starts in PH-4 (UI-first, WB-4.2.1, OQ-1 in SystemDesign). Profile: `stack-react`. Decisions: SD-108 (shadcn/ui on Tailwind with design tokens, Hallmark lint), SD-109 (TanStack Query, React Hook Form + Zod, React Router, TanStack Table).
> MS-1.1 items are complete; MS-1.2 items are complete (G2 approved 2026-11-29); MS-1.3 items are complete (G2 approved 2026-12-05); MS-1.4 items are one line each (`@WB-` tag), detailed at that milestone's G2. PH-2 MS-2.1 Purchasing: UI-065 to UI-073, UI-T-087 to UI-T-098, UI-REV-023 (written 2026-12-13, G2 approved 2026-12-13; admin app only). PH-2 MS-2.2 Sales invoicing: UI-074 to UI-084, UI-T-099 to UI-T-110, UI-REV-024 (written 2026-12-17, waiting for G2; admin app only; no UI-first prototype or design freeze applies). Every item lists the operationIds it uses from `api-contract.yaml`; no other calls are allowed.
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
- UI-022 [IMPLEMENTED 2026-12-07 23:30] @PH-1 @WB-1.2.2 Notification bell, list and preferences
  - Implements: REQ-123, TS-009; REQ-026, TS-017 MS-1.4 step 6a (CHG-103)
  - Uses API: listNotifications, getUnreadNotificationCount, markNotificationRead, markAllNotificationsRead, getNotificationPreferences, updateNotificationPreferences
  - Behaviour: bell with unread count (refreshed every 60 s and on focus); panel with newest first, mark one or all read, link to the target; email switches on the profile; hidden during login-as and for the Super Admin.
  - Changed (CHG-103, follow-up of WB-1.4.2): types `approval-requested` ("Approval requests") and `approval-decided` ("Approval decisions") in the panel and on the preferences list (labels in `NotificationPreferences.tsx`; the switch shows the server's value, so `approval-decided` starts off); opening one goes to its `link` (`/approvals`, or `/stock/adjustments?status=…`); an unknown future type is shown plain, not as an error. Regenerated `src/api/schema.ts`; fixtures in `src/test/` gain the two types. No new screen; existing panel and list patterns.
  - Done when: UI-T-023 and UI-T-086 pass.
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

### MS-1.3 Company setup and master data (full detail, G2 approved 2026-12-05)
Every item: app admin; new screens use theme roles and `src/shared/ui` (DES-014) and required-field marks through `FormField required` (DES-013, TS-024); loading, empty, error (problem `detail`, Retry) and 403 states; `version` sent on every update and 412 shown as "Changed by someone else, reload"; forms `mode: 'onTouched'` with Zod schemas mirroring the contract; MSW handlers and fixtures with original dummy data. Mocked browser tests carry the tag `@WB-1.3.x`. New shared component: `src/shared/ui/switch.tsx` (shadcn Switch on the existing `radix-ui` package, no new dependency).

- UI-033 [IMPLEMENTED 2026-12-05 20:31] @PH-1 @WB-1.3.1 Company settings tabs (profile, bank, invoice template and numbering, alerts and notifications, stock rules read-only, RMC basis)
  - Implements: REQ-059, REQ-006, REQ-003, TS-012
  - Uses API: getCompanyProfile, updateCompanyProfile, getCompanySettings, updateCompanySettings, uploadFile (`purpose=company-logo`), getFile
  - Behaviour: route `/settings/company`, Company Admin only; tabs Profile, Bank, Invoices, Alerts, Stock rules, Session, synced to `?tab=`. Profile: name (required), logo upload with preview and Remove, address, contact email and phone; GSTIN, PAN, currency, timezone and financial year shown as read-only text with "Changed by Kalagee support" (no input). Bank: bank name, branch, IFSC (format check `^[A-Z]{4}0[A-Z0-9]{6}$`), account holder; account number empty with "Saved, ends in 1234" and Replace (same pattern as UI-029), field cleared after save. Invoices: prefix, next-number preview, template size (standard / thermal). Alerts: expiry alert days (list editor, default 30/15/7, 1 to 3 different values of 1 to 365), approval value (a stock adjustment above it needs approval), no low-stock toggle; a link to the user's own notification preferences (OQ-36). Stock rules: FEFO and "No negative stock" as read-only rows with a short reason. Session: idle timeout override in minutes (empty = platform default, 5 to 240); the client timer already follows `idleTimeoutMinutes` of the token response, so the new value applies from the next token refresh. RMC basis: select (`latest` / `average` / `batch_actual`), shown with the note "Used from Phase 4". Each tab saves its own section; unsaved changes prompt before tab change or leaving.
  - Done when: UI-T-034 and UI-T-067 pass.
- UI-034 [IMPLEMENTED 2026-12-05 20:31] @PH-1 @WB-1.3.1 Master Configuration table (toggle, active state, key fields masked to last 4, "keys needed" message; Company Admin only) (CHG-074: when details and a required key are both missing, the message is "Details and keys needed".)
  - Implements: REQ-060, REQ-NFR-008, TS-012
  - Uses API: getMasterConfiguration, updateMasterConfigurationFeature
  - Behaviour: route `/settings/master-configuration`, Company Admin only (staff see the 403 page, menu entry hidden). Table: feature, Switch (on/off), status badge (Active / Inactive with the `inactiveReason` text, e.g. "Keys needed"), Configure. Configure opens a sheet with the feature's fields and secret inputs (`type=password`, `autocomplete=off`, empty with "Saved, ends in 1234" and Replace; no Clear, keys are replace-only, OQ-26); values are dropped from form state after the request and never stored in the query cache. `editable=false` rows (default_tax) show "Managed in Tax settings" with a link; `not-in-plan` rows show "Not in your plan" with the switch disabled while off; a feature already on can still be switched off (TS-012 step 8: switching off is always allowed); `secretStoreConfigured=false` shows a notice and disables secret inputs. The badge updates from the response, not optimistically.
  - Done when: UI-T-035 and UI-T-068 pass.
- UI-035 [IMPLEMENTED 2026-12-05 20:31] @PH-1 @WB-1.3.1 Company subscription page (plan, usage vs limits, renewal date, invoices) — extends UI-025 on the same route
  - Implements: REQ-059, REQ-010, TS-012
  - Uses API: getMySubscription, listMySubscriptionInvoices (existing)
  - Behaviour: route `/settings/subscription`; summary card above the existing invoice table: plan name, status badge, period, renewal date, and one meter per limit ("Staff 3 of 5", warning role at 80% or more, "Unlimited" when no limit); a missing subscription shows the empty state.
  - Done when: UI-T-036 passes.
- UI-038 [IMPLEMENTED 2026-12-05 20:31] @PH-1 @WB-1.3.1 Units and conversions (with a conversion check)
  - Implements: REQ-020, TS-013
  - Uses API: listUnits, createUnit, updateUnit, deleteUnit, listUnitConversions, createUnitConversion, deleteUnitConversion, convertUnits
  - Behaviour: route `/masters/units`, permission `units:view` (create/edit/delete per action). Table of units (code, name, decimals, "1 box = 12 pcs" when it has a conversion); dialog form with code (required), name (required), decimals (0 to 3) and optional "Converts to" (base unit select listing only units without their own conversion, factor > 0). Delete with confirmation; 422 `unit-in-use` shown as a message. "Check a conversion" panel: quantity, from, to, result text (e.g. "2 box = 24 pcs") or "No conversion between these units".
  - Done when: UI-T-039 passes.
- UI-036 [IMPLEMENTED 2026-12-06 00:03] @PH-1 @WB-1.3.2 Categories (own editable, global read-only badge, compliance profile)
  - Implements: REQ-020, REQ-015, TS-013
  - Uses API: listCategories, createCategory, updateCategory, deleteCategory, listReferenceComplianceProfiles (replaces the Super Admin-only listComplianceProfiles for company users)
  - Behaviour: route `/masters/categories`, permission `categories:view`. Tree table (parent rows with indented children), filter Own / Global / All. Global rows show a "Global" badge and no edit or delete actions. Dialog form: name (required), parent (optional; top-level own and global categories), compliance profile (required for top-level, inherited and shown read-only for a child). Errors `category-name-taken` on the name field; `category-in-use` and `invalid-parent` as form messages.
  - Done when: UI-T-037 and UI-T-069 pass.
- UI-037 [IMPLEMENTED 2026-12-06 00:03] @PH-1 @WB-1.3.2 Brands
  - Implements: REQ-020, TS-013
  - Uses API: listBrands, createBrand, updateBrand, deleteBrand
  - Behaviour: route `/masters/brands`, permission `brands:view`; table with search; dialog with name (required) and active; delete with confirmation; `brand-name-taken` on the name field, `brand-in-use` as a message.
  - Done when: UI-T-038 passes.
- UI-039 [IMPLEMENTED 2026-12-06 00:03] @PH-1 @WB-1.3.2 Suppliers (GSTIN check, state derived, payment terms)
  - Implements: REQ-020, REQ-085, TS-013
  - Uses API: listSuppliers, createSupplier, getSupplier, updateSupplier, listGstStates (existing)
  - Behaviour: routes `/masters/suppliers`, `/masters/suppliers/new`, `/masters/suppliers/:supplierId`; permission `suppliers:view`. List with search, Active filter, paging. Form: name (required), GSTIN (optional, checked with `lib/gstin.ts` on blur), state (required; filled and locked from a valid GSTIN), contact person, phone, email, address, payment terms in days (0 to 365), active. Invalid GSTIN blocks the submit with a field error; `supplier-gstin-taken` and `supplier-name-taken` on their fields. No delete (OQ-30); "Inactive" instead.
  - Done when: UI-T-040 and UI-T-070 pass.
- UI-040 [IMPLEMENTED 2026-12-06 00:03] @PH-1 @WB-1.3.2 Tax settings page
  - Implements: REQ-021, REQ-062, TS-014
  - Uses API: listTaxSystems, listTaxRates, listHsnCodes, getCompanyTaxDefaults, updateCompanyTaxDefaults
  - Behaviour: route `/settings/tax`; view for `tax:view`, save for the Company Admin only (others read-only). Shows the tax system (India GST, INR). Form: tax type (required; regular, composition, exempt, nil), default rate (required, select from listTaxRates) which fills CGST / SGST / IGST read-only (12% → 6 / 6 / 12), "Prices include tax" switch. Empty state "Tax defaults not set" with the form. HSN lookup panel: search by code or words, paged results (code, short description, usual rate). A worked example line under the form ("Price 112 incl. tax → taxable 100.00 + CGST 6.00 + SGST 6.00") computed on the client for display only.
  - Done when: UI-T-071 passes.
  - As built (CHG-078, decision taken for the developer): the contract admits only the Company Admin to the tax defaults read and save, so staff with `tax:view` and a 'login as' session see a notice with the tax system and HSN lookup instead of a read-only form; no tax type field; HSN results have no usual rate. UI-037 as built has no brand "active" flag.
- UI-041 [IMPLEMENTED 2026-12-06 03:30] @PH-1 @WB-1.3.3 Import wizard (template, upload, preview grid with row errors, fix, re-validate, confirm)
  - Implements: REQ-022, TS-015
  - Uses API: downloadImportTemplate, uploadImport, getImportJob, listImportRows, fixImportRow, revalidateImport, confirmImport
  - Behaviour: "Import" button on each master list (shown with `<entity>:create`) opens `/imports/new?entity=`; steps 1 Template (download xlsx or csv), 2 Upload (one file, `.xlsx`/`.csv`, 5 MB checked before sending; 413/415/422 messages shown), then `/imports/:jobId`: status polled every 2 s while `validating` or `confirming` (stops on leave or a final status). Preview: counts (valid / invalid), filter All / Invalid, paged grid with the job's columns, row number and error list; cell text rendered as plain text. Fix: row dialog with the columns as text inputs, saved with fixImportRow; "Re-validate" after fixes. Confirm: dialog "Import N valid rows; M invalid rows are skipped", sends one `Idempotency-Key` generated when the dialog opens and reused on retry; button disabled while pending and after success; result shows created and updated counts with a link back to the list. `import-not-editable` and `rows-changed` reload the job.
  - Done when: UI-T-042 and UI-T-072 pass.
- UI-042 [IMPLEMENTED 2026-12-06 03:30] @PH-1 @WB-1.3.3 Export buttons on master lists (xlsx/csv, needs `export`)
  - Implements: REQ-022, TS-015
  - Uses API: exportEntity
  - Behaviour: "Export" menu (Excel, CSV) on categories, brands, units and suppliers, shown with `<entity>:export`; applies the list's current search; downloads through `lib/download.ts` (blob, file name from the server); `export-too-large` shown as a message.
  - Done when: UI-T-043 passes.
- UI-058 [IMPLEMENTED 2026-12-06 03:30] @PH-1 @WB-1.3.3 Default change dialog and tax rate change history; the 'apply to selected' product picker is added in WB-1.4.1 with products (OQ-21)
  - Implements: REQ-062, TS-014
  - Uses API: updateCompanyTaxDefaults, listTaxRateChanges; applyTaxDefaultToProducts from WB-1.4.1
  - Behaviour: on `/settings/tax`, saving a changed default rate opens a confirmation showing old → new rate and "Products on the default rate follow it; products with their own rate keep it"; after saving shows `productsUpdated`. "Rate history" tab: paged table (date, who, old, new, scope, products affected), newest first.
  - Done when: UI-T-041 and UI-T-073 pass.
- UI-043 [IMPLEMENTED 2026-12-06 15:20] @PH-1 @WB-1.3.4 MS-1.3 integration: journey J-7, Hallmark and axe pass
  - Implements: REQ-059, REQ-060, REQ-020 to REQ-022, REQ-062, REQ-085, TS-020
  - Uses API: those above
  - Behaviour: menu groups added (see section 2); J-7 as described in section 6.
  - Done when: UI-T-044 passes; axe has no serious or critical finding on the MS-1.3 screens in light and dark at 375 and 1280 px; Hallmark has no Floor finding.

### MS-1.4 Products and the stock engine (full detail written 2026-12-06, waiting for G2)
Every item: app admin; conventions of the MS-1.3 section (theme roles, `FormField required`, loading/empty/error/403 states, `version` on updates, Zod schemas from the contract, MSW handlers with original dummy data, browser tests tagged `@WB-1.4.x`). Stock forms: one `Idempotency-Key` per submission, made when the form opens or the dialog confirms, reused on retry after `stock-busy` or a network error and replaced after any field change (UI-REV-021); quantities formatted and validated by the unit's decimals; the UI never computes stock itself, it shows the server's result. Images and design files load through the authenticated blob helper (SEC-UI-009). New features: `products`, `stock`, `approvals`, `stock-masters`, `alerts`, `barcodes`.

- UI-044 [IMPLEMENTED 2026-12-06 21:20] @PH-1 @WB-1.4.1 Product list (search, category filter, visible-on-website badge)
  - Implements: REQ-023, TS-016; Uses API: listProducts (`fields`), listCategories, exportEntity (products); DES-014
  - Behaviour: route `/products`, `products:view`; table with main image thumbnail (`size=thumb`), name, SKU, category, MRP, selling price, on hand, badges "Hidden on website" and "Inactive"; search (name, SKU, barcode), category and Active filters, sort by name or last change; New (with `products:create`), Import and Export (with `products:create` / `products:export`); row opens the form. Empty state "No products yet" with New and Import.
  - Done when: UI-T-045 passes.
- UI-045 [IMPLEMENTED 2026-12-12 20:11] @PH-1 @WB-1.4.1 Product form with prices (selling ≤ MRP), tax pre-filled from default, HSN, dynamic compliance section by category profile, images
  - Changed: Without `products:edit` the product opens read-only from the names it carries; no category, unit or brand list is needed (CHG-120).
  - Implements: REQ-023, REQ-083, REQ-084, REQ-126, REQ-062, TS-016; Uses API: getProductDefaults, createProduct, getProduct, updateProduct, deleteProduct, setProductImages, uploadFile (`product-image`), getFile (`size`), listCategories, listBrands, listUnits, listHsnCodes, listTaxRates, listReferenceComplianceProfiles; DES-013, DES-014
  - Behaviour: routes `/products/new`, `/products/:productId`. Sections: Basics (name*, SKU*, barcode with check-digit hint, category* (own and global in one picker), brand, unit* (locked with a note once stock moved), description, Visible on website, Active); Prices (MRP*, selling*, cost, wholesale; "Selling price cannot be above MRP" shown on blur and on `price-above-mrp`); Tax (HSN* with lookup, tax type, "Use company default" switch on by default showing the default rates from getProductDefaults, or a rate select that fills CGST/SGST/IGST read-only; "Tax defaults not set" notice when not configured); Compliance (fields of the category's profile rendered from listReferenceComplianceProfiles, required marks from the profile; Food shows the FSSAI and Legal Metrology groups; Other shows "No compliance fields for this category"; a missing FSSAI licence shows a warning with a link for the Company Admin); Images (up to 8, PNG/JPEG/WebP, 2 MB checked before sending and 413 shown with the limit, reorder by buttons, first is main, remove). Save creates the product, then sets images; delete with confirmation, `product-in-use` shown with "Deactivate instead".
  - Depends on: editing a product needs view access to Categories, Units and Brands (and `tax:view` to choose own tax rates); without Categories or Units the form shows "Ask your admin to give you view access to Categories and Units.", without Brands the brand choice is simply empty, and the category filter of the list hides itself.
  - Done when: UI-T-046, UI-T-074, UI-T-075 and UI-T-076 pass.
- UI-059 [IMPLEMENTED 2026-12-06 21:20] @PH-1 @WB-1.4.1 Product import through the wizard
  - Implements: REQ-084, REQ-022, TS-019 (step 8); Uses API: the UI-041 operations with `entity=products`
  - Behaviour: the UI-041 wizard opened from the product list; the preview grid shows the product columns (compliance columns only when filled); row errors (`required` on hsnCode, `unknown-unit`, `plan-limit-reached`) shown per cell.
  - Done when: UI-T-077 passes.
- UI-064 [IMPLEMENTED 2026-12-06 21:20] @PH-1 @WB-1.4.1 'Apply to selected' product picker on the tax settings page (rest of UI-058, OQ-21)
  - Implements: REQ-062, TS-016 (step 5); Uses API: listProducts, applyTaxDefaultToProducts
  - Behaviour: Company Admin only, on `/settings/tax`; "Apply default to products…" opens a dialog listing products with their rates and an "on default" badge, search and multi-select (≤ 500), confirm shows the count; result "N products updated"; `tax-defaults-not-set` disables the action.
  - Done when: UI-T-078 passes.
- UI-046 [IMPLEMENTED 2026-12-07 19:10] @PH-1 @WB-1.4.2 Opening stock entry (batches for finished goods, lots for raw material, packing and labels)
  - Implements: REQ-024, REQ-032, TS-017; Uses API: postOpeningStock, getStockItem, listSuppliers
  - Behaviour: route `/stock/opening?stockItemId=` (from the stock detail, `stock:create`); line editor (1–50): batches: number (blank = automatic), manufacturing date, expiry date*, quantity*, unit cost*, selling price, MRP (pre-filled from the product); lots: number, quantity*, unit cost*, supplier, expiry date. Client checks expiry ≥ manufacturing and decimals; `opening-stock-closed` shows "Opening stock is closed for this item; use an adjustment" with a link.
  - Done when: UI-T-047 and UI-T-079 pass.
- UI-047 [IMPLEMENTED 2026-12-12 20:11] @PH-1 @WB-1.4.2 Adjustment form (add/reduce, reason required, FEFO preview or chosen holding, "needs approval" notice) and adjustment list
  - Changed: The list shows adjustments and wastage requests, with a Type column (CHG-120).
  - Changed (CHG-103): `/stock/adjustments` takes its status filter from `?status=` (a valid `AdjustmentStatus`, else "All statuses") and keeps the URL in step when the filter changes, so an `approval-decided` link opens the list on the requester's outcome (UI-T-086).
  - Implements: REQ-026, REQ-025, REQ-033, TS-017; Uses API: createStockAdjustment, previewStockAllocation, getStockItem, listStockAdjustments (the approval value is not read by the form; the server decides and answers 202)
  - Behaviour: dialog from the stock detail (`stock:edit`); direction, quantity*, reason*, holding (reduce: "FEFO (recommended)" or a chosen batch/lot; add: an existing holding or "New batch/lot" with the opening fields). Reduce shows the FEFO preview (which holdings, how much, value) after quantity entry. 201 → "Stock adjusted"; 202 → "Sent for approval; stock changes after the Company Admin approves"; 422 `insufficient-stock` → "Only 3 pcs of Masala Mix available" (item, available, unit); 409 `stock-busy` → retry button with the same key. Route `/stock/adjustments`: list with status filter (pending approval, applied, rejected, failed) and failure reasons.
  - Done when: UI-T-048, UI-T-082 and UI-T-086 pass.
- UI-048 [IMPLEMENTED 2026-12-07 19:10] @PH-1 @WB-1.4.2 Approval inbox (Company Admin)
  - Implements: REQ-026, TS-017; Uses API: listApprovals, approveRequest, rejectRequest
  - Behaviour: route `/approvals`, Company Admin only (menu entry with the pending count; staff see 403); list pending first (item, direction, quantity, value, reason, who, when); Approve (confirm, key per decision) and Reject (note required); `approval-already-decided` reloads; 422 on approve shows "Not enough stock now; the request failed" and the row moves to failed.
  - Done when: UI-T-049 and UI-T-080 pass.
- UI-049 [IMPLEMENTED 2026-12-07 19:10] @PH-1 @WB-1.4.2 Stock on hand by item and batch/lot, and the movement ledger
  - Implements: REQ-024, REQ-032, REQ-033, TS-017; Uses API: listStockItems, getStockItem, listStockMovements
  - Behaviour: route `/stock?type=` (tabs Finished goods, Raw material, Packing, Labels; `stock:view`), list with on hand, unit, minimum, below-minimum badge, nearest expiry; `/stock/:stockItemId`: summary, holdings table in FEFO order (number, quantity, unit cost, selling price, MRP, manufactured, expiry with days left, supplier; "Show empty" toggle), actions Opening stock, Adjust; Ledger tab with date range (default 30 days), source filter, paging (date, source, quantity ±, balance, holding, reason, user).
  - Done when: UI-T-050 and UI-T-081 pass.
- UI-050 [IMPLEMENTED 2026-12-12 09:14] @PH-1 @WB-1.4.3 Raw materials master with stock view, stock-in and price history
  - Implements: REQ-031, REQ-032, TS-018; Uses API: listRawMaterials, createRawMaterial, updateRawMaterial, getRawMaterialPriceHistory, postStockReceipt, listUnits, listCategories, listSuppliers
  - Behaviour: route `/raw-materials` (`raw_materials:view`); list (code, name, unit, on hand, standard price, active) with dialog form (code*, name*, unit*, category, default supplier, standard price, active); row actions Stock (to `/stock/:stockItemId`), Stock in (lot lines, unit cost pre-filled from the standard price), Price history (latest and average cards above a paged table).
  - Done when: UI-T-051 and UI-T-083 pass.
- UI-051 [IMPLEMENTED 2026-12-12 09:14] @PH-1 @WB-1.4.3 Packing items master with stock view and stock-in
  - Implements: REQ-037, TS-018; Uses API: listPackingItems, createPackingItem, updatePackingItem, postStockReceipt
  - Behaviour: route `/packing-items` (`packing_items:view`); as UI-050 with name*, kind*, unit*, price, active; no price history screen.
  - Done when: UI-T-052 passes.
- UI-052 [IMPLEMENTED 2026-12-12 09:14] @PH-1 @WB-1.4.3 Labels master with stock view; wastage/spoilage/misprint entry and wastage list
  - Implements: REQ-037, REQ-031, TS-018; Uses API: listLabels, createLabel, updateLabel, uploadFile (`label-design`), getFile, recordWastage, listWastage, postStockReceipt
  - Behaviour: route `/labels` (`labels:view`): name*, product*, size*, language*, unit*, price, design file (image preview or PDF download), active; `label-exists` on the form. "Record wastage" dialog on every stock detail (reason wastage/spoilage/misprint (labels only)/damage, quantity*, note, holding); 202 shows the approval notice. Route `/stock/wastage`: date range, type and reason filters, value column.
  - Done when: UI-T-053 and UI-T-083 pass.
- UI-053 [IMPLEMENTED 2026-12-12 09:14] @PH-1 @WB-1.4.3 Alerts list, dashboard widgets (low stock, expiring), batch-wise expiry view, minimum stock settings
  - Implements: REQ-027, REQ-037, TS-019; Uses API: listAlerts, acknowledgeAlert, listBatchExpiry, setStockThresholds
  - Behaviour: route `/alerts` (`alerts:view`): status tabs Open, Acknowledged, Resolved; kind and type filters; Acknowledge (`alerts:edit`). Dashboard `/`: two widgets "Low stock" and "Expiring soon" (5 rows and the total, link to the lists), hidden without `alerts:view`. Route `/stock/expiry`: within 7/15/30/90 days, expired included, type filter. Thresholds dialog on the stock detail (minimum, reorder quantity; `stock:edit`).
  - Done when: UI-T-054, UI-T-084 and UI-T-085 pass.
- UI-054 [IMPLEMENTED 2026-12-12 09:14] @PH-1 @WB-1.4.3 Valuation view (cost and selling price per stock type)
  - Implements: REQ-028, TS-019; Uses API: getStockValuation
  - Behaviour: route `/stock/valuation` (`stock:view`): totals per type and in all (at cost, at selling price; "—" with a note where a type has no selling price, OQ-T9), item table paged with a type filter.
  - Done when: UI-T-055 passes.
- UI-055 [IMPLEMENTED 2026-12-12 13:50] @PH-1 @WB-1.4.3 Print labels dialog (barcode/QR, count) (moves with BE-061 if the re-size is approved)
  - Implements: REQ-029, TS-019; Uses API: getProductBarcode, printBarcodeLabels
  - Behaviour: from the product form and the product list (selection of up to 20): per product a count (1–500), layout (A4 24 per sheet, roll 50 × 25 mm), symbology (automatic, Code 128, EAN-13, QR), price line (MRP, selling, none), a live barcode preview (blob); Print downloads the PDF through `lib/download.ts` and opens it in a new tab when the browser allows.
  - Done when: UI-T-056 passes and the Playwright journey `@WB-1.4.3 print a barcode label` passes.
- UI-056 [IMPLEMENTED 2026-12-12 13:50] @PH-1 @WB-1.4.4 Phase integration: journey J-8, Products view-only check, Hallmark and axe pass of all PH-1 screens
  - Implements: REQ-001, REQ-023 to REQ-033, REQ-037, TS-020 (WB-1.4.4 detail)
  - Behaviour: menu entries of section 2; J-8 as in section 6, mocked (`@WB-1.4.4`) and live on a throwaway database.
  - Done when: UI-T-057 passes; axe has no serious or critical finding on all PH-1 screens in light and dark at 375 and 1280 px; Hallmark has no Floor finding.

### MS-2.1 Purchasing (PH-2, full detail written 2026-12-13, waiting for G2)
Every item: app admin; conventions of the MS-1.3 and MS-1.4 sections apply unchanged (states loading/empty/error/success/403, `version` on edits, Zod from the contract, MSW handlers with original dummy data, `@WB-2.1.x` browser tests, one `Idempotency-Key` per submission reused only for a retry of the same values (UI-REV-021), quantities by the unit's decimals, the UI shows server totals and tax after save and never computes stock). Line editors show a live estimate of taxable, CGST/SGST or IGST and total from the same rounding rule, labelled "Estimate", replaced by the server's figures after save. New feature folder `purchasing`. Money in en-IN format. DES-013, DES-014 on every item.

- UI-065 [IMPLEMENTED 2026-12-13 15:11] @PH-2 @WB-2.1.1 Purchase order list
  - Implements: REQ-038, TS-025; Uses API: listPurchaseOrders, listSuppliers
  - Behaviour: route `/purchasing/orders` (`purchase_orders:view`); table number, supplier, order date, expected date, status badge (Draft, Waiting for approval, Rejected, Approved, Partly received, Closed, Cancelled; text with colour), grand total; filters status, supplier, number search; New (with `purchase_orders:create`). Empty "No purchase orders yet" with New.
  - Done when: UI-T-087 passes.
- UI-066 [IMPLEMENTED 2026-12-13 15:11] @PH-2 @WB-2.1.1 Purchase order form and view (submit, approve or reject, cancel)
  - Implements: REQ-038, TS-025; Uses API: createPurchaseOrder, updatePurchaseOrder, getPurchaseOrder, submitPurchaseOrder, approvePurchaseOrder, rejectPurchaseOrder, cancelPurchaseOrder, listSuppliers, listStockItems, listTaxRates
  - Behaviour: routes `/purchasing/orders/new`, `/purchasing/orders/:purchaseOrderId`. Form: supplier* (active), order date, expected date, notes, lines (item picker over all stock types, quantity*, rate*, GST rate* pre-filled from the product for finished goods), supply type shown from the supplier's state; `duplicate-item`, `rate-not-in-tax-master`, `po-not-editable` mapped. View: header, lines with ordered/received/billed/open, actions by status and permission: Edit, Submit (200 "Approved"; 202 "Sent for approval; the Company Admin decides"), Approve/Reject (Company Admin, note required on reject; `approval-already-decided` reloads), Cancel (confirm; `po-not-cancellable`), Receive goods (UI-068), rejection note banner.
  - Done when: UI-T-088 and UI-T-089 pass.
- UI-067 [IMPLEMENTED 2026-12-13 15:11] @PH-2 @WB-2.1.1 "Create PO" on low-stock alerts, Purchase orders tab in the approval inbox, PO approval value in settings
  - Implements: REQ-038, TS-025 (steps 3, 4, 6); Uses API: createPurchaseOrderFromAlert, listPurchaseOrders (`approval=pending`), approvePurchaseOrder, rejectPurchaseOrder, getCompanySettings, updateCompanySettings
  - Behaviour: on `/alerts` and the dashboard low-stock widget, each open low-stock row gets "Create PO" (with `purchase_orders:create`); 201 or 200 opens the draft; `supplier-required` opens a supplier picker and retries with `supplierId`. `/approvals` gains tabs "Stock" (unchanged) and "Purchase orders" (pending POs: number, supplier, total, requester; Approve/Reject); the menu badge adds both counts. Company settings (Company Admin): "Purchase order approval value" (empty = the stock approval value, shown as hint).
  - Done when: UI-T-090 passes and the Playwright journey `@WB-2.1.1 low-stock alert to approved purchase order` passes.
- UI-068 [IMPLEMENTED 2026-12-14 12:30] @PH-2 @WB-2.1.2 Receive goods form (barcode scan), GRN view and GRN list
  - Implements: REQ-079, TS-026; Uses API: getPurchaseOrder, createGoodsReceipt, getGoodsReceipt, listGoodsReceipts, uploadFile (`delivery-photo`), addGoodsReceiptPhotos, getFile
  - Behaviour: route `/purchasing/orders/:purchaseOrderId/receive` (`goods_receipts:create`): lines of the PO with open quantity; "Scan or type code" field (USB scanner acts as keyboard + Enter) matches barcode, SKU or code to a line and focuses its quantity ("No line for this code" otherwise); per line quantity (≤ open, checked before sending; server `receipt-exceeds-open-quantity` shown on the line with the open amount), split into several batches/lots, holding fields by kind (batch: number, manufactured, expiry*, MRP, selling; lot: number, expiry); received on, challan number, notes, up to 10 photos (2 MB checked first). Success opens the GRN view `/purchasing/receipts/:goodsReceiptId` (lines with holding numbers and costs, photos as thumbnails through the blob helper, "Add photos"); `/purchasing/receipts` list (number, PO, supplier, date, billed badge). PO view shows the GRNs of the PO.
  - Done when: UI-T-091 and UI-T-092 pass and the Playwright journey `@WB-2.1.2 partial then full receipt of a purchase order` passes.
- UI-069 [IMPLEMENTED 2026-12-14 15:45] @PH-2 @WB-2.1.3 Purchase bill list, form (on a GRN or direct) and view
  - Implements: REQ-039, TS-027; Uses API: listPurchaseBills, createPurchaseBill, getPurchaseBill, getGoodsReceiptBillDraft, setPurchaseBillAttachment, uploadFile (`purchase-bill`), getFile, listSuppliers, listStockItems, listTaxRates, listGoodsReceipts
  - Behaviour: routes `/purchasing/bills`, `/purchasing/bills/new?goodsReceiptId=`, `/purchasing/bills/:purchaseBillId`. List: own number, supplier bill number, supplier, date, due date, total, outstanding, Open/Paid filter. Form: supplier*, supplier bill number* (`bill-number-taken` on the field), bill date*, "Against goods receipt" picker (prefills lines from the bill draft: quantity ≤ unbilled, rate = PO rate editable) or direct lines (item, holding fields as UI-068), discount, GST rate per line, freight and other charges each with a GST rate, round-off; CGST + SGST or IGST columns from the supplier's state; attachment (image 2 MB or PDF 5 MB). A note "Stock is added from the goods receipt; this bill records price and tax" on GRN bills, "Each line creates a new lot or batch" on direct bills. View: stored rates and amounts, attachment (image preview or PDF download), payments and debit notes once WB-2.1.4 exists.
  - Done when: UI-T-093 and UI-T-094 pass and the Playwright journey `@WB-2.1.3 bill on a receipt and a direct bill` passes.
- UI-070 [IMPLEMENTED 2026-12-16 10:00] @PH-2 @WB-2.1.4 Purchase return (debit note) form and list
  - Implements: REQ-040, REQ-079, TS-028; Uses API: getPurchaseBill, createDebitNote, listDebitNotes, getDebitNote
  - Behaviour: "Return goods" on the bill view (`purchase_returns:create`): bill lines with holding number, billed, returned, quantity to return, reason*; tax reversal shown as estimate; `insufficient-stock` → "Only 3 kg left in lot L-261214-1" on the line; `return-exceeds-billed` on the line. Route `/purchasing/returns` list and detail.
  - Done when: UI-T-095 passes.
- UI-071 [IMPLEMENTED 2026-12-16 10:00] @PH-2 @WB-2.1.4 Supplier payment form with allocation, payment list
  - Implements: REQ-040, TS-028; Uses API: createSupplierPayment, listSupplierPayments, getSupplierPayment, allocateSupplierPayment, listPurchaseBills (`status=open`)
  - Behaviour: route `/purchasing/payments` (`supplier_payments:view`), "Record payment" (`supplier_payments:create`): supplier*, date, amount*, mode* (Cash, UPI, Card, Bank, Cheque), reference, note, open bills of the supplier with outstanding and an amount per bill ("Allocate oldest first" button), unallocated remainder shown as "Advance"; payment detail with "Settle bills from advance". Allocation errors on the row.
  - Done when: UI-T-096 passes.
- UI-072 [IMPLEMENTED 2026-12-16 10:00] @PH-2 @WB-2.1.4 Supplier ledger, payable ageing, bill print/PDF
  - Implements: REQ-040, TS-028; Uses API: getSupplierLedger, getPayableAgeing, getPurchaseBillPdf
  - Behaviour: "Ledger" tab on the supplier page `/masters/suppliers/:supplierId?tab=ledger` (`supplier_payments:view`): date range (default 30 days), opening balance, rows (date, document, number, reference, debit, credit, running balance; numbers link to the document), closing balance. Route `/purchasing/ageing`: as-of date, buckets per supplier, totals row, unallocated credit column. Bill view "Download PDF" through `lib/download.ts`.
  - Done when: UI-T-097 passes and the Playwright journey `@WB-2.1.4 partial payment, advance and a purchase return` passes.
- UI-073 [IMPLEMENTED 2026-12-16 11:30] @PH-2 @WB-2.1.5 Milestone integration: journey J-9, axe and Hallmark on the purchasing screens
  - Implements: REQ-038, REQ-039, REQ-040, REQ-079, TS-029
  - Behaviour: menu entries of section 2; J-9 as in section 6, mocked (`@MS-2.1`) and live on a throwaway database.
  - Done when: UI-T-098 passes; axe has no serious or critical finding on the purchasing screens in light and dark at 375 and 1280 px; Hallmark has no Floor finding.

### MS-2.2 Sales invoicing (PH-2, full detail written 2026-12-17 09:00, waiting for G2)
Every item: app admin; conventions of the MS-2.1 section apply unchanged (states loading/empty/error/success/403, `version` on edits, Zod from the contract, MSW handlers with original dummy data, `@WB-2.2.x` browser tests, one `Idempotency-Key` per submission reused only for a retry of the same values, quantities by the unit's decimals, money in en-IN format). **No client tax formula:** the invoice form shows the server's `previewSalesInvoice` result (debounced 400 ms, labelled "Preview"), and saved figures come from the create response. No UI-first prototype or design freeze exists for these screens (`docs/phases.md`); they reuse the purchasing screen layouts and shared components. New feature folder `sales`. DES-013, DES-014 on every item; status and type badges (Issued, Cancelled, B2B, B2C, Open, Closed, Accepted, Conflict, Rejected) carry text, not colour alone.

- UI-074 [IMPLEMENTED 2026-12-17 14:00] @PH-2 @WB-2.2.1 Customers: list, form and quick add from the invoice form
  - Implements: REQ-041, REQ-085, TS-030 (step 1); Uses API: listCustomers, createCustomer, getCustomer, updateCustomer, listGstStates
  - Behaviour: routes `/sales/customers`, `/sales/customers/new`, `/sales/customers/:customerId` (`customers:view`, create/edit per action). List: name, mobile, GSTIN, state, type, active, balance (from WB-2.2.3); search, type filter. Form: name*, mobile, email, GSTIN (client format and checksum check, server decides; state filled from the GSTIN and locked), state* (when no GSTIN), billing address, "Ship to a different address" (address + state*), type, payment terms (days), active (edit). Quick add: a dialog with the same form opened from the invoice form's customer picker; the new customer is selected on success. Note on the page: "More customer details arrive with the customer master."
  - Done when: UI-T-102 passes.
- UI-075 [IMPLEMENTED 2026-12-17 14:00] @PH-2 @WB-2.2.1 Sales invoice list
  - Implements: REQ-041, REQ-042, TS-030 (step 8); Uses API: listSalesInvoices, listCustomers
  - Behaviour: route `/sales/invoices` (`sales_invoices:view`); table number, date, buyer, bill type, B2B/B2C badge, status badge, total, outstanding (from WB-2.2.3), due date; filters date range, customer, bill type, type, status (All, Issued, Cancelled; Open and Paid from WB-2.2.3), number or buyer search; New invoice (`sales_invoices:create`). Empty "No invoices yet" with New. Turnover card from WB-2.2.3 (UI-080).
  - Done when: UI-T-099 passes.
- UI-076 [IMPLEMENTED 2026-12-17 14:00] @PH-2 @WB-2.2.1 Sales invoice form (scan or search, FEFO batch, server preview, B2B/B2C)
  - Implements: REQ-041, REQ-042, REQ-043, REQ-085, REQ-146, TS-030 (steps 2 to 6); Uses API: listSellableProducts, previewSalesInvoice, createSalesInvoice, listCustomers, createCustomer, listGstStates (charge GST rates come from the preview's `gstRates`, so no `tax:view` is needed)
  - Behaviour: route `/sales/invoices/new` (`sales_invoices:create`; `?deliveryChallanId=` from WB-2.2.4). Header: bill type* (Cash default, Credit, Wholesale, Retail, Exhibition sale, Online order), date (today), customer picker (needs `customers:view`; without it or for walk-in: "Walk-in buyer" name and mobile; credit and wholesale ask for a customer), GSTIN for this sale (with a customer), "Ship to" (address + state), place of supply (shown from the preview with its source, "Change" opens a state select), invoice type shown as "B2B (suggested from GSTIN)" with a B2B/B2C switch (B2B disabled without a GSTIN, OQ-76). Lines: "Scan or search product" (USB scanner as keyboard + Enter: exact barcode adds the product with quantity 1 or adds 1 to its line; text opens the search list with sellable quantity and first batch), quantity, rate (pre-filled from the preview, editable), discount (amount, with a % helper that converts), batch (FEFO batch pre-selected from the preview with number and expiry; "Choose batch" lists non-expired batches; a split shows the parts under the line), GST % and HSN read-only. Up to three charges (label, amount, GST rate). Transport details (collapsed). Preview panel: taxable, CGST + SGST or IGST, charges, round-off, total, amount in words; line problems from the preview shown on the line (`insufficient-stock`: "Only 2 left", `batch-expired`, `price-above-mrp`: "Above MRP ₹118.00"). Save sends one key; 201 opens the invoice view; server 422 codes mapped to the line through `lineIndex` or to the field; 409 `stock-busy` retries with the same key; network error: "Not sure it was saved. Check the invoice list before trying again" with a retry that reuses the key.
  - Done when: UI-T-100 passes and the Playwright journey `@WB-2.2.1 walk-in cash bill and a B2B credit invoice` passes.
- UI-077 [IMPLEMENTED 2026-12-17 14:00] @PH-2 @WB-2.2.1 Sales invoice view and cancel
  - Implements: REQ-041, REQ-042, TS-030 (steps 7, 8); Uses API: getSalesInvoice, cancelSalesInvoice
  - Behaviour: route `/sales/invoices/:salesInvoiceId`; header (number, date, bill type, B2B/B2C, status, place of supply and supply type, buyer and seller blocks, due date), lines grouped by request line with batch, expiry, HSN, stored rates and amounts, charges, totals, round-off, amount in words, created time (and "Created on device" with `provisionalNumber` for synced invoices, WB-2.2.3). "Cancel invoice" (`sales_invoices:edit`, only shown on the invoice date with nothing received): confirm dialog with reason* (3–500); `invoice-not-cancellable` shows its `detail`; `conflict-version` reloads. Cancelled invoices show a "Cancelled" banner with reason and time. Print, PDF and share actions from WB-2.2.2 (UI-078), receipts (UI-079), returns (UI-081).
  - Done when: UI-T-101 passes.
- UI-078 [IMPLEMENTED 2026-12-17 22:00] @PH-2 @WB-2.2.2 Print, PDF, share (link, WhatsApp, SMS, email) and invoice settings
  - Implements: REQ-042, TS-031; Uses API: getSalesInvoicePdf, createInvoiceShareLink, listInvoiceShareLinks, revokeInvoiceShareLink, emailSalesInvoice, getCompanySettings, updateCompanySettings
  - Behaviour: on the invoice view: "Print / PDF" menu (A4, Thermal 80 mm; default from settings) → blob download through `lib/download.ts` and, for Print, the blob opened in a new tab for the browser's print dialog (object URL revoked after use). "Share" dialog: tabs Link (create → shows the link with Copy, expiry select 1/7/30 days), WhatsApp (mobile pre-filled from the buyer, "Open WhatsApp" opens `whatsappUrl` in a new tab with `noopener`), SMS (`smsUri`; on a desktop browser the dialog says "Open this on a phone or copy the message" with Copy message), Email (to pre-filled, Send; 202 `sent=false` → "The email could not be sent; copy the link instead"; 429 → "Daily email limit reached"). The token is shown only in this dialog and never stored in the cache or URL. "Shared links" list (channel, recipient masked, created, expires, opens, Revoke with confirm). Company settings page (Company Admin): "Invoice terms" (textarea, 1,000), "UPI ID for payment QR", "Print bank details on invoices" switch, next to the existing template and prefix fields.
  - Done when: UI-T-103 and UI-T-104 pass and the Playwright journey `@WB-2.2.2 print, download and share an invoice` passes.
- UI-079 [IMPLEMENTED 2026-12-18 20:00] @PH-2 @WB-2.2.3 Receipts: form with allocation, list, settle from advance; payment mode on cash bills
  - Implements: REQ-044, TS-032 (steps 1 to 3); Uses API: createCustomerReceipt, listCustomerReceipts, getCustomerReceipt, allocateCustomerReceipt, listSalesInvoices (`status=open`), createSalesInvoice (`payment`)
  - Behaviour: route `/sales/receipts[/:customerReceiptId]` (`customer_receipts:view`), "Record payment" (`customer_receipts:create`, also from the invoice view and the customer page with the customer pre-filled): customer*, date, amount*, mode* (Cash, UPI, Card, Bank, Cheque), reference, note, open invoices of the customer with outstanding and an amount per invoice ("Allocate oldest first"), the rest shown as "Advance after saving (estimate)"; receipt detail with "Settle invoices from advance". Allocation errors on the row. Invoice form: with bill type Cash a "Paid by" select (Cash default) and reference; the view shows the automatic receipt.
  - Done when: UI-T-105 passes.
- UI-080 [IMPLEMENTED 2026-12-18 20:00] @PH-2 @WB-2.2.3 Customer ledger, receivable ageing, turnover, synced-invoice times
  - Implements: REQ-044, REQ-146, TS-032 (steps 5 to 7, 9); Uses API: getCustomerLedger, getReceivableAgeing, getSalesTurnover, getSalesInvoice
  - Behaviour: "Ledger" tab on `/sales/customers/:customerId?tab=ledger` (`customer_receipts:view`): date range (default 30 days), opening balance, rows (date, document, number, mode, debit, credit, running balance; numbers link to the document; cancelled invoices marked), closing balance. Route `/sales/ageing`: as-of date, buckets per customer, totals row, unallocated credit column. Turnover card on `/sales/invoices` (`sales_invoices:view`): "Turnover this financial year (without GST)" with B2B, B2C and total, month list on expand. Invoice view shows "Created on device <time>" and "Synced <server time>" for `source = sync`.
  - Done when: UI-T-106 passes and the Playwright journey `@WB-2.2.3 part payment, advance and the customer ledger` passes.
- UI-081 [IMPLEMENTED 2026-12-19 12:00] @PH-2 @WB-2.2.4 Credit note (sales return) form, list and view
  - Implements: REQ-045, TS-033 (step 1); Uses API: getSalesInvoice, createCreditNote, listCreditNotes, getCreditNote, getCreditNotePdf
  - Behaviour: "Return goods" on the invoice view (`sales_returns:create`, issued invoices): invoice lines with batch, sold, returned, quantity to return, "Put back in stock" checkbox (default on; off = damaged), reason*; the note states "B2B/B2C as the invoice" and the reversal comes from the server response (no client estimate beyond quantity × stored taxable per unit, labelled estimate); `return-exceeds-sold` on the line. Routes `/sales/credit-notes[/:creditNoteId]` list (number, invoice, buyer, type, date, total) and view with PDF download.
  - Done when: UI-T-107 passes.
- UI-082 [IMPLEMENTED 2026-12-19 12:00] @PH-2 @WB-2.2.4 Delivery challans: form, list, view, invoice sold units, return unsold
  - Implements: REQ-088, TS-033 (steps 2 to 4); Uses API: createDeliveryChallan, listDeliveryChallans, getDeliveryChallan, returnDeliveryChallanStock, getDeliveryChallanPdf, listSellableProducts, listCustomers, createSalesInvoice, previewSalesInvoice
  - Behaviour: routes `/sales/challans`, `/sales/challans/new`, `/sales/challans/:deliveryChallanId` (`delivery_challans:view`, create/edit per action). Form: purpose* (Exhibition, On approval, Other), date, customer or consignee name* and address, product lines like UI-076 (FEFO batch, no tax, value shown "for information"). View: lines with sent, invoiced, returned, open; "Invoice sold units" opens the invoice form with `deliveryChallanId` and open lines (quantity ≤ open; stock note "Stock already left with the challan"); "Return unsold" dialog (quantity per line ≤ open); invoices of the challan; PDF; status Open/Closed.
  - Done when: UI-T-108 passes and the Playwright journey `@WB-2.2.4 credit note and a challan invoiced in part` passes.
- UI-083 [IMPLEMENTED 2026-12-19 12:00] @PH-2 @WB-2.2.4 Sales tax summary (B2B and B2C)
  - Implements: REQ-045, TS-033 (step 5); Uses API: getSalesTaxSummary
  - Behaviour: route `/sales/tax-summary` (`sales_invoices:view`): month picker (default last month) or custom range; table with rows B2B and B2C, column groups Invoices, Credit notes, Net (count, taxable, CGST, SGST, IGST, total), total row, cancelled count; horizontal scroll on phones with the first column sticky.
  - Done when: UI-T-109 passes.
- UI-084 [NEW 2026-12-17 09:00] @PH-2 @WB-2.2.5 Milestone integration: journey J-10, axe and Hallmark on the sales screens
  - Implements: REQ-041 to REQ-045, REQ-088, REQ-146, TS-034
  - Behaviour: menu entries of section 2; J-10 as in section 6, mocked (`@MS-2.2`) and live on a throwaway database; `e2e/sales-a11y.spec.ts` over every sales screen with data.
  - Done when: UI-T-110 passes; axe has no serious or critical finding on the sales screens in light and dark at 375 and 1280 px; Hallmark has no Floor finding.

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
| Company settings | `/settings/company?tab=` | Company Admin | UI-033 |
| Master Configuration | `/settings/master-configuration` | Company Admin | UI-034 |
| Tax settings | `/settings/tax?tab=` | `tax:view` (save: Company Admin) | UI-040, UI-058 |
| Categories, Brands, Units | `/masters/categories`, `/masters/brands`, `/masters/units` | `<entity>:view` (per action) | UI-036, UI-037, UI-038 |
| Suppliers | `/masters/suppliers`, `/masters/suppliers/new`, `/masters/suppliers/:supplierId` | `suppliers:view` (per action) | UI-039 |
| Import wizard | `/imports/new?entity=`, `/imports/:jobId` | `<entity>:create` | UI-041 |
| Products | `/products`, `/products/new`, `/products/:productId` | `products:view` (per action) | UI-044, UI-045, UI-055 |
| Stock | `/stock?type=`, `/stock/:stockItemId`, `/stock/opening?stockItemId=`, `/stock/adjustments`, `/stock/wastage`, `/stock/expiry`, `/stock/valuation` | `stock:view` (opening `stock:create`, adjust and wastage `stock:edit`) | UI-046, UI-047, UI-049, UI-052 to UI-054 |
| Approvals | `/approvals` | Company Admin | UI-048 |
| Raw materials, Packing, Labels | `/raw-materials`, `/packing-items`, `/labels` | `<module>:view` (per action) | UI-050 to UI-052 |
| Alerts | `/alerts` | `alerts:view` (acknowledge `alerts:edit`) | UI-053 |
| Purchase orders (PH-2) | `/purchasing/orders`, `/purchasing/orders/new`, `/purchasing/orders/:purchaseOrderId`, `/purchasing/orders/:purchaseOrderId/receive` | `purchase_orders:view` (create/edit per action; approve Company Admin; receive `goods_receipts:create`) | UI-065, UI-066, UI-068 |
| Goods receipts, Bills, Returns, Payments, Ageing (PH-2) | `/purchasing/receipts[/:goodsReceiptId]`, `/purchasing/bills[/new, /:purchaseBillId]`, `/purchasing/returns[/:debitNoteId]`, `/purchasing/payments[/:supplierPaymentId]`, `/purchasing/ageing` | `goods_receipts:view`, `purchase_bills:view`, `purchase_returns:view`, `supplier_payments:view` (create per action) | UI-068 to UI-072 |
| Sales invoices (PH-2) | `/sales/invoices`, `/sales/invoices/new[?deliveryChallanId=]`, `/sales/invoices/:salesInvoiceId` | `sales_invoices:view` (create, cancel `edit`, share `create` per action) | UI-075 to UI-078 |
| Customers (PH-2) | `/sales/customers[/new, /:customerId[?tab=ledger]]` | `customers:view` (create/edit per action; ledger `customer_receipts:view`) | UI-074, UI-080 |
| Receipts, Ageing, Credit notes, Challans, Tax summary (PH-2) | `/sales/receipts[/:customerReceiptId]`, `/sales/ageing`, `/sales/credit-notes[/:creditNoteId]`, `/sales/challans[/new, /:deliveryChallanId]`, `/sales/tax-summary` | `customer_receipts:view`, `sales_returns:view`, `delivery_challans:view`, `sales_invoices:view` (create/edit per action) | UI-079 to UI-083 |


Menu order (Company users): Dashboard, Sales (PH-2: Invoices, Customers, Receipts, Ageing, Credit notes, Challans, Tax summary; each by its `view` permission), Products, Stock (Stock on hand, Adjustments, Wastage, Expiry, Valuation), Purchasing (PH-2: Orders, Receipts, Bills, Returns, Payments, Ageing; each by its `view` permission), Approvals (Company Admin, with the pending count), Alerts, Raw materials, Packing, Labels, Masters (Categories, Brands, Units, Suppliers; each by its `view` permission), Staff, Roles, Settings (Company, Master Configuration, Subscription: Company Admin; Tax: `tax:view`). Super Admin: Platform dashboard, Companies, Plans, Billing, Global categories, Announcements, Company Admin roles, Activity log, Settings.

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
- UI-REV-019 From MS-1.3: secret inputs (feature keys, bank account number) are write-only: `type=password`, `autocomplete=off`, never pre-filled, cleared from form state after the request, never written to the query cache, logs or the URL (SEC-UI-008).
- UI-REV-020 Text from imported files and exports (cells, row errors, file names) is rendered as text; downloads go through `lib/download.ts` (blob URL revoked after use); polling stops on unmount and on a final status (SEC-UI-002, SEC-UI-008).
- UI-REV-021 From MS-1.4: stock postings and approvals send one `Idempotency-Key` per submission, reused only for a retry of the same values; no optimistic stock updates (results come from the response); quantities use the unit's decimals; images and design files load through the authenticated blob helper with the object URL revoked; product and compliance text rendered as text (SEC-UI-009).
- UI-REV-022 Approval and alert controls follow `usePermission` and the role kind from `/me` (Company Admin for approvals), never role names; hiding them is UX only (SEC-UI-003, SEC-BE-020).
- UI-REV-023 From MS-2.1: purchasing forms send one `Idempotency-Key` per submission (GRN, bill, debit note, payment, allocation, submit, approve); tax and totals shown before save are labelled estimates and replaced by the server's stored figures; amounts never computed for posting on the client; supplier, bill and note text and attachment names rendered as text; attachments and photos through the blob helper and `lib/download.ts` (SEC-UI-010, UI-REV-021).
- UI-REV-024 From MS-2.2: no tax, place-of-supply, B2B/B2C or total formula in the client (figures come from `previewSalesInvoice` or the saved invoice; the only client arithmetic is the labelled receipt and return estimates); one `Idempotency-Key` per submission (invoice, cancel, email, receipt, allocation, credit note, challan, challan return); server errors mapped to lines by `lineIndex`, never by item name; share tokens and URLs shown only in the share dialog, never cached, logged or put in the app's URL; `wa.me` and `sms:` links opened with `noopener`; buyer, customer and note text rendered as text; PDFs through `lib/download.ts` with object URLs revoked (SEC-UI-011).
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
| UI-T-034 | SettingsTabs | stock rules tab; staff user opens `/settings/company` | FEFO and no-negative shown read-only, no input (AC REQ-059 #1); 403 page | UI-033 |
| UI-T-035 | MasterConfiguration | WhatsApp on without keys (MSW `keys-needed`); staff user | "Keys needed" badge, inactive (AC WB-1.3.1 #1); 403 page and no menu entry (AC REQ-060 #3) | UI-034 |
| UI-T-036 | SubscriptionPage | 3 of 5 staff; no limit; no subscription | "Staff 3 of 5" and renewal date (AC REQ-059 #2); "Unlimited"; empty state | UI-035 |
| UI-T-037 | Categories | global row | "Global" badge, no edit or delete action (AC WB-1.3.2 #1) | UI-036 |
| UI-T-038 | Brands | duplicate name 409 `brand-name-taken`; delete | field error; confirmation then row removed | UI-037 |
| UI-T-039 | Units | 1 box = 12 pcs, check 2 box → pcs; MSW 422 `unit-in-use` | "2 box = 24 pcs" (AC WB-1.3.1 #3); message, row kept | UI-038 |
| UI-T-040 | SupplierForm | invalid GSTIN | field error on blur, nothing sent (AC REQ-085 #1) | UI-039 |
| UI-T-041 | TaxDefaultDialog | change default 12% → 18% | confirmation shows old → new and the notice; payload has the new rate and `version`; `productsUpdated` shown (AC WB-1.3.3 #1 at UI level; picker tested in WB-1.4.1) | UI-058 |
| UI-T-042 | ImportWizard | preview with one invalid row; confirm; confirm clicked twice | invalid row marked with its error, others valid (AC WB-1.3.3 #3); one request with one `Idempotency-Key`, button disabled after success (#4) | UI-041 |
| UI-T-043 | ExportButton | without / with `suppliers:export`; MSW `export-too-large` | hidden; blob download with the server file name; message | UI-042 |
| UI-T-044 | Journey J-7 | company setup from zero | passes | UI-043 |
| UI-T-067 | SettingsTabs | GSTIN and PAN; saved bank number; replace it; IFSC "ABCD1234567"; logo upload | read-only text; "Saved, ends in 4321", empty input; field cleared after save; field error; preview shown | UI-033 |
| UI-T-068 | MasterConfiguration sheet | save keys; reopen sheet; `not-in-plan` row; `editable=false` row; `secretStoreConfigured=false` | inputs empty, last 4 shown, nothing secret in the query cache; "Not in your plan", switch disabled while off, one already on can be switched off; link to Tax settings; secret inputs disabled with notice | UI-034 |
| UI-T-069 | CategoryForm | parent = global Food; child row; MSW 409 `category-name-taken`; MSW `category-in-use` on delete | allowed; compliance profile shown read-only (inherited); field error; message | UI-036 |
| UI-T-070 | SupplierForm | valid GSTIN 24…; clear GSTIN; MSW 409 `supplier-gstin-taken` | state set to Gujarat and locked; state editable; field error on GSTIN | UI-039 |
| UI-T-071 | TaxSettings | pick 12%; save; reopen; staff with `tax:view` | 6 / 6 / 12 filled (AC REQ-062 #1); same values after reopen (AC WB-1.3.2 #2); read-only form | UI-040 |
| UI-T-072 | ImportWizard flow | status `validating` → `preview` (fake timers); fix a row; re-validate; MSW 422 `template-mismatch`; leave page | polling stops at preview; row valid; job reloaded; message on upload; no request after unmount | UI-041 |
| UI-T-073 | RateHistory | two changes; empty | newest first with who and when (AC REQ-062 #3); empty state | UI-058 |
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
| UI-T-074 | ProductForm tax | defaults configured / not configured; switch off "Use company default" and pick 18%; non-taxable type; staff user | default rates shown read-only; notice and own rate required; 9 / 9 / 18 sent with `taxOnDefault=false`; rate fields hidden; same behaviour (getProductDefaults, not getCompanyTaxDefaults) | UI-045 |
| UI-T-075 | ProductForm compliance | category Food, then Packaged, then Other; FSSAI licence missing; MSW 400 on `compliance.ingredients` | FSSAI + Legal Metrology fields required, then LM only, then "No compliance fields" (AC REQ-083 #2); warning shown, save allowed; field error on Ingredients | UI-045 |
| UI-T-076 | ProductImages | 3 MB file; 9th image; reorder; MSW 413 | refused before sending with "Up to 2 MB"; add disabled at 8; order sent to setProductImages with `version`; message with the limit (AC REQ-126 #1) | UI-045 |
| UI-T-077 | ProductImport | preview with a row missing HSN | row invalid with the error on HSN (AC WB-1.4.1 #4) | UI-059 |
| UI-T-078 | ApplyDefaultDialog | select 2 products; MSW `tax-defaults-not-set` | one request with both ids and a key; "2 products updated"; action disabled with notice | UI-064 |
| UI-T-079 | OpeningStockForm rules | expiry before manufacturing; 1.5 for pcs; MSW `opening-stock-closed`; retry after a network error | field error; field error; notice with link; same `Idempotency-Key` resent | UI-046 |
| UI-T-080 | ApprovalInbox detail | reject without note; MSW 409 `approval-already-decided`; staff opens `/approvals` | field error; list reloaded with a message; 403 page | UI-048 |
| UI-T-081 | StockLedger | date range of 31 days; next page; source filter | request carries `from`/`to`; page 2 requested; filtered rows with signed quantities and balance | UI-049 |
| UI-T-082 | AdjustmentForm retry | MSW 409 `stock-busy` then 201; change quantity after the 409 | retry sends the same key; a new key after the change | UI-047 |
| UI-T-083 | Stock masters forms | raw material code taken; label exists; label design PDF; stock-in pre-fill | field errors from 409s; PDF accepted, shown as a download; unit cost = standard price | UI-050, UI-052 |
| UI-T-084 | ExpiryView | within 15 days with one expired lot | expired row marked "Expired" with text, sorted by date | UI-053 |
| UI-T-085 | ThresholdsDialog | minimum 2.5 for pcs; save | field error; `version` sent; below-minimum badge updates from the response | UI-053 |
| UI-T-086 | Approval notifications (CHG-103) | MSW: one unread `approval-requested` and one `approval-decided` (rejected); open each; preferences without rows; switch "Approval decisions" on; open `/stock/adjustments?status=rejected`; `?status=bogus` | both listed with title and body, unread count 2 → read on open; links go to `/approvals` and `/stock/adjustments?status=rejected`; preferences list "Approval requests" on and "Approval decisions" off, PUT sends `{type: approval-decided, email: true}`; the list opens filtered on Rejected; bogus shows All statuses (AC REQ-026 #3) | UI-022, UI-047 |
| UI-T-087 | PurchaseOrderList (WB-2.1.1) | MSW page with each status; status and supplier filter; empty list; staff without `purchase_orders:create` | badges with text; request carries filters; empty state with New; no New button | UI-065 |
| UI-T-088 | PurchaseOrderForm (WB-2.1.1) | supplier in another state; finished-goods line pre-fills 12 %; expected before order date; same item twice; MSW 422 `rate-not-in-tax-master` | IGST column shown; rate pre-filled; field error; field error; error on the line's rate | UI-066 |
| UI-T-089 | PurchaseOrderView actions (WB-2.1.1) | submit → MSW 202; submit → 200; Company Admin approves; rejects without note / with note; MSW 409 `approval-already-decided`; cancel with `po-not-cancellable` | "Sent for approval" and Waiting badge (AC WB-2.1.1 #1); Approved (AC #2); Approved; field error / Rejected banner; reloaded with message; error toast, status unchanged | UI-066 |
| UI-T-090 | Alert to PO, approvals tab, setting (WB-2.1.1) | "Create PO" on a low-stock alert → 201; again → 200; MSW `supplier-required`; Approvals "Purchase orders" tab; staff opens `/approvals`; save PO approval value empty | draft opened with item and supplier (AC #3); same draft opened; supplier picker then retry with `supplierId`; pending POs listed and approvable; 403 page; `poApprovalValue: null` sent | UI-067 |
| UI-T-091 | ReceiveForm (WB-2.1.2) | open 40, enter 41; scan a barcode of line 2; unknown code; split one line into two batches; finished goods without expiry; MSW 409 `stock-busy` then 201 | field error before sending; line 2 focused; "No line for this code"; two holding rows summed against open; field error; retry with the same key, then GRN view | UI-068 |
| UI-T-092 | GRN view and photos (WB-2.1.2) | GRN with 2 photos; add a 3 MB photo; MSW 422 `too-many-photos`; PO view after a partial receipt | thumbnails via blob URLs (revoked); 2 MB message without request; error shown; 60 received, 40 open, Partly received (AC WB-2.1.2 #1) | UI-068 |
| UI-T-093 | BillForm (WB-2.1.3) | from a GRN: lines prefilled, quantity above unbilled; direct line on a finished good without expiry; supplier in another state; MSW 409 `bill-number-taken`; freight with 18 %; attachment PDF 6 MB | field error; field error; IGST columns (AC WB-2.1.3 #3 display); error on the supplier bill number (AC #5); estimate includes freight tax; size message without request | UI-069 |
| UI-T-094 | Bill list and view (WB-2.1.3) | Open filter; view with stored rates 12 % after the product changed (MSW); PDF attachment; image attachment | request `status=open`; 12 % shown (AC #4 display); download link; preview through blob | UI-069 |
| UI-T-095 | DebitNoteForm (WB-2.1.4) | return 5 of a lot; MSW 422 `insufficient-stock` with available 3; return above billed; reason missing | 201, bill view shows the note and reduced outstanding (AC WB-2.1.4 #2 display); line error "Only 3 … left" (AC #3); line error; field error | UI-070 |
| UI-T-096 | PaymentForm (WB-2.1.4) | bill 10,000, pay 4,000 allocated; pay 5,000 with no allocation; "Settle bills from advance" 3,000; allocation above outstanding (MSW 422); retry after a network error | outstanding 6,000 shown after save (AC #1); "Advance 5,000"; outstanding 0 and advance 2,000 (AC #4); row error; same key resent | UI-071 |
| UI-T-097 | Ledger, ageing, PDF (WB-2.1.4) | ledger with opening balance and 3 rows; range of 367 days; ageing as of a date; Download PDF | running balance as served, links to documents; validation message; buckets and totals row; blob download via `lib/download.ts`, URL revoked | UI-072 |
| UI-T-098 | J-9 purchasing journey (WB-2.1.5) | journey J-9, mocked `@MS-2.1` and live | every step passes; axe clean | UI-073 |
| UI-T-099 | SalesInvoiceList (WB-2.2.1) | MSW page with issued and cancelled, B2B and B2C; filters; empty; staff without `sales_invoices:create` | badges with text; request carries filters; empty state with New; no New button | UI-075 |
| UI-T-100 | SalesInvoiceForm (WB-2.2.1) | scan an exact barcode twice; preview with two batches (10 Jan first); preview split 10 + 5; buyer GSTIN of another state; switch to B2C; B2B without GSTIN; credit bill without customer; MSW 422 `insufficient-stock` `lineIndex` 1; `price-above-mrp` in the preview; 409 `stock-busy` then 201; network error | one line quantity 2; 10 Jan batch shown as selected (AC WB-2.2.1 #1 display); two parts under the line; "B2B (suggested from GSTIN)" and IGST columns (AC #4, #5 display); B2C sent; switch disabled; customer field error; message on line 2 "Only 2 left" (AC #3 display); line error before save; same key resent then view opens; "Not sure it was saved" with retry reusing the key | UI-076 |
| UI-T-101 | SalesInvoiceView and cancel (WB-2.2.1) | issued invoice with a split line and charges; cancel without reason; cancel with reason → 200; MSW 422 `invoice-not-cancellable`; invoice dated yesterday | grouped lines, stored rates, round-off, amount in words; field error; Cancelled banner; detail shown; no Cancel button | UI-077 |
| UI-T-102 | Customers (WB-2.2.1) | GSTIN 27… entered; invalid checksum; quick add from the invoice form; ship-to without state; staff without `customers:create` | state set to 27 and locked; field error before sending; new customer selected in the form; field error; no New or quick add | UI-074 |
| UI-T-103 | Print and PDF (WB-2.2.2) | Download A4; Thermal; Print; settings save terms, UPI ID (invalid then valid), bank switch | blob download via `lib/download.ts` with `format=a4` / `thermal`, URL revoked; print tab opened with the blob; field error then saved | UI-078 |
| UI-T-104 | Share dialog (WB-2.2.2) | create link (30 days) and Copy; WhatsApp with the buyer's mobile; SMS on desktop; email → 202 sent=true / sent=false / 429; revoke; reopen the dialog | link shown once and copied, not in the query cache; `window.open(whatsappUrl, '_blank', 'noopener')` (AC WB-2.2.2 #2 display); "Open this on a phone" with Copy message; success / "could not be sent" / limit message; row shows Revoked; no token visible in the list | UI-078 |
| UI-T-105 | ReceiptForm (WB-2.2.3) | invoice 5,000, receive 2,000 UPI allocated; 3,000 with no allocation; settle 2,000 from advance; allocation above outstanding (MSW 422); cash bill with Paid by Card | outstanding 3,000 shown after save (AC WB-2.2.3 #1 display); "Advance 3,000"; outstanding 0, advance 1,000 (AC #4); row error; `payment.mode = card` sent | UI-079 |
| UI-T-106 | Ledger, ageing, turnover, synced times (WB-2.2.3) | ledger with opening balance, a cancelled invoice and 3 rows; range of 367 days; ageing as of a date with 10 and 45 days overdue; turnover card; synced invoice view | running balance as served, cancelled marked; validation message; buckets 1–30 and 31–60 (AC #2 display); B2B, B2C, total; "Created on device" and "Synced" times (AC #7 display) | UI-080 |
| UI-T-107 | CreditNoteForm (WB-2.2.4) | B2B invoice, return 2 of line 1; untick "Put back in stock"; above sold − returned (MSW 422 `return-exceeds-sold`); reason missing | 201, invoice view shows the B2B note and reduced outstanding (AC WB-2.2.4 #1 display); `restock: false` sent; line error; field error | UI-081 |
| UI-T-108 | Challans (WB-2.2.4) | on-approval challan of 10; "Invoice sold units" with 6; 5 more than open; "Return unsold" 4; consignee missing without customer | 201, view Open with sent 10 (AC #4 display); invoice form with challan lines and the stock note, invoice covers 6 (AC #5 display); line error; Closed (AC #6 display); field error | UI-082 |
| UI-T-109 | Sales tax summary (WB-2.2.4) | month with B2B, B2C and a credit note (MSW); custom range of 367 days; 375 px | B2B and B2C rows apart with invoices, credit notes and net (AC #2 display); validation message; table scrolls, first column sticky | UI-083 |
| UI-T-110 | J-10 sales journey (WB-2.2.5) | journey J-10, mocked `@MS-2.2` and live; `e2e/sales-a11y.spec.ts` | every step passes; axe clean | UI-084 |

E2E journeys (Playwright, run by the tester; Mailpit API used for emailed links):
- J-1 (WB-1.1.1) Shell smoke: start page loads, menu opens on a phone viewport.
- J-2 (WB-1.1.2) Sign in with mobile → dashboard; log out; forgot → reset via Mailpit link → old password refused, new works; two browser contexts → log out from all devices → both signed out.
- J-3 (WB-1.1.3) Company Admin creates a role "Viewer" with `staff:view`, creates a staff user, staff sets password from the invite, signs in and sees only permitted menu items without create/edit controls; Company Admin deactivates the staff user → sign-in refused.
- J-4 (WB-1.1.4) Super Admin creates a company (invalid GSTIN refused, valid accepted, duplicate refused), creates its Company Admin, Admin sets password and signs in; Super Admin logs in as the company, edits a staff record, history shows the Super Admin and the company.
- J-5 (WB-1.1.5) MS-1.1 milestone journey: Super Admin creates company → Company Admin signs in → creates a staff role and user → staff sees only the permitted menu; plus axe and Hallmark audit.
- J-6 (WB-1.2.4) Super Admin creates a plan with 5 staff and assigns it; invoice issued and paid; the 6th staff user is refused; with the clock moved the company goes to grace (banner, reminder) and then suspended (sign-in refused); a recorded payment reactivates it. J-7 (WB-1.3.4) Company setup from zero including imports: the Super Admin creates a company with GSTIN 24… and a 5-staff plan; the Company Admin signs in, fills profile, bank (number then shown as last 4 only) and invoice settings; sees stock rules read-only; switches WhatsApp on without keys (inactive, "Keys needed"), adds keys (active, last 4); opens the subscription page ("Staff 0 of 5", then "Staff 1 of 5" after the staff user is added); sets tax defaults 12% (6 / 6 / 12) and reopens them; imports units (one unknown-unit row fixed, re-validated, confirmed twice with one result), categories under global Food, brands and suppliers from `docs/demo/data/MS-1.3/`; checks 2 box = 24 pcs; changes the default to 18% and sees it in the rate history; exports suppliers; a staff user is refused Master Configuration. Mocked version tagged `@WB-1.3.4`; live run on a throwaway database. J-8 (WB-1.4.4) Products and stock, the steps of TS-020 WB-1.4.4 step 1: tax defaults; a Food product with compliance fields and an image (MRP and HSN refusals first); product import with one row fixed; default change reaching only products on the default; opening stock of two batches; a staff reduction above the approval value approved by the Company Admin (FEFO batch used first); raw material stock-in at 50 and 60 (latest and average); 20 misprinted labels; minimum set and the alert job run (mocked: MSW state; live: the same job trigger and clock control J-6 uses) (low-stock and expiry alerts, dashboard widgets); valuation; 10 barcode labels printed; a `products:view` staff user sees no create, edit or delete. Mocked version tagged `@WB-1.4.4`; live run on a throwaway database.
- J-9 (WB-2.1.5, PH-2) Purchasing, the steps of TS-029: low-stock alert → "Create PO" → submit above the PO approval value (waiting) → Company Admin approves in the Purchase orders tab → receive 60 of 100 with a scanned barcode and a photo (partly received) → receive 40 (closed) → bill on the first GRN at a higher rate → direct bill for a raw material → partial payment → advance settled against the second bill → return 5 units → supplier ledger, ageing and bill PDF; a second company sees none of it. Mocked version tagged `@MS-2.1`; live run on a throwaway database.
- J-10 (WB-2.2.5, PH-2) Sales, the steps of TS-034: a sales role and two customers → walk-in cash bill by barcode scan (FEFO batch, receipt automatic) → B2B credit invoice to a customer in another state (B2B suggested, IGST) → A4 and thermal PDF, share link opened in a fresh browser context without sign-in, then revoked (link refused) → part payment by UPI and an advance settled → offline sync of three invoices posted through the API (one conflict shown) → credit note restocking the same batch → delivery challan on approval, invoice for part, return of the rest (closed) → customer ledger, receivable ageing, tax summary and turnover; a second company sees none of it. Mocked version tagged `@MS-2.2`; live run on a throwaway database.
- Batch browser journeys (MS-2.2, mocked, run by each batch's Done-when): `@WB-2.2.1` "walk-in cash bill and a B2B credit invoice" (`e2e/sales-invoices.spec.ts`); `@WB-2.2.2` "print, download and share an invoice" (`e2e/invoice-documents.spec.ts`); `@WB-2.2.3` "part payment, advance and the customer ledger" (`e2e/receivables.spec.ts`); `@WB-2.2.4` "credit note and a challan invoiced in part" (`e2e/returns-challans.spec.ts`).
- Batch browser journeys (MS-2.1, mocked, run by each batch's Done-when): `@WB-2.1.1` "low-stock alert to approved purchase order" (`e2e/purchase-orders.spec.ts`); `@WB-2.1.2` "partial then full receipt of a purchase order" (`e2e/goods-receipts.spec.ts`); `@WB-2.1.3` "bill on a receipt and a direct bill" (`e2e/purchase-bills.spec.ts`); `@WB-2.1.4` "partial payment, advance and a purchase return" (`e2e/payables.spec.ts`).
- Batch browser journeys (mocked, run by each batch's Done-when): `@WB-1.4.1` "create a Food product" (`e2e/products.spec.ts`); `@WB-1.4.2` "opening stock and an adjustment with approval" (`e2e/stock.spec.ts`); `@WB-1.4.3` "print a barcode label" (`e2e/barcodes.spec.ts`) and "record misprinted labels" (`e2e/stock-masters.spec.ts`).

## App: storefront (`apps/storefront`)
Not in PH-1 (no `@PH-1` requirement uses it). Its scope is written at the start of PH-4 (UI-first, WB-4.2.1).
