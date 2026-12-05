# WB-1.2.4 and milestone MS-1.2 test results (2026-11-30)

Tree: uncommitted, base fa1115e (CHG-048 to CHG-050 on top of the tested WB-1.2.3). Debug configuration, Docker running. No product code was changed by this run. Verdict: see section 7.

## 1. Runs
| Check | Result |
|-------|--------|
| `dotnet build -warnaserror --no-incremental` | PASS, 0 warnings |
| `dotnet format --verify-no-changes` | PASS |
| `dotnet ef migrations has-pending-model-changes` | PASS, none |
| `dotnet test Kalgee.sln`, first run (with coverage, other checks and a browser running beside it) | **FAIL 660/661**: architecture 8/8, unit 182/182, integration 470/471 (section 5) |
| The failed test alone, 3 times | PASS 3/3 |
| `dotnet test Kalgee.sln`, second run on the same build, alone | PASS 661/661 (architecture 8, unit 182, integration 471), 0 failed, 0 skipped |
| BE-T-090, BE-T-134, `OffboardingLoginAsTests` (CHG-048, CHG-050) | PASS: `MilestoneJourneyTests` 5/5, `AuditLabelTests` 2/2, `OffboardingLoginAsTests` 4/4 |
| admin lint, typecheck; `src/api/schema.ts` against a fresh generation from the contract | PASS |
| admin `npm test -- --run --coverage` | PASS 322/322 (31 files), UI-T-060 among them |
| admin `npm run build` | PASS, no source maps in `dist/` |
| admin `npm run e2e` (full, mock API, `--workers=3`) | PASS 59/59, J-6 (UI-T-033, `e2e/lifecycle.spec.ts`) at 375 and 1280 px |
| Live J-6, `e2e-live/subscriptions.live.spec.ts`, Chrome, empty database | PASS 1/1 (first time this test was run) |
| Earlier live journeys, Chrome, same database | PASS: companies 7/7, access 9/9, J-5 1/1, sign-in 7/7, lockout 1/1. No API log entry at error level |
| `run/smoke.ps1`, throwaway stack | PASS: API and admin health, sign-in journey. The developer's `run/smoke-report.md` was restored |
| `make-run-kit.ps1 -CheckOnly`, `run/start.ps1 -DryRun` | PASS (1 service, 2 apps; the one warning is port 5000 in use by the throwaway API at that moment) |
| Terraform, Flutter, mobile build | Not applicable in PH-1 |

Not run: Edge for the live journeys, the idle-timeout journey (`@idle`), GitHub CI.

## 2. Coverage (first full run; the three test projects merged)
| Target | Measured |
|--------|----------|
| `Kalgee.Application` 80% lines | 97.1%: MET |
| `Kalgee.Domain` 80% lines | 97.5%: MET |
| `Gstin`, `PermissionSet` 100% branches | branch rate 1: MET |
| `FefoAllocator`, `TaxCalculator` 100% branches | not built yet |
| Api, Infrastructure (reported) | 87.6%, 92.1% |
| Admin app (reported, no target) | lines 95.2%, statements 93.06%, branches 87.96%, functions 91.11% |

## 3. Scenarios and acceptance criteria

| Scenario | Tests | Result |
|----------|-------|--------|
| BE-T-090 | `MilestoneJourneyTests.Journey_TrialActiveExpiringGraceSuspended_AndPaymentsRenewIt` | PASS |
| BE-T-134 | `AuditLabelTests.CompanyTrail_NamesItsCompanyAdminRolePhotoLogoAndRoles`, `CompanyTrail_GivesNoLabelToAnotherCompanysOrAMissingRecord_ThePlatformLogNamesThem` | PASS |
| UI-T-033 (J-6) | `e2e/lifecycle.spec.ts` (titled "J-6"), `e2e-live/subscriptions.live.spec.ts` | PASS mock and live |
| UI-T-060 | `HistoryButton.test.tsx` "UI-T-060: shows the server names in place of ids..." | PASS |

CHG-050 (login-as): `ALoginAsSessionOpenedBeforeTheOffboarding_CanNoLongerWrite`, `DeletingACompany_EndsItsOpenLoginAsSession`, `ALoginAsSessionTheRevocationMissed_IsRefused` (deleted and offboarding); a suspended company can still be entered (`ImpersonationTests.ASuspendedCompanyCanBeEnteredForSupport_ADeletedOneCannot`). Code read: the session check and the revocation with cache eviction match TS-006. PASS. The mock's invoice period (CHG-050) agrees with `BillingPeriod` for monthly plans; the mock always uses monthly.

### Batch acceptance criteria
| Criterion | Evidence | Result |
|-----------|----------|--------|
| #1 the demo script works step by step without manual fixes | Section 4: the script as written did not (steps 26, 27 and the single-browser setup); corrected by this run | PASS on the corrected script; developer parts NOT RUN |
| #2 a history entry naming a company, admin role or photo shows a name | BE-T-134, UI-T-060; live: company and admin role names in the activity log and History | PASS (photo and logo by automated test only) |

### Milestone acceptance criteria
| Criterion | Named tests | Result |
|-----------|-------------|--------|
| #1 suspended on day 4, users cannot sign in | `Acceptance1_PlanEndingToday_IsSuspendedOnDayFour_AndItsUsersCannotSignIn`; J-6; demo steps 15 to 17 | PASS |
| #2 the 6th staff user is refused with limit and hint | `Acceptance2_TheSixthStaffUserOnAPlanOfFive_IsRefusedWithTheLimitAndAnUpgradeHint`; J-6; demo step 13 | PASS |
| #3 signed webhook marks the invoice paid and extends | `Acceptance3_ASignedWebhookForARenewal_MarksTheInvoicePaidAndExtendsTheSubscription` | PASS (own signature, fake gateway). Razorpay test mode: BE-M-001 MANUAL PENDING |
| #4 maintenance notice shown until dismissed | `Acceptance4_AMaintenanceNotice_IsShownToEveryCompanyAdminAtSignInUntilDismissed`; demo steps 21, 22 | PASS |

MS-1.1 regression: the full backend suite, the full mock e2e and the live journeys of section 1. Requirement criteria of WB-1.2.1 to 1.2.3 keep the results of their reports; still NOT RUN because the feature is not built: REQ-008 AC-2 (eCommerce), REQ-015 AC-1 (products), REQ-016 AC-2 (staff bank details). Test names use scenario and criterion references, not the `REQ-nnn AC-n` prefix; these tables are the mapping.

## 4. Demo script walk (`docs/demo/MS-1.2.md`)
Throwaway stack (empty database, own Mailpit and storage), API on 5000 from the built binaries, admin dev server on 5173, Chrome driven by Playwright with a separate context per person. `stop.cmd`/`start.cmd` were replaced by an API restart. The `Move-Demo` helper was taken from the document and run in Windows PowerShell with only `-p <throwaway project>` added: it works as written.

| Step | Result |
|------|--------|
| 1.1, 1.2 (Docker, user secrets, recreate the database) | NOT RUN (developer's computer) |
| 1.3 master key | NOT RUN: only the key generation expression was checked, nothing was saved |
| 2 `start.cmd` | NOT RUN (equivalent commands) |
| 1 to 24 | PASS. 7: PDF content and sums correct, CA check pending. 14, 23, 24: wording corrected |
| 25 | PASS for company and admin role names; the expectation "no bare ids" was wrong (invoice, subscription, plan and some other ids still show) |
| 26 | FAIL as written (the company page has no History button); PASS as corrected (login-as, then History on a staff member and a role) |
| 27 | FAIL as written (address and contact fields are required); PASS as corrected |
| 28, 29 | PASS. Zip with 17 CSV files, no hash, secret, token or key column |
| 8 Razorpay (BE-M-001) | NOT RUN |
| 9 accept | Developer |

Corrections made to the script: master key warning (a second run replaces the key); new setup point (one browser holds one sign-in, so Asha uses a private window); step 8 "Record payment" button; 11 "Save role"; 14 "Pay now" appears only on a due invoice; 18 tab and end date; 20 reports follow From and To; 21 "Create announcement", prefilled start; 22 private window; 23 "Create category", fields show in the window, sub-category needs a profile, "Delete category" confirmation; 24 "Save Online payments settings", the field is replaced by "Saved, ends in 4567"; 25 company chooser and expectation; 26 rewritten; 27 field values, "Start offboarding", greyed Reactivate; 29 "Cancel offboarding" confirmation.

## 5. Failure
`ManualPaymentTests.ACompanySuspendedByItsSubscription_IsReactivatedByThePayment` (committed in fa1115e, not changed since), line 124: expected Suspended, was Active. The log shows `Job "subscription-expiry" failed` with an Npgsql read timeout at that moment: the expiry job could not list the due subscriptions on a loaded computer. `JobRunner.RunAsync` records such a failure and still returns true, so the test helper `RunExpiryJobAsync` does not see it. Judged an environment timeout with a weak test helper, not a product defect (the scheduler tries again on its next tick). Suggested: let the helper also assert that the recorded job run succeeded, so the cause is reported directly.

## 6. Scans and observations
| Tool | Result |
|------|--------|
| `run/secret-scan.ps1` | PASS |
| gitleaks 8.24.2 (Docker, no network): changed and new files (182), history (13 commits), `dist/` | PASS, no leaks (the earlier flagged line is now accepted) |
| `dotnet list package --vulnerable --include-transitive` | PASS, none |
| `npm audit --omit=dev` | PASS, 0 |
| `npm audit` with dev tools | FINDINGS: 10 moderate, development dependencies only |
| Semgrep (Docker, `p/default`, metrics off), changed files | PASS, 0 findings on 155 files |
| oasdiff 1.11.7, approved against current contract | PASS, no breaking change |
| osv-scanner | NOT RUN (`winget install Google.OSVScanner`) |

- **BUG-007 (low, confirmed):** at 375 px the success toast covers "Add staff member" for about 4 seconds (measured with the mock API: the element at the button's centre is the toast; gone after 4.6 s). Logged in `docs/bugs.md`.
- Activity log: ids outside the milestone's scope (invoice, subscription, plan and similar) show as raw ids.
- Activity log: the "Paid at" of a manual payment shows 5:30 am (a date shown as a time).

## 7. Verdict, milestone summary and open items
**PASS (MANUAL PENDING).** The "Done when" check passes on the final tree: backend 661/661 on the second run, admin 322/322 and 59/59, J-6 mock and live, smoke. One test failed once under load (section 5) and is a flakiness risk, also for CI. Manual and not passed: BE-M-001. No status tag was changed by this run.

MS-1.2 as built: plans and the subscription lifecycle with automatic expiry and suspension, plan limits, notifications, GST subscription invoices and manual payments, online payment (not tried with Razorpay), dashboard and reports, announcements, global categories, settings and saved keys, activity log, company offboarding, names in history.

Only the developer can do:
1. BE-M-001: Razorpay test keys, a public tunnel to the API, a payment in Checkout, the webhook, invoice Paid and later end date (demo section 8).
2. Have a CA check the invoice layout.
3. Follow the demo on your own computer (`start.cmd`, `stop.cmd`, `smoke.cmd`), set `Secrets:MasterKey` once, recreate an old local database if it ran the earlier `Offboarding` migration, then accept MS-1.2 (gate G-P is for the phase).
4. Confirm the kept audit entries after an offboarding deletion (open from CHG-043 to CHG-045).
5. Commit and push; check the GitHub run.

Still open from WB-1.2.3: the expiry job still moves and notifies a company being offboarded; the contract does not list some 422 answers; SEC-UI-004 does not name the Razorpay frame host. (The login-as session surviving an offboarding is fixed.)

## 8. Teardown
Compose project `kalgeewb124v` removed with its volume; app processes stopped; temporary credentials, storage and the temporary toast spec deleted. The `kalgee-dev` containers and volume were not touched.
