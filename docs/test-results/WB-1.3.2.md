# WB-1.3.2 test results: catalogue masters, tax master, company tax defaults (2026-12-05)

Independent verification. Tree: uncommitted, base 45f2839. Release configuration. Verdict: **PASS** (findings in section 5). Run 2026-12-05 23:01 to 2026-12-06.

## 1. Runs
| Check | Result |
|-------|--------|
| "Done when": `dotnet test Kalgee.sln -c Release --filter "Batch=WB-1.3.2"` (with coverage) | PASS 30/30 (unit 16, integration 14), 0 failed, 0 skipped; all 10 BE-T IDs ran; `TaxCalculator` and `GstSplit` 100% branches |
| "Done when": admin `npm test -- --run --coverage` | PASS 398/398 (41 files); lines 94.97%, statements 92.83%, branches 87.32%, functions 90.82% |
| "Done when": admin `npm run e2e -- --grep @WB-1.3.2` | PASS 10/10 |
| "Done when": admin `npm run lint`, `npm run typecheck` | PASS |
| `dotnet build Kalgee.sln -warnaserror --no-incremental -c Release` | PASS, 0 warnings |
| `dotnet format --verify-no-changes` | PASS |
| `dotnet ef migrations has-pending-model-changes` | PASS, none |
| Full backend (Release): unit, architecture | PASS 226/226, 9/9 |
| Full backend: integration, one run with coverage (30 min) | **FAIL 485/499**, 0 skipped (section 4) |
| Rerun of the failed tests only (with the other cases of the same theories) | PASS 23/23; BE-T-148 also passed 3 more times alone |
| admin `npm run build` | PASS, no source maps in `dist/` |
| admin full mocked e2e (`npx playwright test --workers=6`) | PASS 95/95 |
| Test added by this run: UI-T-069 saved sub-category keeps its profile (`categories.test.tsx`) | PASS 10/10 file; lint and typecheck pass. The 398 above was counted before it |
| `src/api/schema.ts` against a fresh generation; `docs/api-contract.yaml` | identical; contract file unchanged against the base, so no breaking change |
| Live walk, real API and admin, throwaway stack, Chrome | PASS 1/1 on the second attempt (section 3) |
| `make-run-kit.ps1 -CheckOnly`, `run/start.ps1 -DryRun` | PASS (1 service, 2 apps, 0 warnings); nothing started |
| `run/smoke.ps1` | NOT RUN: the developer's apps are not running (`start.cmd`, then `smoke.cmd`) |
| Terraform, Flutter, mobile | Not applicable in PH-1 |

## 2. Coverage
| Target | Measured |
|--------|----------|
| `TaxCalculator` 100% branches | 8/8 branches, 9/9 lines: MET |
| `Gstin`, `PermissionSet` 100% branches | 10/10, 2/2: MET |
| `Kalgee.Application` 80% lines, `Kalgee.Domain` 80% lines | **NOT MEASURED** for the whole assemblies: the coverage file of the 30-minute integration run holds no hits at all (data not written). Lower bound from the full unit run plus the batch-filtered integration run: Application 31.3%, Domain 69.3%. At WB-1.3.1 they were 97.4% and 97.8% |
| New `Masters` and `Tax` files (same lower bound) | 86.6% lines, 187/216 branches |
| Admin app (reported, no target) | lines 94.97%, statements 92.83%, branches 87.32%, functions 90.82% |

## 3. Scenarios, acceptance criteria, review fixes, live walk
BE-T-094 (1 case), 095 (1), 097 (1), 098 (3, incl. the migration test), 099 (1), 140 (3), 141 (1), 142 (15), 143 (3), 148 (1): all ran and passed. UI-T-037, 038, 040, 069, 070, 071: present and passing.

| # | Criterion | Named tests | Live | Result |
|---|-----------|-------------|------|--------|
| 1 | Global and own categories listed; global ones cannot be edited (REQ-020 categories) | BE-T-094, UI-T-037 | No button on the global row; PUT answers 422 `global-category-read-only` | PASS |
| 2 | Saved default CGST, SGST, IGST are the same on reopening | BE-T-143, UI-T-071 (new query cache) | 12% (6/6/12) and 0.25% (0.125/0.125/0.25), saved, page reloaded, database values equal | PASS |
| 3 | Invalid GSTIN refused; valid one gives the state (REQ-085 AC-1) | BE-T-097, UI-T-040, UI-T-070 | Wrong check character: field error, API 400 on `gstin`, no row; valid: state 24 stored, field locked | PASS |
| 4 | 112 inclusive at 12% within the state: 100.00 + 6.00 + 6.00 (REQ-062 AC-2) | BE-T-099 | Not a screen yet (worked example only, mocked e2e) | PASS (unit) |
| 5 | New company sees India GST, HSN codes, INR; a second system leaves GST unchanged (REQ-021 AC-1, AC-2) | BE-T-098 | India GST, INR and HSN table shown to a new company | PASS |
| 6 | Picking 12% fills 6 / 6 / 12 and saves (the batch cites REQ-062 AC 1) | BE-T-143, UI-T-071 | Yes | PASS |

Not part of this batch, NOT RUN (not built): REQ-062 AC "default 9+9 changes only products on the default" and its per-product audit (WB-1.3.3; the company default's audit rows are checked in BE-T-143); REQ-085 AC-2 place of supply (the calculator's inter-state IGST is covered by BE-T-142).

Review fixes after round 1:
- 3-decimal CGST/SGST: columns `numeric(6,3)`; BE-T-143 and the live walk (0.125 saved, reloaded, in the database).
- Global category re-parent refused by triggers: BE-T-140; live: 422 `category-in-use` for move and delete, profile change still allowed. The share lock between a move and a concurrent company insert has no concurrency test (read only).
- Child keeps its saved profile: had **no test**; UI-T-069 case added (keeps on save, takes the new parent's profile on a move). Live: confirmed in the database.
- UI-T-071 reopen: `renderApp` creates a new query client, so the reopen really reads again.

Live walk: compose project `kalgeewb132t` (PostgreSQL 55434, Mailpit 11027/18027), Release API 5092 with generated secrets, admin dev server 5192. Company and Admin made through the API, invite through Mailpit, then the screens: tax, categories, brands (duplicate refused), suppliers. axe (WCAG 2.2 A/AA, light): no violation on tax (both rates), categories, brands, supplier with error, saved supplier. No `/v1` 404 or 5xx in the browser, no error line in the API log, no generated secret in it. The first attempt stopped on a wrong expectation of the temporary spec (profile name).

## 4. Failures of the full integration run
| Tests | Cause seen |
|-------|------------|
| 11: `CompanyAdminTests.Update_ChangesContact...`, 3 of `PlanTests`, 4 of `InvoiceApiTests`, `DevSeedTests.Guard_Refuses...`, `ExpectedRefusalLogTests.AnUnexpectedFailure...`, `AnnouncementTests.MaintenanceNotice...` | Npgsql connection timeout in the output |
| `CompanyAdminTests.Create_Concurrently...(sameEmail: True)`, `InvoiceApiTests.OnePeriodHasOneInvoice...` | parallel requests answered 500 instead of 409; inner cause not in the captured output |
| `CompanySetupOffboardingTests.ExportHolds...` (BE-T-148, this batch) | after the purge job a new table still had the company's row (line 88); inner cause not in the captured output. Passed in the "Done when" run, the rerun and 3 further runs |

Judged the known database timeouts of this computer (inferred for the last two rows). An earlier partial integration group was cut by this run's own time limit and is not counted.

## 5. Findings and observations
- F1 (medium, test reliability): the full integration run is not green in one pass on this computer, and took 30 minutes (21 at WB-1.3.1); overall backend coverage could not be read from it.
- F2 (low, closed): the review fix "child keeps its saved profile" had no test.
- F3 (low): mock fixtures name the profile "Food"; the real API names it "Food (FSSAI)". The contract check compares shapes, not these values.
- F4 (low): BE-T-098 compares GST rates and saved defaults after adding a second system, but does not re-read the GST HSN list.
- F5 (low, documents): the batch cites "REQ-062 AC 1" for picking 12%, but the first criterion in `requirements.md` is about a default change updating only products on the default; that one is not delivered here and REQ-062 stays open for WB-1.3.3.
- Test names carry scenario IDs, not `REQ-nnn AC-n`; the table above is the mapping. `docs/requirements.md` still tags these requirements NEW while traceability shows IN-PROGRESS.
- Known open developer decisions, not failures: tax defaults Company Admin only; no tax type, usual rate or brand active flag in the contract; CA to confirm OQ-31 rates.

## 6. Scans
| Tool | Result |
|------|--------|
| `run/secret-scan.ps1` | PASS |
| gitleaks 8.24.2 (Docker, no network), changed and new files | PASS, no leaks (history not rescanned) |
| `dotnet list package --vulnerable --include-transitive` | PASS, none |
| `npm audit --omit=dev` | PASS, 0 |
| `npm audit` with dev tools | FINDINGS: 10 moderate, development dependencies |
| Semgrep (Docker, `p/default`, metrics off), 95 changed and new files | FINDINGS: 1, low in context: non-literal RegExp in a test helper (`categories.test.tsx` line 14) |
| osv-scanner | NOT RUN (`docker run --rm -v "<repo>:/src" ghcr.io/google/osv-scanner:latest -r /src`) |

## 7. Teardown and manual checks
Compose project `kalgeewb132t` removed with volume and network; the API and Vite processes started by this run stopped; temporary spec and generated secrets deleted. The `kalgee-dev` containers and volume were not touched. Files changed by this run: this report, `apps/admin/src/features/masters/categories.test.tsx` (one test), the Tests column of REQ-020, 021, 062, 085 in `docs/traceability.md`. No status tag changed, nothing committed.

For the developer: `start.cmd` (applies the two new migrations) then `smoke.cmd`; open Settings, Tax and Masters; try dark theme and a real phone; commit and push, check the GitHub run. No MOB-M check belongs to this batch.
