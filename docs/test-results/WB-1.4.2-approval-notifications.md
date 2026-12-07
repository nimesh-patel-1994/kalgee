# WB-1.4.2 follow-up test results: approval notifications (CHG-103 to CHG-106; REQ-026 AC 3, closes shortcut(BE-054))

- Date: 2026-12-07 (runs from about 22:15 to 23:10). Changes uncommitted, on top of commit 05d1749, after build, review and the orchestrator's 4 review fixes. No app was started (no start.cmd, no live journeys). No production code was changed by the tester.
- Verdict: **PASS**. The "Done when" check passes in full; the full backend regression had 2 Npgsql connect timeouts (known infrastructure flake), and both passed when rerun; the admin e2e suite passed 134 of 134.

## 1. The "Done when" check
| Check | Result |
|---|---|
| `dotnet test Kalgee.sln --filter "Scenario=BE-T-157\|Scenario=BE-T-113\|Scenario=BE-T-081\|Scenario=BE-T-128\|Scenario=BE-T-012"` | PASS: 13 run, all integration, 0 failed, 0 skipped. Unit and architecture projects report "no match" (expected, they hold none of these scenarios; the integration project matched, so the filter is not empty) |
| `npm test -- --run --coverage` (apps/admin) | PASS: 48 files, 488 tests (482 before + 6 new), 0 failed. Coverage 92.4 % statements, 85.98 % branches, 91.45 % functions, 94.88 % lines (no percentage target in the scope documents); `features/stock` 90.95 / 76.65 / 92.85 / 96.34 |
| UI-T-023, UI-T-086, UI-T-048 (`vitest -t`) | PASS: 23 of 23 (UI-T-023 11 + 1 in impersonation.test.tsx, UI-T-086 6, UI-T-048 4) |
| `npm run lint` (ESLint and token contrast) | PASS (30 contrast pairs, WCAG 2.2 AA) |
| `npm run typecheck` | PASS |
| `dotnet build Kalgee.sln -warnaserror` | PASS: 0 warnings, 0 errors |
| `dotnet format Kalgee.sln --verify-no-changes` | PASS: no output |

## 2. Backend scenarios in the Done-when run
| Scenario | Test | Result |
|---|---|---|
| BE-T-157 | StockWorkflowTests: `Approvals_AreDecidedOnce_ByTheCompanyAdmin`, `ApprovalNotifications_ReachTheCompanyAdminsOnce_AndTellTheRequesterTheOutcome`, `ApprovalRequested_ReachesAnInvitedCompanyAdmin_ButNotADeactivatedOne`, `ApprovalDecisions_NotifyOnlyACurrentRequester_AndARolledBackApproveNobody` | PASS (4) |
| BE-T-113 | StockWorkflowTests (2 tests, unchanged) | PASS |
| BE-T-081 | NotificationTests (5 tests; the preference defaults list now holds the two approval types) | PASS |
| BE-T-128 | CompanyRateLimitTests.FlushedCounter_EqualsTheAdmittedRequestsOfEachCompany | PASS |
| BE-T-012 | OpenApiContractTests.GeneratedDocument_ImplementedOperations_MatchTheContract | PASS |

The run logs one `55P03 lock timeout` error from `/v1/approvals/{id}/approve`: it is the intended stock-busy case of the rolled-back-approve test, not a failure.

## 3. Acceptance criteria
| AC | Named tests and what they assert | Result |
|---|---|---|
| REQ-026 #3: staff adjustment above the value notifies every active or invited Company Admin once (`approval-requested`: item, quantity, add or reduce, value, requester; link to Approvals) | BE-T-157 `ApprovalNotifications_...`: exactly one row for Company Admin of company A with type, company, title "Stock adjustment waiting for approval", link `/approvals`, body "Sita Staff asks to reduce 60 u0 of Item SKU-1 (value ₹6,000.00)."; one email to that admin with the same text; none for the admin of company B; the Company Admin's own adjustment above the value posts and notifies nobody. `ApprovalRequested_ReachesAnInvitedCompanyAdmin_ButNotADeactivatedOne`: invited admin gets one, inactive admin none | PASS |
| REQ-026 #3: approved, rejected or failed notifies the requester once (`approval-decided`: outcome, note or reason; link to Adjustments) | BE-T-157: approve, the same-key replay and the 409 give exactly one `approved` row, link `/stock/adjustments?status=applied`; reject ends with " Note: Count again first", link `?status=rejected`; failure at approval (insufficient stock 422 and `approval-failed` 422) gives "Stock adjustment failed", link `?status=failed`, with " Reason: ..."; a requester deactivated before the decision gets nothing | PASS |
| REQ-026 #3: in-app always, email per preference (default on for requested, off for decided) | BE-T-157: `GET /v1/me/notification-preferences` without rows lists `approval-requested` email true and `approval-decided` false; no email to the requester for the approve; after switching `approval-decided` on, the reject and the failure each send one email with the row's title and body. BE-T-081 lists all five types with their defaults | PASS |
| REQ-026 #3: a rolled-back request or decision notifies nobody | BE-T-157: an approve rolled back by `409 stock-busy` (row lock held from a second connection) writes no decided row and sends no email; the request still waits. The request side has no dedicated rollback test: the notification is written inside the request's transaction before its commit (`AdjustmentService.cs` lines 90 to 102), emails only after the commit, so it is covered by design (see section 6) | PASS |
| UI side of #3 | UI-T-086 (notifications.test.tsx): both approval types listed unread with title and body, each opens its link (`/approvals`, `/stock/adjustments?status=rejected`), an unknown type shows as a plain notification, preferences without rows show the defaults and switching "Approval decisions" on sends it. UI-T-086 (stock.test.tsx): `?status=rejected` opens the list filtered and keeps the address in step, a changed `?status=` starts on page 1 (review fix), an unknown value shows "All statuses" | PASS |
| REQ-026 #1 and #2 (regression) | BE-T-113, BE-T-157 `Approvals_AreDecidedOnce_...`, UI-T-048 | PASS |

TS-009 step 5: the link is stored by `NotifyAsync` (asserted on every BE-T-157 row and opened in UI-T-086); in-app rows are written for every type, email per type with the default from one function (`approval-decided` off, others on), the same answer for sending (no email without a row) and for `getNotificationPreferences` (BE-T-157, BE-T-081, UI-T-086). Links are app-relative; UI-T-023 still refuses any other link.

## 4. Full regression runs
- Backend `dotnet test Kalgee.sln` (about 42 min): unit 359/359, architecture 13/13, integration 567 run, 565 passed, **2 failed**, 0 skipped. Both failures were Npgsql "The operation has timed out" while connecting or creating the schema (`SubscriptionApiTests.History_CannotBeChangedByTheApplicationRole(delete from subscription_events)`, `RazorpayOrderTests.WithoutAllThreeKeys_OnlinePaymentIsNotConfigured`), the known intermittent flake. Rerun of only those two classes: 17 of 17 PASS.
- `dotnet test Kalgee.sln --filter "Batch=WB-1.4.2"`: PASS, 59 run (34 unit, 3 architecture, 22 integration; 56 before plus the 3 new BE-T-157 tests), 0 failed, 0 skipped.
- Admin e2e, whole suite (`npm run e2e`): PASS, 134 of 134.

## 5. Security checks
| Check | Result |
|---|---|
| `dotnet list Kalgee.sln package --vulnerable --include-transitive` | PASS: no vulnerable package in any project |
| `npm audit --omit=dev` (apps/admin) | PASS: 0 vulnerabilities |
| Semgrep | NOT RUN: not installed (`pip install semgrep`) |
| `run/secret-scan.ps1` | PASS: nothing found |

## 6. Failures and notes
- No failure caused by this change.
- Note (not a failure): no test rolls back an approval *request* to show it notifies nobody; the code writes the notification in the same transaction as the request. A small test that forces the request's save to fail would close this gap if wanted.

## 7. Manual checks for the developer
Need a throwaway database (they change data; a sign-in with the local test account is only for a local instance). Start with `start.cmd`, sign in as a Company Admin; also have a staff user with `stock:view` and `stock:edit`. Check emails wherever the local instance sends them (for example its development mail outbox).
1. Request notification: as the staff user, reduce stock above the approval value (default 5,000) with a reason. As the Company Admin, the bell shows one unread "Stock adjustment waiting for approval" naming the item, quantity, value and requester; opening it goes to Approvals; one email arrived for the admin. Throwaway database.
2. Decision notifications: approve the request; the staff user's bell shows "Stock adjustment approved", opening it lands on Adjustments filtered on Applied; no email (default off). Throwaway database.
3. Email preference: as the staff user, switch on email for "Approval decisions" on the profile; make another request, reject it with a note; the bell and one email both carry the note; the link lands on Adjustments filtered on Rejected. Throwaway database.
4. Failed at approval: make a waiting reduction, as the Admin reduce stock so too little is left, approve; the staff user is told "failed" with the reason, link filtered on Failed. Throwaway database.
5. Read-only look (no data change): the bell list and the Adjustments page opened from a notification link at 375 px and in dark theme; changing the status filter keeps the address in step and goes back to page 1.
