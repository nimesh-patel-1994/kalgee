# WB-1.3.3 test results: tax default changes, place of supply, import and export (2026-12-06)

Independent verification. Tree: uncommitted, base 45f2839. Release configuration. Verdict: **PASS** (findings in section 6). Run 2026-12-06 02:15 to 03:15 IST. No product code or test was changed.

## 1. Runs
| Check | Result |
|-------|--------|
| `dotnet build Kalgee.sln -c Release -warnaserror --no-incremental` | PASS, 0 warnings, 0 errors |
| `dotnet format Kalgee.sln --verify-no-changes` | PASS |
| `dotnet ef migrations has-pending-model-changes` | PASS, none |
| "Done when": `dotnet test Kalgee.sln -c Release --filter "Batch=WB-1.3.3"` | PASS 71/71 (architecture 1, unit 40, integration 30), 0 failed, 0 skipped |
| "Done when": admin `npm run lint`, `npm run typecheck` | PASS (token contrast 30 pairs) |
| "Done when": admin `npm test -- --run --coverage` | PASS 421/421 (43 files) |
| "Done when": admin `npm run e2e -- --grep @WB-1.3.3` | PASS 11/11 (axe light and dark, 390 and 1280 px) |
| admin `npm run build` | PASS, no source maps in `dist/` |
| "Done when": `dotnet list package --vulnerable --include-transitive` | PASS, no vulnerable package in any project |
| Full backend, one run with coverage: unit, architecture | PASS 266/266, 10/10 |
| Full backend, same run: integration (33 min 54 s) | **FAIL 501/528**, 27 failed, 0 skipped (section 5) |
| Rerun of the failed tests (by method name, so with the other cases of the same theories) | PASS 41/41 |
| Whole mocked browser suite (`npx playwright test --workers=6`) | PASS 106/106 |
| Live walk: real Release API and admin, cross-origin, throwaway database | PASS 1/1 on the second attempt (section 4) |
| API contract: `OpenApiContractTests` (full run); `npm run gen:api` against `src/api/schema.ts` | PASS; `docs/api-contract.yaml` unchanged against the base; the only difference of `schema.ts` against the base is one description line |
| `make-run-kit.ps1 -CheckOnly`, `run/start.ps1 -DryRun` | PASS (1 service, 2 apps, 0 warnings); nothing started |
| `run/smoke.ps1` | NOT RUN: the developer's apps are not running (`start.cmd`, then `smoke.cmd`) |
| Terraform, Flutter, mobile | Not applicable in PH-1 |

### Scenario IDs
Checked by running `--filter "Batch=WB-1.3.3&Scenario=<id>"` once per ID. Counts per ID (a class with two scenario traits counts under both):

| ID | 100 | 101 | 102 | 103 | 144 | 145 | 146 | 147 | 148 | 149 |
|----|-----|-----|-----|-----|-----|-----|-----|-----|-----|-----|
| Passed | 9 (unit 6, int. 3) | 1 | 5 | 3 | 1 | 5 | 33 | 12 | 1 | 1 |

UI-T-041 (3 tests), 042 (4), 043 (3), 072 (8), 073 (3): present in `tax-changes.test.tsx` and `imports.test.tsx`, passed in the 421.

## 2. Coverage (full run, unit and integration reports merged)
| Target | Measured |
|--------|----------|
| `Kalgee.Application` 80% lines | 96.0% (6102/6354): MET |
| `Kalgee.Domain` 80% lines | 97.3% (1081/1111): MET |
| `TaxCalculator`, `Gstin`, `PermissionSet` 100% branches | 8/8, 10/10, 2/2: MET |
| Infrastructure, Api (reported) | 93.3%, 93.4% lines |
| Import, export, spreadsheet and new tax files | 94.9% lines (1553/1636), 709/915 branches |
| Admin app (reported) | lines 95.01%, statements 92.79%, branches 86.99%, functions 91.23% |

The 27 failed tests of the coverage run were not added from the rerun, so these are lower bounds.

## 3. Acceptance criteria
| # | Criterion | Named tests | Live | Result |
|---|-----------|-------------|------|--------|
| 1 | Default 6+6, own 2.5+2.5, default 9+9: only products on the default change (REQ-062) | BE-T-144, UI-T-041 | Default change saved; "Products that followed it: 0" (no products exist) | PASS at policy and screen level. Database update of products and "apply to selected": NOT RUN, not built (OQ-21, WB-1.4.1, re-run in WB-1.4.4) |
| 2 | Seller 24, buyer 27: IGST (REQ-085 AC-2) | BE-T-100 | API: 100 at 18% gives IGST 18, total 118. No screen | PASS |
| 3 | One row with an unknown unit is marked, the others valid (REQ-022 AC-1) | BE-T-101, UI-T-042 | CSV from the template: `crate` invalid on `convertsTo`, 2 valid, nothing saved yet; fixed, re-validated, 3 valid | PASS |
| 4 | A confirmed import confirmed again imports nothing twice (REQ-022 AC-2) | BE-T-101, UI-T-042 | Double click: one request. Same key again: 202 replay; new key: 200 completed; units, conversions, job count and last update unchanged | PASS |
| 5 | Every supplier exported to Excel or CSV, no cell runs as a formula (REQ-022 AC-3) | BE-T-102, UI-T-043 | Both files hold both suppliers (one inactive); `'=1+1 Traders` and the `+91` phone prefixed; no formula element in the sheet | PASS |
| 6 | Default rate change records old, new, who, when and lists it (REQ-062 AC-3) | BE-T-145, UI-T-073 (audit trail: BE-T-143) | History row after reload: time, user, 12% to 18%; first save listed as "Not set"; two database rows | PASS |

BE-T-146 (limits), 147 (lifecycle, tenancy, permissions, restart), 148 (offboarding), 149 (cleanup) and 103 (the four definitions): all passed.

## 4. Live walk
Own containers `wb133t-pg` (55466) and `wb133t-mail` (11066/18066), API on 5096 with random generated secrets and a generated Super Admin (the developer's sign-in was not used), admin dev server on 5196 with `VITE_API_URL` pointing at the API, Chrome. Company and Admin made through the API, invite through Mailpit.

- Tax: 12% saved, 18% confirmed through the dialog (nothing written before "Change rate"), history as above.
- Templates: units and suppliers, xlsx and CSV, downloaded.
- Units import: unknown unit, fix, re-validate, confirm, confirm again.
- Export, browser time zone set a day ahead of the server: the saved name was the server's `suppliers-20261205.<ext>` and not the browser's own fallback day, so `Content-Disposition` is read across origins (`Access-Control-Expose-Headers: Retry-After,Content-Disposition`; `Cache-Control: no-store`).
- The exported xlsx uploaded again: 2 valid, 0 created, 0 updated, 2 unchanged.
- axe (WCAG 2.2 A/AA, light) on the dialog, history, upload, preview, fix dialog and result: no violation. No `/v1` 404 or 5xx; no error line in the API log; no generated password or master key in it.

The first attempt stopped at the "confirm again" step because the temporary spec read an empty request body from the browser; the steps before it had passed. Run again on fresh containers. Temporary spec, containers and their volumes removed.

## 5. Failures of the full integration run
| Tests | Cause seen |
|-------|------------|
| 26: `RazorpayOrderTests` (6), `PlanTests` (8), `RazorpayWebhookTests` (4), `ExpiryJobTests` (3), `ImpersonationTests`, `CompanyTests`, `TaxDefaultsTests.TheMasterConfiguration...`, `GlobalCategoryTests`, `DashboardTests` (1 each) | `Npgsql` / `System.TimeoutException` in the output. Why the connections time out on this computer is not established |
| 1: `DatabaseRoleGuardTests.Start_WithARoleThatIsNotASuperuserButHasTooMuch_Refuses` (bypassrls case, 35 s) | "No exception was thrown". No timeout in the captured output. Inferred only: the start check defers when the connection times out, which would give this result. Not established. The guard and its test are unchanged in this batch |

All passed in the rerun. None of the WB-1.3.3 filter tests failed in the "Done when" run.

## 6. Findings and observations
- F1 (medium, test reliability): the full integration run is not green in one pass on this computer (27 of 528 this time, 14 at WB-1.3.2) and takes 34 minutes (30 at WB-1.3.2). One failure is a security start-up check with a symptom other than a timeout.
- F2 (low, documents): test names carry scenario IDs, not `REQ-nnn AC-n`; the table in section 3 is the mapping. The traceability row of REQ-022 lists no test yet, and `docs/requirements.md` still tags REQ-022 NEW while traceability shows IN-PROGRESS.
- F3 (low): `npm audit` in `apps/admin` reports 10 moderate findings in development packages (shadcn, ts-morph, typescript-eslint, minimatch chain); 0 with `--omit=dev`.
- Recorded shortcuts, not failures: rate history shows the last 12 months (UI-058); validation holds row locks for the whole pass and one worker serves all companies (BE-046); no products follow a default change yet (BE-066).
- Not measured here: time and memory of a 5,000-row import end to end; a workbook saved by Microsoft Excel itself (the xlsx files tested were written by the application's library or built by tests).

## 7. Scans and licences
| Tool | Result |
|------|--------|
| `dotnet list package --vulnerable --include-transitive` | PASS |
| `npm audit` (admin) | FINDINGS: 10 moderate, development only; 0 high or critical |
| `run/secret-scan.ps1` | PASS |
| gitleaks 8.24.2 (Docker, no network): changed and new files; built `dist/` | PASS, no leaks (history not rescanned) |
| Semgrep (Docker; `p/csharp`, `p/typescript`, `p/security-audit`), 120 changed source files | PASS, 0 results; incomplete in places: 12 warnings (rule timeouts and partial parsing of some C# files) |
| Licences (OQ-34) | ClosedXML 0.105.1 `MIT`, CsvHelper 33.1.0 `MS-PL OR Apache-2.0`, read from the package manifests; they match CHG-080 and `Directory.Packages.props` |

## 8. Manual checks left for the developer
1. `start.cmd` (applies the new migrations to the development database), then `smoke.cmd`. A database that applied `Ms13CatalogueAndTax` before CHG-077 must be recreated.
2. Open an exported suppliers file (xlsx and CSV) in Microsoft Excel with a supplier whose name starts with `=`: it shows as text and nothing is calculated.
3. Download a units template, fill it in Excel, save it as xlsx and as "CSV UTF-8", upload both. The plain "CSV (Comma delimited)" format with non-English letters is expected to be refused as not UTF-8.
4. Upload a file near 5,000 rows and judge the waiting time.
5. Change the default tax rate once and check the dialog wording and the history; check the import wizard with the keyboard.
6. CA confirmation of the seeded GST rates (OQ-31).
7. After WB-1.4.1: a product with its own rate keeps it when the default changes (criterion 1 on the database).

## 9. After this run: review round 3 fixes (CHG-085)
The third review round, run beside this test, found three gaps in the xlsx checks (data validation range lists and column spans not bounded; a hyperlink limit low enough to refuse ordinary supplier files). They were fixed afterwards by the orchestrating session; no fourth review round (the loop stops after 3). Rerun after the fix: Release build with warnings as errors and format check PASS; batch filter 76/76 (architecture 1, unit 45, integration 30), 0 skipped; unit 271/271; architecture 10/10. The full integration run and the admin checks were not repeated (no admin file changed). F2 is closed for traceability and the REQ-022 tag; test names still carry scenario IDs.
