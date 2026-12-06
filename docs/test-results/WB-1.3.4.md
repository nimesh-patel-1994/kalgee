# WB-1.3.4 and milestone MS-1.3 test results (2026-12-06)

Independent verification. Tree: uncommitted, base 45f2839. Release configuration. Verdict: **FAIL** (section 1: the live J-7 journey does not pass as committed). The whole backend passed 810/810 in the second full run; the first had 3 failures. The product behaved correctly in every step that was walked by hand-paced browser. Run 2026-12-06 06:52 to 08:50 IST. No product code or test was changed.

## 1. "Done when" check
| Part | Result |
|------|--------|
| `dotnet test Kalgee.sln`, 0 failed and 0 skipped, one run | PASS on the **second** full run: 810/810, 0 skipped. First full run FAIL: integration 526/529 (section 6) |
| BE-T-104, BE-T-148, BE-T-073 to BE-T-075 | PASS (in the full run; oasdiff in section 2) |
| admin `npm test -- --run --coverage`, lint, typecheck | PASS |
| admin `npm run e2e`, all tags | PASS 123/123 on the second run; **first run 122/123**, J-7 (UI-T-044) failed on a timing race in the test (T2) |
| No serious or critical axe finding on the MS-1.3 screens, light and dark, 375 and 1280 px | PASS (16 tests, no violation of any impact) |
| Live J-7 on a throwaway database | **FAIL** 0/4 on fresh databases as committed (T1); also 0/1 on a database that already held "Food" (T3). A scratch copy with only added waits passed 2/2 |
| `run/smoke.ps1` on a throwaway stack | PASS |
| Every step of `docs/demo/MS-1.3.md` covered by BE-T-104 or J-7 | PASS (section 5) |
| `make-plan.ps1 -Action close`, `redate.mjs` | Not checked: close-out, after this report |

## 2. Runs
| Check | Result |
|-------|--------|
| `dotnet build Kalgee.sln -c Release -warnaserror --no-incremental` | PASS, 0 warnings, 0 errors |
| `dotnet format Kalgee.sln --verify-no-changes` | PASS |
| `dotnet ef migrations has-pending-model-changes` | PASS, none |
| Migrations on an empty PostgreSQL 17 database (owner role, after `ops/db/roles.sql`) | PASS: 0 tables before, 19 migrations, 49 tables after (repeated on every throwaway stack) |
| Full backend, one run with coverage (06:54 to 07:34) | unit 271/271, architecture 10/10, integration **526/529** (37 min 13 s), 0 skipped |
| Rerun of the 3 failed tests | PASS 3/3 (16 s) |
| Second full run with coverage, nothing else of this verification running (08:22 to 08:46) | **PASS**: unit 271/271, architecture 10/10, integration 529/529 (22 min 38 s), 0 skipped |
| admin lint (token contrast 30 pairs), typecheck | PASS |
| admin `npm test -- --run --coverage` | PASS 422/422 (43 files) |
| admin `npm run build` | PASS, no source maps in `dist/` |
| admin `npm run e2e` (J-1 to J-7; J-1 is `shell.spec.ts`, J-2 `auth.spec.ts`) | run 1: 122/123; J-7 alone 1/1; J-7 repeated 12 times with 6 workers 12/12; run 2: 123/123. 17 tests tagged `@WB-1.3.4` |
| `OpenApiContractTests`, `MobileReadinessTests` (BE-T-074) | PASS 1/1, 6/6 |
| Cross-tenant suite (BE-T-073) | PASS 6/6. New in MS-1.3 batches 2 and 3 against the base: 11 routes with an id (brands 2, categories 2, suppliers 2, import jobs and rows 5), 3 new category-parent id probes, 4 new company lists, 5 reference reads, 3 pinned exemptions (`/v1/exports/{entity}`, `/v1/imports/{entity}`, its template) |
| oasdiff 1.11.7, `api-contract.approved.yaml` against `api-contract.yaml` | PASS, no breaking change (the files are identical) |
| oasdiff, the contract of commit d9d7c57 (MS-1.2) against the current one | 23 errors, all on operations that were `x-detail: outline` then (7 sampled); not a change of a built v1 operation |
| BE-T-148 (`CompanySetupOffboardingTests`) | PASS 1/1; its table list holds all 11 company tables created by the `Ms13*` migrations (`tax_systems`, `tax_rates`, `hsn_codes` are reference data) |
| BE-T-104 (`CompanySetupJourneyTests`) | PASS 1/1 |
| `make-run-kit.ps1 -CheckOnly`, `run/start.ps1 -DryRun` | PASS (1 service, 2 apps, 0 warnings); nothing started |
| `run/smoke.ps1` (API on 5000, admin on 5173, both free before; throwaway Super Admin) | PASS: both health URLs and the sign-in journey. The developer's `run/smoke-report.md` was restored |
| Terraform, Flutter, mobile | Not applicable in PH-1 |

### Live journeys (Chrome, throwaway stacks)
| Spec | Result |
|------|--------|
| `onboarding.live.spec.ts` (J-7), as committed | FAIL 0/5 (4 fresh databases, 1 used) |
| `onboarding.live.spec.ts`, scratch copy: 1.5 s after a menu click, 3 s after "Re-validate" | PASS 2/2, including its axe scans and its "no 5xx" check |
| `companies.live.spec.ts` (J-4) | PASS 7/7 |
| `access.live.spec.ts` (J-3) | PASS 9/9 |
| `milestone.live.spec.ts` (J-5) | PASS 1/1 |
| `auth.live.spec.ts` (J-2), `--grep-invert @idle` | PASS 8/8 |
| `subscriptions.live.spec.ts` (J-6), as committed | **FAIL** 0/2 (T4) |
| `subscriptions.live.spec.ts`, scratch copy that picks the invite mail by subject | PASS 1/1 |

Not run: Edge, the idle-timeout journey (`@idle`), GitHub CI.

## 3. Coverage (first full run, three reports merged by line)
| Target | Measured |
|--------|----------|
| `Kalgee.Application` 80% lines | 97.0% (6162/6354): MET |
| `Kalgee.Domain` 80% lines | 97.3% (1081/1111): MET |
| `TaxCalculator`, `Gstin`, `PermissionSet` 100% branches | 8/8, 10/10, 2/2: MET |
| Api, Infrastructure (reported) | 93.4%, 94.1% lines |
| Admin app (reported) | lines 95.01%, statements 92.79%, branches 86.99%, functions 91.23% |

The second full run: `Application` 97.1% (6172/6354), `Domain` 97.3% (1081/1111), the three classes again without an uncovered branch, `Infrastructure` 93.5%, `Api` 93.4%.

## 4. Acceptance criteria
| Criterion | Evidence | Result |
|-----------|----------|--------|
| WB-1.3.4 #1: the demo script works step by step without manual fixes | Section 5 | PASS for steps 1 to 41; developer parts NOT RUN |
| MS-1.3 #1: WhatsApp on without keys stays inactive, keys needed | `MasterConfigurationTests.WhatsAppWithoutKeysStaysInactive...`, BE-T-104, J-7, walk steps 14 and 15 | PASS |
| MS-1.3 #2: global Food and own categories listed, global ones not editable | `CategoryTests.GlobalAndOwnCategoriesAreListedTogether...`, BE-T-104, J-7, walk steps 26 and 27 | PASS |
| MS-1.3 #3: default 6+6, own 2.5+2.5, new default 9+9: only products on the default change | `TaxDefaultPolicyTests.Apply_ChangesOnlyTheProductsOnTheDefault`; walk step 35 ("Products that followed it: 0") | PASS at policy level only; on real products NOT RUN, not built (OQ-21, WB-1.4.1) |
| MS-1.3 #4: one row with an unknown unit is marked, the others valid | `ImportDefinitionTests.AnUnknownBaseUnitFailsItsRowOnly...`, BE-T-104, J-7, walk step 19 | PASS |

Regression of MS-1.1 and MS-1.2: the backend suite, all mocked journeys and the live journeys of section 2. `MilestoneJourneyTests` (BE-T-090 and the four MS-1.2 criteria) passed 5/5.

Test names use scenario IDs, not the `REQ-nnn AC-n` prefix; this table is the mapping.

## 5. Demo script walk (`docs/demo/MS-1.3.md`)
Throwaway stack (empty database, own PostgreSQL and Mailpit containers, Release API with generated secrets and a generated Super Admin, admin dev server on 5173), Chrome driven by a temporary script, one context for the Super Admin and one for the Company Admin and staff. Texts were asserted as the document writes them. Mailpit was on its own port instead of 8025.

| Step | Walked | Covered by | Note |
|------|--------|------------|------|
| Section 1.1 Docker, user secrets | NOT RUN | none (set-up) | developer's computer |
| 1.2 `stop.cmd`, 1.3 recreate the database, 1.4 master key | NOT RUN | none (set-up) | 1.4: a generated key was given to the API instead |
| 1.5 import files | yes | BE-T-104, J-7 | uploaded as they are |
| 2 `start.cmd`, Mailpit, private window | NOT RUN (equivalent commands) | smoke | |
| 2 "Running the demo again" values | steps 1 to 3 walked with them: accepted | none | assigning "Setup five 2" and later steps not repeated |
| 1 to 3, 5 plan, company, Admin, assignment | PASS | BE-T-104, J-7 | |
| 4 global Food | PASS | BE-T-104, live J-7 | the mocked J-7 starts with Food present |
| 6 to 13 sign-in, profile, bank, invoices, alerts, stock rules, price basis | PASS | BE-T-104, J-7 | read-only display of GSTIN, PAN, state, currency (7) checked by the walk |
| 14 to 18 WhatsApp, subscription | PASS | BE-T-104, J-7 | |
| 19 to 25 units import, fix, re-validate, confirm once, convert | PASS | BE-T-104, J-7 | |
| 26, 27 global category, own sub-category | PASS | BE-T-104, J-7 | |
| 28 categories import | PASS | BE-T-104, live J-7 | not in the mocked J-7 |
| 29 to 31 brands, suppliers, export | PASS | BE-T-104, J-7 | export `suppliers-20261206.csv`, heading and 6 rows; phone numbers carry the leading apostrophe |
| 32 to 36 default tax, dialog, history | PASS | BE-T-104, J-7 | |
| 37 to 41 role, staff, "Staff 1 of 5", menu, "No access" | PASS | BE-T-104, J-7 | |
| 10 accept | Developer | | |

Final walk: 42/42 checks (41 steps and the rerun values). No wrong text found. axe (WCAG 2.2 A/AA, light, 1280 px) on profile, WhatsApp sheet, import preview, tax dialog and "No access": no violation. No `/v1` 5xx and no page error; the only 404 is `GET .../admin` for a company that has no Admin yet. The API log of that walk had no Error entry and none of the generated secrets. A first walk attempt had 6 failed checks, caused by the walk script (an ambiguous locator, and clicking faster than the page); one of them exposed F2.

## 6. Failures of the full integration run
| Test | Error | Failing line | Rerun |
|------|-------|--------------|-------|
| `RazorpayWebhookTests.ACompanySuspendedByItsSubscription_IsReactivatedByTheWebhook` (1 m 6 s) | `Assert.Empty` failed: the job reported `subscription-expiry: InvalidOperationException` | `SubscriptionTestBase.cs:80`, called from `RazorpayWebhookTests.cs:133`. Cause not in the output | PASS |
| `RazorpayWebhookTests.EventsThatDoNotMatch_AreIgnored_AndRecorded` | `NpgsqlException: The operation has timed out` | **admin set-up connection**: `PostgresFixture.OpenAdminAsync` line 122 (from `CreateDatabaseAsync` line 98). The final attempt of the new retry also timed out | PASS |
| `ExpiryJobTests.MonthlyPlanEndingToday_WithThreeGraceDays_SuspendsTheCompanyOnDayFour` | `InvalidOperationException` (transient failure), `NpgsqlException: Exception while reading from stream`, `TimeoutException` | elsewhere: `ApiFactory.CreateSchemaAsync` lines 93 and 94 (applying the schema) | PASS |

The changes to `PostgresFixture.cs` and `TestThreadPool.cs` reduce the failures (31, then 8, now 3) but do not remove them. The three failed 29 to 37 minutes into the run, when this verification was running nothing else. The second full run had none of them and took 22 min 38 s against 37 min 13 s. One green run does not show that the intermittent timeouts are gone.

## 7. Findings
| ID | Severity | Finding |
|----|----------|---------|
| F1 | medium (test reliability) | The full backend run is intermittently not green on this computer: 3 failures in the first run, none in the second (section 6) |
| T1 | high (blocks "Done when") | `e2e-live/onboarding.live.spec.ts`: after "Re-validate" it waits for "7 rows: 7 valid, 0 invalid", which is already on the page after the row fix. "Confirm import" is then clicked while the re-validation is in flight; the dialog opens and is removed when the job turns to `validating`. Failed at lines 119 (3 runs) and 121 (1 run) |
| T2 | medium (flaky) | Both J-7 specs click the page's "Import" link right after a menu click, before the new page has replaced the old one, so the previous master's import opens. `e2e/onboarding.spec.ts:224` failed once ("File: categories.csv" where brands were expected); the same loop is in the live spec. Waiting for the level 1 heading would settle it |
| T3 | medium | Live J-7 counts "Edit Food" before the global category list has loaded, so on a database that already has "Food" it tries to create it again and fails ("Another category here already has this name."). Its comment promises creation only when missing |
| T4 | medium (earlier milestone; file unchanged in this batch) | `e2e-live/subscriptions.live.spec.ts` `acceptInvite` reads only the newest mail to the address; "Payment received" is newer than the invite, so no link is found |
| F2 | low (product) | "Confirm import" stays enabled while a re-validation request is in flight; a very quick click shows the dialog and it vanishes. Nothing is sent. Disabling the button during the request would remove it |
| F3 | needs the developer's decision | Hallmark (`sloplint ... --scope app`): 34 FAIL, 5 REFLEX, 6 ANSWERED. 33 are gate 48 on the `.dark` token block of `index.css`: **tool false positive**, shown by running a scratch copy with only that selector changed to `[data-theme="dark"]`, where all 33 disappear (the tool treats only `html`, `:root`, `[data-theme]` and `@theme` as token blocks). 1 is gate 67, the uppercase side-menu group headings (`SideMenu.tsx:25`), which the approved mock-up `docs/design/ui-preview.html` also shows. Both gates are tier "floor", so UI-043 "Hallmark has no Floor finding" is not literally met; accepting these two is a decision to record. REFLEX 7b (pure white) is advisory |
| F4 | low (documents) | `docs/ui-scope.md` J-7 says "Staff 1 of 5" at the first visit of the subscription page; the screens, TS-020 and the demo show "0 of 5" first and "1 of 5" after the staff user is added |

## 8. Scans
| Tool | Result |
|------|--------|
| `dotnet list package --vulnerable --include-transitive` | PASS, no vulnerable package |
| `npm audit` (admin) | FINDINGS: 10 moderate, development only; 0 with `--omit=dev`; 0 high or critical |
| `run/secret-scan.ps1` | PASS |
| gitleaks 8.24.2 (Docker, no network): 208 changed and new files; built `dist/` | PASS, no leaks (history not rescanned) |
| Semgrep 1.186.0 (Docker; `p/csharp`, `p/typescript`, `p/security-audit`), changed source files without migrations, tests and the generated schema | PASS, 0 results in 121 files; incomplete in places: 4 partial-parsing warnings |

## 9. Manual checks left for the developer
1. `stop.cmd`, then `start.cmd` (applies the new migrations to the development database; a database that applied an earlier `Ms13CatalogueAndTax` or `Ms13ImportExport` must be recreated, demo section 1), then `smoke.cmd`.
2. Walk `docs/demo/MS-1.3.md` and accept or report (gate G-P / step 10).
3. Open an exported suppliers file (xlsx and CSV) in Microsoft Excel, with a supplier whose name starts with `=`: it shows as text and nothing is calculated.
4. Download a units template, fill it in Excel, save as xlsx and as "CSV UTF-8", upload both.
5. Upload a file near 5,000 rows and judge the waiting time.
6. Check the default change dialog wording and the import wizard with the keyboard; look at the new screens in light and dark on a phone.
7. CA confirmation of the seeded GST rates (OQ-31).
8. BE-M-001 (Razorpay test mode) is still pending from MS-1.2.
9. After WB-1.4.1: a product with its own rate keeps it when the default changes (MS-1.3 #3 on the database).

All throwaway containers (`wb134t-pg`, `wb134t-mail`), their volumes, processes and generated secrets were removed. The `kalgee-dev-*` containers, their database and volume were not touched. Temporary scripts and spec copies stayed outside the repository.

## 10. Addendum after the fixes (2026-12-06 09:00)
T1 to T4, F2 and F4 fixed. Live J-7 passed 3 of 3 on one fresh throwaway stack (the second and third runs on a database that already held Food); live J-6 passed 1/1; admin lint, typecheck, 423 unit tests, build and 123 mocked browser tests pass. Backend run 2 (810/810) stands: no backend code changed after it. F1 and F3 remain open (see HANDOFF).
