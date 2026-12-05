# WB-1.2.3 test results (2026-11-30)

Tree: uncommitted, base fa1115e (CHG-041 to CHG-046). Debug configuration, Docker 29.9.3. Verdict: **PASS (MANUAL PENDING), with open items in section 6**. The "Done when" check passes. BE-M-001 is manual and not passed.

## 1. Runs
| Check | Result |
|-------|--------|
| `dotnet test Kalgee.sln --filter "Batch=WB-1.2.3"` | PASS 87 (unit 8, integration 79), 0 failed, 0 skipped. The architecture project has no match (expected) |
| `dotnet test Kalgee.sln` with coverage | PASS 650/650 (architecture 8, unit 182, integration 460), 0 failed, 0 skipped |
| `dotnet build -warnaserror --no-incremental` | PASS, 0 warnings |
| `dotnet format --verify-no-changes` | PASS |
| `dotnet ef migrations has-pending-model-changes` | PASS, none |
| admin `npm test -- --run --coverage` | PASS 319/319, then 321/321 with the two tests added by this run |
| admin `npm run e2e -- --grep @WB-1.2.3` (mock API) | PASS 4/4 (two journeys at 375 px and 1280 px, axe and page overflow, one under the CSP) |
| admin full mock e2e, `--workers=3` | PASS 57/57 |
| admin lint, typecheck, build | PASS; `src/api/schema.ts` matches a fresh generation from the contract |
| `run/secret-scan.ps1` | PASS, nothing found (but see gitleaks in section 4) |
| `make-run-kit.ps1 -CheckOnly`, `run/start.ps1 -DryRun` | PASS (1 service, 2 apps, 0 warnings) |
| `run/smoke.ps1` against a throwaway stack | PASS: API and admin health, sign-in journey in Chrome |
| Live API check on a throwaway stack | PASS, section 5 |
| Terraform, Flutter | Not applicable in PH-1 |

Tests added by this run (review fix CHG-046 items that had none):
- `offboarding.test.tsx`: "UI-T-032: an open request leaves the existing Admin and the subscription read-only (CHG-046)"
- `billing.test.tsx`: "UI-T-032: issuing an invoice for a company being offboarded explains the refusal (CHG-046)"

## 2. Coverage
| Target | Measured |
|--------|----------|
| `Kalgee.Application` 80% lines | 97.0%, three test projects merged: MET |
| `Kalgee.Domain` 80% lines | 97.5%: MET |
| `Gstin`, `PermissionSet` 100% branches | branch rate 1 in the test runs that use them: MET |
| `FefoAllocator`, `TaxCalculator` 100% branches | not built yet |
| New platform, secret, Razorpay and offboarding files in Application and Domain (reported) | 97.6% lines |
| Admin app (reported, no target) | lines 95.21%, statements 93.06%, branches 87.94%, functions 91.12% |

## 3. Scenarios and acceptance criteria

### Backend scenarios
Class names are in `tests/`. Counts include theory cases.

| ID | Tests | Judgement |
|----|-------|-----------|
| BE-T-083 (6) | RazorpayWebhookTests: `ASignedPayment_PaysTheInvoice_AndExtendsTheSubscription` (x2), `AWrongSignature_IsRefusedAndRecorded_AndChangesNothing`, `WithoutAWebhookSecret_NothingIsAccepted`, `ARepeatedOrParallelDelivery_CountsOnce`, `ACompanySuspendedByItsSubscription_IsReactivatedByTheWebhook` | Matches the table |
| BE-T-084 (12) | DashboardTests: `TenCompaniesSevenActiveThreeExpired_AreCountedAndTheEndingOnesListed`, `ManualSuspensionsCountApart_AndDeletedCompaniesNotAtAll`, `Revenue_IsTheTaxableValueOfPaidInvoicesUnderThePlanOfThatTime`, `ChurnAndPlanDistribution_FollowTheSubscriptionHistory`, `FiguresOutsideTheAllowedRanges_AreRefused` (x7), `Figures_AreForTheSuperAdminOnly` | Matches |
| BE-T-085 (5) | AnnouncementTests: `MaintenanceNotice_IsShownToEachCompanyUserUntilThatUserDismissesIt`, `OnlyRunningOnesAreShown_MaintenanceFirst`, `EditingAndEnding_NeedTheCurrentVersion_AndAreAudited`, `InvalidText_OrAnEndBeforeTheStart_IsRefused`, `ManagingIsForTheSuperAdmin_AndDismissingForCompanyUsers` | Matches |
| BE-T-086 (6) | GlobalCategoryTests: `FoodCategory_LeadsToTheFssaiFieldsOfItsProfile`, `NamesAreUniqueUnderTheirParent_AndThereAreTwoLevels`, `Update_NeedsTheVersion_AndKeepsTheLevels`, `Delete_IsRefusedWhileThereAreSubCategories`, `ParallelCreatesOfOneName_MakeOneCategory`, `Master_IsForTheSuperAdminOnly` | Partial: the profile fields are read through the Super Admin route; "used by a company" cannot be tested before company categories and products exist |
| BE-T-087 (11) | SecretStoreTests: `ASavedKey_IsShownMasked_AndIsNowhereInClearText`, `AShortValue_ShowsNoCharacters`, `AnotherMasterKey_OrAMovedRow_DoesNotDecrypt`, `AnUnusableMasterKey_ConfiguresNoStore` (x3), `EverySection_IsSavedOnItsOwn_AndEmailSettingsReplaceTheConfiguredServer`, `InvalidSectionsAndSecrets_AreRefused_WithoutRepeatingTheValue`, `ParallelSaves_StoreOne_AndRefuseTheOthers`; SecretStoreWithoutKeyTests: `SecretsAreRefused_AndNothingOfTheRequestIsSaved_WhileTheRestWorks`; SmtpEmailTests: `Send_WithSavedEmailSettings_UsesThemInsteadOfTheConfiguredServer` | Matches |
| BE-T-088 (3) | PlatformAuditTests: `ActionsInACompany_AreListedWithTimeAndUser_NewestFirst`, `ActorAndDateRange_NarrowTheList`, `Log_IsForTheSuperAdminOnly_AndTheRangeIsBounded` | Matches |
| BE-T-089 (15) | OffboardingTests: `ExportCanBeDownloaded_AndNothingIsDeletedUntilTheRetentionDateHasPassed`, `Cancel_StopsTheDeletion_RemovesTheExport_AndAllowsReactivation`, `FailedExport_BlocksTheDeletion_UntilItIsCancelledAndStartedAgain`; OffboardingGuardTests: `AChangeDuringOffboarding_IsRefused` (x10), `TheRenewalInvoiceJob_LeavesACompanyBeingOffboardedOut`, `TheReminderJob_LeavesACompanyBeingOffboardedOut` | Matches; fake clock, no deletion on days 0, 29, 30, deletion on 31 |
| BE-T-131 (14) | RazorpayOrderTests: `OwnInvoice_GetsAnOrderForTheServerAmount_AndARepeatReusesIt`, `ParallelRequests_OpenOneOrder`, `AnotherCompanysInvoice_AndOtherCallers_AreRefused`, `APaidInvoice_IsNotPayable`, `WithoutAllThreeKeys_OnlinePaymentIsNotConfigured`, `AGatewayFailure_Answers502_StoresNothing_AndCanBeRetried`; RazorpayGatewayTests (unit, 8 cases): `Create_PostsTheAmountToTheFixedHost_AndReturnsTheOrderId`, `Create_ARefusalOrAnUnreadableAnswer_IsAGatewayError` (x5), `Create_ATimeoutOrABrokenConnection_IsAGatewayError_ButACancelledCallerIsNot`, `NamedClient_HasTheFixedHostAndATimeout_AndKeysNeverPrint` | Matches; the timeout is covered in the unit test |
| BE-T-132 (11) | RazorpayWebhookTests: `EventsThatDoNotMatch_AreIgnored_AndRecorded`, `AFailedPayment_AllowsANewOrder_AndASecondCaptureIsExcess`, `ASuccessAfterAFailureOnTheSameOrder_Pays`, `ACaptureForAnInvoicePaidByHand_IsExcess`, `AFailureWhileProcessing_Answers500_RecordsNothing_AndTheRedeliveryPays`, `TooLargeOrUnreadableBodies_AreRefused_AndNothingOfABodyOrSecretIsLogged`, `TooManyDeliveriesFromOneAddress_AreLimited`; OffboardingGuardTests: `APaymentDuringOffboarding_IsBooked_AndTheSuspensionStays` (x2), `ACaptureForADeletedOrPurgedCompany_IsExcess_AndTheInvoiceStaysUnpaid` (x2) | Matches |
| BE-T-133 (4) | OffboardingTests: `Export_HoldsTheCompanyOnly_WithoutHashesOrSecrets_AndNeutralisesFormulas`, `Deletion_RemovesTheCompanysRowsAndFiles_KeepsTheBillingRecords_AndTouchesNoOtherCompany`, `Deletion_IsOneTransaction_AndAFailedFileRemovalIsTriedAgain`, `Start_ChecksTheNameAndTheCaller_AndTakesTheRetentionFromTheSettings` | Matches |

### UI scenarios
UI-T-026 and 059 (`billing/pay-now.test.tsx`), UI-T-027 to 031 (`announcements/platform.test.tsx`), UI-T-032 (`offboarding/offboarding.test.tsx`), UI-T-058 (`billing/billing.test.tsx`): all present with named tests, all pass, and assert what the table says. UI-T-060 belongs to WB-1.2.4 (UI-057).

### Review fix checks
- CHG-045: refusals, renewal and reminder jobs, payments during offboarding, deleted or purged company, kept audit rows, empty export ip, history index: tests present in OffboardingGuardTests, OffboardingTests, MigrationTests and the full suite. Of the subscription actions, assign, upgrade and renew are tested one by one; the other actions are not.
- CHG-046: version conflict (UI-T-028, 029), pay-now retry and no second payment (UI-T-026), emptied settings section (UI-T-030), offboarding status retry, focus, message, hidden actions, edit page, purged company (UI-T-032), focus after dismiss (UI-T-028), deleted company (UI-T-018). Read-only tabs and the invoice dialog message: added by this run.

### Batch acceptance criteria
| Criterion | Named tests | Result |
|-----------|-------------|--------|
| #1 signed webhook pays the invoice and extends | BE-T-083, UI-T-026, `@WB-1.2.3` journey | PASS (own signature, fake gateway). Real test mode: BE-M-001 MANUAL PENDING |
| #2 wrong signature rejected and logged | BE-T-083 `AWrongSignature_IsRefusedAndRecorded_AndChangesNothing`; live check | PASS |
| #3 maintenance notice shown until dismissed | BE-T-085, UI-T-028, journey | PASS |
| #4 export downloadable; deletion only after retention | BE-T-089, BE-T-133, UI-T-032, journey; live check (export only) | PASS |

### Requirement acceptance criteria
| REQ | Criterion | Result |
|-----|-----------|--------|
| REQ-004 | AC-1 audit of every create and edit | PASS (WB-1.1.3 tests still pass in the full suite) |
| REQ-004 | AC-2 activity log filtered by company | PASS (BE-T-088, UI-T-031) |
| REQ-011 | AC-1 renewal paid in Razorpay test mode | MANUAL PENDING (BE-M-001); automated with a fake gateway: pass |
| REQ-011 | AC-2 wrong signature | PASS |
| REQ-011 | AC-3 manual payment | PASS (BE-T-130, UI-T-025) |
| REQ-013 | AC-1 dashboard 10 / 7 / 3 | PASS (BE-T-084, UI-T-027) |
| REQ-013 | AC-2 expiring soon | PASS |
| REQ-014 | AC-1 notice until dismissed | PASS |
| REQ-015 | AC-1 FSSAI fields appear on a Company Admin's product | NOT RUN: products are not built; only the master and the profile fields are verified |
| REQ-016 | AC-1 saved key masked | PASS (BE-T-087, UI-T-030, live check) |
| REQ-016 | AC-2 bank details cannot be saved without verification settings | NOT RUN: staff bank details are not built (REQ-076); only the `bankVerificationConfigured` flag is tested |
| REQ-017 | AC-1 export, then deletion after retention | PASS |

Test names use scenario and criterion references, not the `REQ-nnn AC-n` prefix; this table is the mapping.

## 4. Scans
| Tool | Result |
|------|--------|
| `dotnet list package --vulnerable --include-transitive` | PASS, none |
| `npm audit --omit=dev` | PASS, 0 |
| `npm audit` (all, with dev tools) | FINDINGS: 10 moderate, development dependencies only |
| Semgrep (Docker, `p/default`, metrics off) on the changed files | PASS, 0 findings, 135 files |
| gitleaks 8.24.2 (Docker, no network), committed history | PASS, 13 commits, no leaks |
| gitleaks 8.24.2 on the changed files | **FINDINGS: 1 (low, false positive)** `apps/admin/src/features/announcements/platform.test.tsx:270`, rule generic-api-key, a dummy value. `secret-scan:ignore` is not understood by gitleaks, so the CI secret-scan job is expected to fail once this is committed. Fix before the commit (`gitleaks:allow` or another dummy value) |
| oasdiff 1.11.7, approved against current contract | PASS, no breaking change |
| osv-scanner | NOT RUN (`winget install Google.OSVScanner`) |

## 5. Live check on a throwaway stack
Compose project `kalgeewb123v` (database on 55432, Mailpit on 51025), random passwords and master key, own storage folder, API on 5000 from the built binaries. Removed afterwards with its volume. The developer database was not used.

- All migrations applied on an empty database; health passed.
- PASS: sign-in, company create, dashboard, three reports, announcement create, list and active, compliance profiles, global category create, duplicate refused and list, settings save and reload masked (the saved value was not found in a database dump or the API logs), webhook with a wrong signature 400, offboarding wrong name 422, start, export not ready 422, login-as refused, export job and zip download (17 CSV files), dashboard after offboarding, activity log by company, anonymous 401, cancel. No 5xx in the API logs.
- The export step failed in the first two attempts because of the check script (the API had not been restarted so the job had not ticked; then it asked while the status was `exporting`). The third attempt passed.
- `run/smoke.ps1` ran against this stack with the admin dev server: PASS. The developer's `run/smoke-report.md` was restored.
- NOT RUN live: order creation and a validly signed webhook (an order calls Razorpay; no key was used), the deletion after retention (needs a clock change; covered by BE-T-089 and 133), live browser journeys for the new screens.

## 6. Open items
1. BE-M-001 MANUAL PENDING: save Razorpay test keys in platform settings, make the API reachable through a public tunnel, pay an invoice in Checkout, confirm the webhook arrives, the invoice shows Paid and the end date moves.
2. gitleaks false positive (section 4): fix before the commit.
3. REQ-015 AC-1 and REQ-016 AC-2 wait for later work, so those requirements cannot be marked IMPLEMENTED now.
4. Developer: set `Secrets:MasterKey` as a user secret. A local database that applied the earlier Offboarding migration must be recreated (CHG-045).
5. From CHG-043 to CHG-045, still open: the expiry job still moves and notifies a company being offboarded; a login-as session started earlier lasts until it expires; kept audit entries need the developer's confirmation; contract does not list some 422 answers; SEC-UI-004 does not name the `https://api.razorpay.com` frame host.

## 7. Update 2026-12-05 12:36: BE-M-001 passed
Run by the developer with their own Razorpay test keys, the local development servers and a temporary public tunnel (stopped afterwards). Records read from the local database afterwards:
- Invoice KLG/2627/00003 (INR 1,178.82): paid, payment method razorpay.
- Webhooks at 12:34:13: `payment.captured` outcome paid; `order.paid` outcome ignored.
- Subscription: active, end date moved to 2027-02-01.

Not covered: `payment.failed` in test mode; Checkout on a production build with the security headers (SEC-UI-004).

## 8. Update 2026-12-05 12:50: failed payment in Razorpay test mode passed
Run by the developer; records read from the local database afterwards:
- Invoice KLG/2627/00004: stays issued (shown as Due); payment row razorpay, status failed.
- Webhook `payment.failed` at 12:47:41, outcome failed.
- Subscription unchanged: active, end date 2027-02-01.

This replaces the `payment.failed` item under "Not covered" in section 7.

## 9. Update 2026-12-05 12:55: Checkout on a production build passed
Production build of apps/admin served locally (localhost:4173) with the SEC-UI-004 Content Security Policy including `frame-src https://api.razorpay.com`. The developer confirmed paying there with no Content Security Policy error. This is the developer's observation; the hosting that will send the header is not chosen yet. This closes the "Not covered" items of sections 7 and 8.
