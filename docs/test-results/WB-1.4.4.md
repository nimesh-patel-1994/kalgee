# WB-1.4.4 test results (2026-12-12)

Tree: uncommitted, base 987a195. Verdict: **PASS (MANUAL PENDING)**. The first round failed on product defect D1; it is fixed and live J-8 now passes.

## 1. "Done when" check
| Part | Result |
|------|--------|
| `dotnet test Kalgee.sln` | PASS, 968 passed (verified before this report, not re-run) |
| admin lint, typecheck, `npm run e2e` | PASS after the D1 fix, 161 of 161 e2e |
| admin unit tests | Full suite 508 passed before the D1 fix (not re-run); product tests 36 of 36 after it |
| axe sweep of the PH-1 screens | PASS (verified before, not re-run) |
| gitleaks, Semgrep, osv-scanner, npm audit, .NET vulnerable packages | PASS (verified before, not re-run) |
| Code review and fixes | Done before this report |
| oasdiff | Not needed: `api-contract.yaml` and `api-contract.approved.yaml` are identical |
| Live J-8 on a throwaway database | **PASS** after the D1 fix (section 2) |
| `run/smoke.ps1` on a throwaway stack | PASS: both health URLs and the sign-in journey. `run/smoke-report.md` restored |
| Hallmark, static tier (`sloplint apps/admin/src --scope app`, skill in `.claude/skills/hallmark`) | PASS: 0 FAIL, 1 REFLEX (7b pure white), 2 WARN (gate 70, floor tier, on a success message), 9 ANSWERED |
| Hallmark, render tier, light and dark at 375 and 1280 px | NOT RUN (the screens need a sign-in) |
| `make-run-kit.ps1 -CheckOnly`, `run/start.ps1 -DryRun` | PASS (1 service, 2 apps, 0 warnings); nothing started |
| Terraform, Flutter, mobile | Not applicable in PH-1 |

Admin coverage, from the report in `apps/admin/coverage` (2026-12-12): statements 93.7%, branches 83.3%, functions 89.9%. Backend coverage was not measured in this report.

## 2. Live J-8 (Chrome, `products.live.spec.ts`)
Own PostgreSQL 17 and Mailpit containers, roles and 25 migrations on a fresh database before each attempt, Release API, admin dev server on 5183, generated values only.

First round, before the fix:

| Attempt | Stopped at | Cause |
|---------|-----------|-------|
| 1 | New unit dialog | Spec: "Decimals" is a select, not a text field. Fixed |
| 2 | Products, "Import" | Spec: the header and the empty-list button both match until the new list loads. Fixed with `.first()` |
| 3 | Menu "Products" from the Food product page | **Product defect D1** |

After the D1 fix, on fresh databases:

| Run | Result |
|-----|--------|
| 1 | Passed every step up to the label print, then stopped: spec read a request body that Chrome exposes only for intercepted requests. Fixed in the spec |
| 2 | **PASS**, the whole journey (1.4 min) |

One more run between the rounds was used only to create data for diagnosing D1; it stopped at D1 as expected.

## 3. Findings
| ID | Severity | Finding |
|----|----------|---------|
| D1 | high, **fixed** | Leaving an unedited Food product showed "Discard unsaved changes?". Cause: an unfilled compliance field (live: `countryOfOrigin`) is not stored, but its input holds `''`, so the form differed from its starting values once any change event made it compare. Fix: the form starts with `''` for every compliance field (`values.ts` `toValues`, `ProductForm.tsx`). Test "UI-T-045: a Food product with unfilled compliance fields asks only when something differs" fails without the fix and passes with it; it also checks that a real edit still prompts |

## 4. Acceptance criterion
| Criterion | Result |
|-----------|--------|
| The Phase 1 demo script works step by step and the developer accepts the phase | MANUAL PENDING |

## 5. Manual checks for the developer
1. `stop.cmd`, `start.cmd`, `smoke.cmd`.
2. Walk `docs/demo/PH-1.md` and accept or report (gate G-P).
3. Step 28: print the barcode labels at 100% and scan one code.
4. Look at the PH-1 screens in light and dark on a narrow and a wide window.
5. The open decisions in section 10 of the demo script.

All throwaway containers (`wb144t-pg`, `wb144t-mail`), their volumes, processes and generated values were removed. The `kalgee-dev-*` containers and database were not touched.

## 6. Re-check after the API security fixes (2026-12-12)
Fresh throwaway stack (25 migrations), Release API rebuilt (0 warnings). `ASPNETCORE_ENVIRONMENT=Development`, no `Auth__SigningKey` set, and an empty `APPDATA` for the API so no user-secrets file was read. One run each; no unit or .NET suites.

| Check | Result |
|-------|--------|
| API start without a configured signing key | PASS: healthy, sign-in worked |
| `run/smoke.ps1` | PASS, report restored (journey 25 s; 8 s on 2026-12-12 earlier run) |
| Live J-8 | **FAIL** at "Create plan", near the start: the form was still saving when the 5 s expectation ran out. The plan was saved in the database. The rest of the journey did not run |

Cause of the J-8 failure is not established; it was not re-run. In the smoke run the API logged `POST /v1/auth/login` at 13.8 s, so the API or this computer was slow. A follow-up timing of sign-in did not work (the request answered 400), so slowness from the security changes is neither shown nor ruled out. Run J-8 again before closing the batch.

## 7. Slowness: security fixes or machine (2026-12-12). Verdict: the machine
This replaces the J-8 result of section 6: **live J-8 PASSES** after the security fixes. Overall: PASS (MANUAL PENDING).

Side by side on one throwaway PostgreSQL, 80 calls of each kind per build, alternating. "Without" is a scratch copy with the security hunks of `Program.cs` and the orphan-file cleanup job removed. Other security changes were in both builds. Times in ms.

| Call | With fixes: median / p95 / max | Without: median / p95 / max |
|------|-------------------------------|------------------------------|
| Sign-in | 236 / 642 / 1139 | 233 / 656 / 1117 |
| Create plan | 267 / 886 / 1003 | 275 / 661 / 2017 |
| Create role | 262 / 690 / 1066 | 275 / 934 / 1939 |

The security fixes add no measurable time. PostgreSQL itself logged `COMMIT` statements of 1.0 to 1.7 s (17 over 1 s during the passing run) and checkpoints of a few buffers taking up to 2.8 s: slow disk sync inside Docker on this computer. A save that commits more than once can then pass the 5 s default of the browser test. A 64 KB fsync on the Windows disk took at most 7 ms. CPU load could not be sampled (the Windows performance classes are broken on this computer).

| Live J-8 run | Result |
|--------------|--------|
| 1, spec unchanged | Failed at "Save role": the role was saved, no response within 5 s |
| 2, spec unchanged | Failed waiting for a loading indicator |
| 3, expectation timeout 20 s in `products.live.spec.ts` | **PASS** (1.4 min; 199 requests, median 24 ms, p95 1.6 s, max 3.8 s) |

No product code changed.
