# Test results: WB-1.1.3 Roles, permissions, staff users and audit trail (PH-1, MS-1.1), round 1 of 3

Date: 2026-11-29. Verifier: tester agent (independent). **Verdict: PASS.** The three batch acceptance criteria, BE-T-041 to BE-T-057, UI-T-010 to UI-T-015 and journey J-3 pass. Parts that depend on screens or features of later batches are NOT RUN (section 4). No device or manual check belongs to this batch. Findings are in section 6.

## 1. Mechanical checks (re-run on the uncommitted working tree)
| Check | Result |
|-------|--------|
| `dotnet build -warnaserror --no-incremental`, `dotnet format --verify-no-changes` | PASS (0 warnings, format exit 0) |
| `dotnet test` | PASS 289: architecture 8, unit 94, integration 187, 0 failed, 0 skipped |
| admin `npm run lint` (eslint, token contrast), `npm run typecheck` | PASS (also after the verifier's test changes) |
| admin vitest with coverage | PASS (see coverage below) |
| admin `npm run build` | PASS |
| Playwright, mocked API (`npm run e2e`) | PASS 33/33, axe specs included; repeated 10 times with 14 workers: 330/330 |
| Hallmark source lint (`sloplint.mjs apps/admin/src apps/admin/index.html --scope app`) | PASS: 0 FAIL, 4 WARN, 6 waived (render tier not run) |
| `run/secret-scan.ps1` | PASS: nothing found (repeated after this file was written) |
| `run/start.ps1 -DryRun`; `make-run-kit.ps1 -CheckOnly` | PASS: 1 service, api (5000) and admin (5173), 0 warnings, no secrets printed, no cloud commands |
| `smoke.cmd` | Pending for the developer (apps not running): `start.cmd` then `smoke.cmd` |
| Terraform, mobile, Flutter web | n/a in this batch |

## 2. Coverage
| Target (backend-scope.md) | Measured (all three test projects merged, line) | Status |
|---------------------------|-------------------------------------------------|--------|
| `Kalgee.Application` 80% | 95.6% (1694/1772) | MET |
| `Kalgee.Domain` 80% | 97.7% (336/344) | MET |
| 100% branch on `PermissionSet` | 2/2 branches, 23/23 lines | MET |
| 100% branch on Gstin, FefoAllocator, TaxCalculator | classes not built yet | n/a |
| Info: Infrastructure, Api, Migrations | 89.3%, 80.2%, 99.7% | no target |

Admin (no numeric target): statements 95.62% (1006/1052), branches 89.49% (750/838), functions 94.45% (392/415), lines 96.81% (851/879).

## 3. Live journeys against the real API
Stack: own compose project `kalgeeverify113` (own volume; ports 55432, 51025, 58025), migrations applied to an empty database, API on 5155, admin dev server on 5183, Super Admin seeded from environment configuration with a random password. No API creates companies or Company Admins yet, so two companies and their admins were inserted by SQL in that throwaway database (company A admin on a Super Admin role without `export`, company B admin on the system role). Spec `apps/admin/e2e-live/access.live.spec.ts` (new), Chrome 9/9; setup and the `@smoke` test also in Edge 2/2.

| Check | Result | Notes |
|-------|--------|-------|
| Super Admin creates a Company Admin role without export | PASS | by API |
| Export cannot be granted (screen, create and edit by API) | PASS | cell disabled; 422 `permission-not-grantable` with `refused: [products/export]`; role unchanged; no export row in company A |
| J-3: role "Viewer" (`staff:view`, `products:view`), staff created, invite email in Mailpit, set password, sign in | PASS | sign-in before set-password: 401 `invalid-credentials`; invite link on the admin base URL |
| View-only staff: menu, controls, direct URLs | PASS | Staff shown, Roles hidden, no add, edit, delete, deactivate, activate, save or History control; five forbidden paths show the 403 page |
| View-only staff: API | PASS | 403 on create, update, deactivate, activate staff; list, get, create, update, delete role; audit log; admin roles. Anonymous 401 |
| Repeated refusal audited once per minute, stays 403 | PASS | one row for four calls |
| `GET /v1/me` | PASS | 200; no `/v1` answer of 404 or 5xx in any browser journey |
| Profile: name and photo | PASS | photo survives reload; bytes, `image/png` and `nosniff` checked; 1.5 MB 201; 3 MB "larger than 2 MB" and 413 with `maxBytes`; non-image 415 |
| History drawer | PASS | who, when, old and new values, "hidden" for the password hash, no edit control, no hash text |
| Audit entries | PASS | staff create, edit, deactivate, activate; role create and edit; admin role create (Super Admin, no company) and edit; file upload; profile change. No password or hash in `changes` |
| Audit trail append-only | PASS | UPDATE, DELETE, TRUNCATE and `set kalgee.purge` + DELETE all raise; row count unchanged. Date range over 366 days: 400 |
| Tenant isolation, two companies | PASS | B gets 404 on A's staff (get, update, deactivate, activate), roles (get, update, delete, assign) and file; A's photo id on `PATCH /me` refused (400); audit queries return only B; forged `X-Company-Id` ignored; A gets 404 on B's role; same role name allowed in both |
| Deactivate and activate | PASS | open access token 401 at once, refresh token 401, no active session row, "account is not active" at sign-in; activate restores sign-in |
| Admin role reduced | PASS | staff get 403 on the next request; used admin role 409 `role-in-use`; system role `system-role`; assigned staff role 409; Company Admin on platform route 403 |
| axe (WCAG 2.2 A/AA): role form, staff form, restricted list, 403, profile, history drawer, deactivate dialog, admin roles, system role | PASS | 0 violations |
| API log | PASS | 0 error, warning or 5xx lines; no password, JWT, reset token, hash or full test email |
| Regression J-2 (`auth.live.spec.ts`, `@journey`) | PASS 7/7 | idle and lockout tests not repeated |

Teardown: processes started by the verifier stopped by PID, `down -v` on `kalgeeverify113` only, ports 4173, 5000, 5173, 5155, 5183, 55432, 51025, 58025 free; the `kalgee-dev-*` containers and volume `kalgee-dev_kalgee-pg-data` were not touched; temporary password file and file storage removed.

### Review round 1 re-check
| Finding | Result | Evidence |
|---------|--------|----------|
| F1 purge bypass removed | PASS | live trigger function only raises; bypass attempt refused; `UpdateDeleteAndTruncate_AreAlwaysRefused` |
| F2 `system-role` | PASS | live; UI test "explains the 409 system-role of a save" |
| F3 `refused` extension | PASS | live API body; UI-T-011 highlight test |
| F4 403 audit dedup, write failure keeps 403 | PASS | dedup live; write failure by `RepeatedRefusals_AreRecordedOncePerMinute_AndAFailedWriteStays403` (not forced live) |
| F6 impersonating photo | PASS (integration only) | `PatchMe_AsSuperAdminLoggedInAsACompany_TakesThePhotoJustUploaded`; no login-as API exists yet |

## 4. Acceptance criteria and scenarios to tests
Paths: integration and unit tests under `tests/`, web tests under `apps/admin/`. These rows are for the Tests column of `docs/traceability.md` (not edited by the verifier). "live" is `e2e-live/access.live.spec.ts`; "J-3 mock" is `e2e/access.spec.ts`.

| Criterion | Named tests | Result |
|-----------|-------------|--------|
| REQ-001 AC-1 / batch AC 1: view-only role, controls hidden, API 403 | live `REQ-001 AC-1 view-only staff ...`; `StaffWithViewOnly_MayReadStaff_ButNotCreateEditOrDeactivate` (BE-T-041); `EveryEndpoint_..._RefusesAUserLackingExactlyThatAction` (BE-T-045); UI-T-010; J-3 mock | PASS on the `staff` module. On Products: NOT RUN (screens and API arrive in WB-1.4.x; re-run in WB-1.4.5, BE-T-122) |
| REQ-001 AC-2 / batch AC 2: export cannot be granted | live `REQ-001 AC-2 ... @smoke`; `AdminWithoutExport_CannotCreateARoleThatGrantsExport` (BE-T-042); UI-T-011; J-3 mock | PASS |
| REQ-001 AC-3: deactivated user cannot sign in | live `REQ-001 AC-3 ...`; `Deactivate_EndsEverySessionAndRefusesSignIn_ActivateRestores` (BE-T-049); UI-T-012; J-3 mock | PASS |
| REQ-004 AC-1 / batch AC 3: audit entry with who, when, old and new | live `REQ-004 AC-1 / REQ-NFR-005 AC-1 ...`; `CreateThenEdit_ShowsWhoWhenAndTheOldAndNewValues`, `RoleCreateEditDelete_RecordsThePermissionLists` (BE-T-051); UI-T-014 | PASS for the entities that exist |
| REQ-004 AC-2: Super Admin activity log filtered by company | none yet | NOT RUN (WB-1.2.4, BE-033, UI-030) |
| REQ-NFR-005 AC-1: price change shows old and new, user, time; no edit control | live `REQ-004 AC-1 / REQ-NFR-005 AC-1 ...`; `UpdateDeleteAndTruncate_AreAlwaysRefused` (BE-T-053); UI-T-014 | PASS for the mechanism; NOT RUN on a price change (no prices exist yet; add a named price test with Products and Tax) |

| Scenarios | Tests | Result |
|-----------|-------|--------|
| BE-T-041, 042, 044, 045, 046, 047 | `PermissionTests` | PASS |
| BE-T-043 | `PermissionSetTests` (unit) | PASS |
| BE-T-048 to BE-T-050 | `StaffTests` | PASS (BE-T-048 sign-in refusal is 401, per SEC-BE-002 and the batch carry-over note) |
| BE-T-051 to BE-T-054 | `AuditTests` | PASS |
| BE-T-055 to BE-T-057 | `ProfileAndFileTests` | PASS |
| BE-T-012 contract | `OpenApiContractTests`; `e2e/mock-api.ts` and `e2e/mock-access.ts` typed from the contract schema | PASS |
| UI-T-010 / 011 / 012 / 013 / 014 / 015 | `menu-guards`, `roles`, `staff`, `ProfilePage`, `HistoryButton`, `AdminRolesPage` tests | PASS |
| Journey J-3 | live spec (real API) and `e2e/access.spec.ts` (mock) | PASS |
| SEC-BE-006, SEC-UI-003 | BE-T-041 to 047, BE-T-050, UI-T-010, live isolation | PASS |
| SEC-005 | BE-T-051 to 054, `SecurityEvents_AreStoredInTheAuditTrail_WithoutSecrets` | PASS for the events that exist (suspend, impersonation and secret events come later) |
| SEC-BE-013, SEC-UI-002 | BE-T-055, BE-T-056, lint rule, live upload checks | PASS |
| SEC-BE-009 | BE-T-053 (trigger) | PARTIAL: the non-owner database role is still open (F-2) |

REQ-001, REQ-004 and REQ-NFR-005 stay incomplete while traceability lists items of later batches or the NOT RUN parts above.

### Tests added or changed by the verifier (no product code changed)
- `apps/admin/e2e-live/access.live.spec.ts` (new): live journeys, `@smoke` on the export ceiling. Throwaway stack only (it seeds by SQL).
- `apps/admin/e2e/access.spec.ts`: flaky axe test fixed (section 5).

## 5. Flaky axe check (`e2e/access.spec.ts:107`)
- 50 runs with default workers passed; the full suite 10 times with 14 workers passed.
- 40 repeats per width with 32 workers reproduced failures: `Test timeout of 30000ms exceeded` (at different steps: Roles table, "Add staff member" click). No axe violation was reported.
- Cause, in the test: seven axe scans and several full page loads take about 10 s alone and pass 30 s on a loaded machine.
- Fix: `test.slow()` on that test; the animation wait uses `Promise.allSettled`, so a cancelled animation cannot fail it. No assertion was loosened. Same stress run after the fix: 80/80.
- If the earlier failure showed an axe violation instead of a timeout, it was not reproduced.

## 6. Findings (none fails the batch)
- **F-1 (low, test, fixed):** the flaky axe test above.
- **F-2 (medium, known, open):** SEC-BE-009: the API still connects as the database owner, so the append-only trigger can be disabled by the application's own database user. Recorded in CHG-011; due before the PH-1 gate.
- **F-3 (info):** `PATCH /v1/me` with a file id of another company answers 400 ("Upload the photo first"), while staff create answers 404. It leaks nothing and matches the contract.
- **F-4 (info, developer):** CHG-011 amended migration `AccessAuditAndFiles` in place: a development database that applied the first version must be recreated. The developer database was not inspected.
- Known shortcuts as listed in CHG-009 to CHG-011 (no upload rate limit or orphan clean-up, upload retry with a new boundary 422, role pickers limited to 100, composite foreign keys, company logo reading).

## 7. Security scan (ship-checks)
| Tool | Result |
|------|--------|
| `dotnet list package --vulnerable --include-transitive` | PASS, 8 projects, none vulnerable |
| `npm audit --audit-level=high`; `--omit=dev` | PASS: no high or critical; 10 moderate in development tooling; 0 in production dependencies |
| secret scan | see section 1 (built-in rules) |
| gitleaks | NOT RUN, install: `winget install Gitleaks.Gitleaks` |
| Semgrep | NOT RUN, install: `pip install semgrep` (needs Python) |
| osv-scanner | NOT RUN, install: `winget install Google.OSVScanner` |
| Terraform | n/a (no cloud in this batch) |

## 8. Not tested
Products screens (AC-1 wording), price audit (REQ-NFR-005), Super Admin activity log (REQ-004 AC-2), login-as against a running API, forced audit-write failure live, Firefox, idle and lockout live reruns, load, CI run for this batch, `start.cmd` and `smoke.cmd`.
