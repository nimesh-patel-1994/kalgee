# WB-1.3.1 test results: company settings, Master Configuration, subscription view, units (2026-12-05)

Tree: uncommitted, base 2a0d181, after both reviews and one fix round. Release configuration (a developer API process holds the Debug binaries; it was not touched). Docker running. No product code was changed and nothing was committed by this run. Verdict: **PASS**, with one finding on acceptance criterion #1 for the developer to decide (section 5, F1). See section 7.

## 1. Runs
| Check | Result |
|-------|--------|
| "Done when": `dotnet test Kalgee.sln -c Release --filter "Batch=WB-1.3.1"` | PASS 42/42 (unit 28, integration 14), 0 failed, 0 skipped. The architecture project has no test with this trait |
| "Done when": admin `npm test` (run once, with `--run --coverage`) | PASS 365/365 (37 files), 0 skipped |
| "Done when": admin `npm run e2e -- --grep @WB-1.3.1` (run as `npx playwright test --grep`) | PASS 10/10 |
| "Done when": admin `npm run lint`, `npm run typecheck` | PASS; 30 colour pairs meet WCAG 2.2 AA in both themes |
| `dotnet build -warnaserror --no-incremental -c Release` | PASS, 0 warnings |
| `dotnet format --verify-no-changes` | PASS |
| `dotnet ef migrations has-pending-model-changes` | PASS, none |
| `dotnet test Kalgee.sln -c Release`, full run with coverage, nothing heavy beside it | **FAIL 700/705**: architecture 9/9, unit 210/210, integration 481/486, 0 skipped (section 4) |
| Rerun of the failed tests only | PASS 6/6 (the 5 failed cases and the second case of the same theory) |
| admin `npm run build` | PASS, no source maps in `dist/` |
| admin `npm run e2e` (full, mock API, `--workers=3`) | PASS 85/85 |
| `src/api/schema.ts` against a fresh generation from the contract | PASS, identical |
| oasdiff (pinned image, `--pull never`, no network), approved against current contract | PASS, no breaking change (the two files are identical) |
| Contract tests (mock and real API against the contract) | PASS, part of the full backend run and typecheck |
| Live walk of the four screens against the real API, throwaway stack, Chrome | PASS 1/1 on the third attempt (section 3) |
| `make-run-kit.ps1 -CheckOnly`, `run/start.ps1 -DryRun` | PASS (1 service, 2 apps, 0 warnings); nothing started |
| `run/smoke.ps1` | NOT RUN: the developer's apps are not running (`start.cmd`, then `smoke.cmd`). The `@smoke` tag is present |
| Terraform, Flutter, mobile build | Not applicable in PH-1 |

Not run: Edge, GitHub CI, the earlier live journeys in `e2e-live/`.

## 2. Coverage (first full run, the three test projects merged; generated and migration files left out)
| Target | Measured |
|--------|----------|
| `Kalgee.Application` 80% lines | 97.4%: MET |
| `Kalgee.Domain` 80% lines | 97.8%: MET |
| `Gstin`, `PermissionSet` 100% branches | 10/10, 2/2: MET |
| `FefoAllocator`, `TaxCalculator` 100% branches | not built yet |
| Api, Infrastructure (reported) | 92.7%, 96.5% |
| New `CompanySetup` and `Masters` files (reported) | 97.6% lines; `FeatureState` 12/12 branches |
| Admin app (reported, no target) | lines 94.8%, statements 92.63%, branches 87.21%, functions 90.55% |
| Lowest new admin files | `secret-field.tsx` 71% lines, `FeatureSheet.tsx` 78% lines |

## 3. Scenarios, acceptance criteria and the live walk

### Scenarios
| ID | Tests (cases run) | Result |
|----|-------------------|--------|
| BE-T-091 | `CompanySettingsTests` profile and logo (2) | PASS |
| BE-T-092 | `MasterConfigurationTests` WhatsApp, store features and CA pack (2) | PASS |
| BE-T-093 | `MySubscriptionTests` (2) | PASS |
| BE-T-096 | `UnitConverterTests` (8) | PASS |
| BE-T-135 | `CompanySettingsTests` defaults, save, idle override (1) | PASS |
| BE-T-136 | `CompanySettingsTests` bank account number (1) | PASS |
| BE-T-137 | `FeatureStateTests` (20) | PASS |
| BE-T-138 | `MasterConfigurationTests` keys per company, refused save, no secret store (3) | PASS |
| BE-T-139 | `UnitEndpointTests` (2) | PASS |
| BE-T-148 | `CompanySetupOffboardingTests` (1) | PASS |
| UI-T-034 | `company-settings.test.tsx` (3) | PASS |
| UI-T-035 | `master-configuration.test.tsx` (3) | PASS |
| UI-T-036 | `subscription-summary.test.tsx` (4) | PASS |
| UI-T-039 | `units.test.tsx` (9) | PASS |
| UI-T-067 | `company-settings.test.tsx` (7) | PASS |
| UI-T-068 | `master-configuration.test.tsx` (6) | PASS |

### Batch acceptance criteria
| # | Criterion | Requirement | Named tests | Live (real API) | Result |
|---|-----------|-------------|-------------|-----------------|--------|
| 1 | WhatsApp on without keys stays inactive and says keys are needed | REQ-060 AC-1 | BE-T-092, UI-T-035 | New company: stays inactive but says "Details needed". With provider and phone number ID saved and no key: "Keys needed", also after reload | PASS, with finding F1 |
| 2 | Saved keys: only the last 4 characters after reload | REQ-060 AC-2 | BE-T-092, UI-T-068 | "Saved, ends in ...", no input, full key not in the page or any `/v1/company` response | PASS |
| 3 | 1 box = 12 pcs, 2 boxes are 24 pcs | batch (REQ-020 units) | BE-T-096, UI-T-039 | "2 box = 24 pcs" | PASS |
| 4 | 5-staff plan with 3 staff users shows 3 of 5 and the renewal date | REQ-059 AC-2 | BE-T-093, UI-T-036 | "Staff 3 of 5" (all invited); renewal date shown 5 Jan 2027, equal to end date + 1 from the database | PASS |
| 5 | A staff user with every permission is refused Master Configuration | REQ-060 AC-3 | BE-T-092, UI-T-035 | No menu entry, "No access" page, 403 from master configuration, settings and subscription reads | PASS |
| 6 | FEFO and "no negative stock" shown, not changeable | REQ-059 AC-1 | BE-T-091, UI-T-034 | Both "Always on"; no input, button or switch in the region | PASS |
| 7 | Saved bank account number: only last 4 returned, stored encrypted | REQ-NFR-008 AC-1 (part) | BE-T-136, UI-T-067 | Last 4 after reload; stored under a `company:` scope in `secret_values`; number and key not in clear in `secret_values`, `company_settings`, `master_configuration` or `audit_log` | PASS |

REQ-NFR-008 AC-2 (another staff member's salary or bank details): NOT RUN, not built (PH-3). REQ-020 is shared with WB-1.3.2; only its units part was verified.

Test names use scenario references (`BE-T-nnn` trait, `UI-T-nnn` title), not the `REQ-nnn AC-n` prefix; the tables above are the mapping.

### Live walk
Throwaway stack: compose project `kalgeewb131t` (PostgreSQL on 55433, Mailpit on 11026/18026, own volume), the Release API on 5091 with generated keys and passwords, the admin dev server on 5191, local file storage in a temporary folder. A temporary Playwright spec created a plan (5 staff), a company, its Admin, a role with every permission and 3 staff through the screens.

- Company settings: bank details saved and reloaded; invoice prefix saved and reloaded, next-number preview follows it; stock rules fixed.
- Master Configuration: WhatsApp without anything, with details only, then with a key (Active, still Active after reload). "Cash on delivery": "Not in your plan", switch disabled.
- Subscription page: plan name, 3 of 5, renewal date.
- Units: created pcs and box (1 box = 12 pcs), converted 2 box; deleting pcs is refused ("in use").
- axe (WCAG 2.2 A/AA, light theme): no violation on bank, invoices, stock rules, Master Configuration, the saved feature sheet, subscription and units.
- No 5xx answer. API log: no error entry, and none of the generated account numbers, keys or passwords of the last attempt. Audit: `secret-saved` events present.

The first two attempts stopped on wrong expectations in the temporary spec (the first on F1; the second filled "Decimals" as a text box although it is a list). Both were mistakes of the spec, apart from F1 itself.

## 4. Failures of the full run
| Test | Cause seen |
|------|------------|
| `ExpiryJobTests.CompaniesWithoutASubscriptionAndDeletedOnes_AreLeftAlone` | Npgsql timeout in `PostgresFixture.CreateDatabaseAsync` (test setup) |
| `ExpiryJobTests.Renew_LiftsASubscriptionSuspensionButNotAManualOne` | the same |
| `HealthTests.Health_DatabaseUp_Returns200Healthy` | Npgsql timeout in `ApiFactory.CreateSchemaAsync` (test setup) |
| `SecurityHeadersTests.Get_Response_CarriesEverySec010Header(path: "/health")` | the same |
| `MilestoneJourneyTests.Journey_TrialActiveExpiringGraceSuspended_AndPaymentsRenewIt` | 2 of 25 job runs recorded `InvalidOperationException` (expiry and reminder jobs, nothing due processed); line 116. The other four failures show this exception type wrapping an Npgsql timeout; for this one the inner cause is not recorded |

All passed on the rerun. Judged the known database timeouts of this computer, not a product defect of this batch. They remain a flakiness risk; the integration project took 21 minutes.

## 5. Findings and observations
- **F1 (medium, developer decision): on a company that has saved nothing, switching WhatsApp on says "Details needed", not "keys are needed".** Toast: "WhatsApp switched on. It stays inactive: Details needed." The feature does stay inactive. This follows TS-012 step 7 (a missing field is checked before a missing key), and "Keys needed" appears once provider and phone number ID are saved. The tests of criterion #1 do not show the empty case: BE-T-092 sends the fields with the switch, and the mock data of UI-T-035 and the browser journey already hold them. SMS follows the same rule by its definition (not walked). Options: accept and reword the criterion ("says what is missing"), or change the rule or the label (for example "Details and keys needed") through `/bug` or `/feature`.
- `docs/requirements.md` still tags REQ-020, REQ-059, REQ-060 and REQ-NFR-008 `NEW`, while `docs/traceability.md` shows their rows IN-PROGRESS. For the orchestrator.

## 6. Scans
| Tool | Result |
|------|--------|
| `run/secret-scan.ps1` | PASS |
| gitleaks 8.24.2 (Docker, no network): changed and new files (118), history (16 commits) | PASS, no leaks |
| `dotnet list package --vulnerable --include-transitive` | PASS, none |
| `npm audit --omit=dev` | PASS, 0 |
| `npm audit` with dev tools | FINDINGS: 10 moderate, development dependencies only |
| Semgrep (Docker, `p/default`, metrics off), changed and new files | PASS, 0 findings (279 rules, 101 files) |
| osv-scanner | NOT RUN (local image: `docker run --rm -v "<repo>:/src" ghcr.io/google/osv-scanner:latest -r /src`) |

**F1 follow-up (2026-12-05 21:29, CHG-074):** the developer chose to change the message. The admin app now says "Details and keys needed". Builder-run checks after the change: lint, typecheck, 366 unit tests, build, 85 mocked browser tests pass; not re-tested independently or against the real API.

## 7. Verdict, manual checks and teardown
**PASS.** The "Done when" check passes: all 10 BE-T and 6 UI-T scenarios exist and ran, 0 failed, 0 skipped. The full backend run had 5 failures that passed alone (section 4). Criteria 2 to 7 pass on tests and on the real API; criterion #1 passes where only the key is missing, with F1 open. No `MOB-M` or provider check belongs to this batch. No status tag was changed.

Checks for the developer (not run here):
1. `start.cmd` (it applies the two new migrations to your local database), then `smoke.cmd`.
2. Saving keys or the bank account number needs `Secrets:MasterKey` in user secrets (see `.env.example`). Keep the same value.
3. As Company Admin: Settings, Company (save bank details and reload); Master Configuration (switch WhatsApp on; decide on F1; save made-up details and key); Subscription; Masters, Units (1 box = 12 pcs, convert 2).
4. As a staff user: Master Configuration is not in the menu and its address shows "No access".
5. Try the four screens in the dark theme and at phone width on a real phone browser (automated at 375 px only).
6. Commit and push; check the GitHub run.

Teardown: compose project `kalgeewb131t` removed with its volume and network; the two processes started by this run stopped; the temporary spec, generated values, storage and logs deleted. The `kalgee-dev` containers and volume were not touched.
