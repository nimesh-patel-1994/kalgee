# Test results: WB-1.1.2 Authentication and sessions (PH-1, MS-1.1), round 1 of 3

Date: 2026-11-28. Verifier: tester agent (independent). **Verdict: PASS.** No acceptance criterion, BE-T or UI-T scenario fails. No device or manual check belongs to this batch. Developer actions and findings are in sections 5 and 6.

## 1. Mechanical checks (re-run)
| Check | Result |
|-------|--------|
| `dotnet build -warnaserror`, `dotnet format --verify-no-changes` | PASS (0 warnings, format exit 0), also with the new test file |
| `dotnet test` before verifier additions | PASS 248: architecture 8, unit 85, integration 155 |
| `dotnet test` with verifier additions | PASS 250: architecture 8, unit 85, integration 157, 0 failed, 0 skipped |
| admin `npm run lint` (eslint, token contrast), `npm run typecheck` | PASS |
| admin vitest with coverage, before additions | PASS 111/111 |
| admin vitest with verifier additions | PASS 116/116 (14 files) |
| admin `npm run build` | PASS |
| Playwright, mocked API (`npm run e2e`) | PASS 28/28, axe specs included |
| Hallmark source lint (`.claude/skills/hallmark/scripts/sloplint.mjs apps/admin/src apps/admin/index.html --scope app`) | PASS: 0 FAIL, 4 WARN, 6 waived (render tier not run) |
| `run/secret-scan.ps1` (after this file was written) | PASS: nothing found. The first run flagged one false positive in the new live spec (a default parameter reading an environment variable); the parameter was renamed and the scan repeated |
| `run/start.ps1 -DryRun` and `-DryRun -Reinstall`; `make-run-kit.ps1 -CheckOnly` | PASS: 1 service, api (5000) and admin (5173) with health URLs, 0 warnings, no secrets printed, no cloud commands. See F-1 |
| `smoke.cmd` | Pending for the developer (apps not running): `start.cmd` then `smoke.cmd` |

## 2. Coverage
| Target (backend-scope.md) | Measured (all three test projects merged, line) | Status |
|---------------------------|-------------------------------------------------|--------|
| `Kalgee.Application` 80% | 96.6% (836/865) | MET |
| `Kalgee.Domain` 80% | 98.3% (171/174) | MET |
| 100% branch on Gstin, FefoAllocator, PermissionSet, TaxCalculator | classes not built yet | n/a |
| Info: Infrastructure, Api, Migrations | 87.8%, 72.8%, 99.2% | no target |

Admin (no numeric target): statements 96.2%, branches 93.1%, functions 95.1%, lines 97.8% (`shared/ui`, `main.tsx` and the generated schema excluded).

## 3. Live journeys against the real API
Stack: own compose project `kalgeeverify112` (own volume; ports 55432, 51025, 58025), API on 5155, admin dev server on 5183, Super Admin seeded from environment configuration with a random password held in memory only; the test mobile number was set by SQL in that throwaway database (the seeder has no mobile). Spec `apps/admin/e2e-live/auth.live.spec.ts`, config `apps/admin/playwright.live.config.ts` (not part of `npm run e2e`). Rate limits: each browser context sends its own `X-Forwarded-For`, which the API trusts from the loopback dev proxy.

| Check | Chrome | Notes |
|-------|--------|-------|
| Login by mobile and by email reaches the dashboard | PASS | also mobile login in Edge |
| `__Secure-kalgee_rt` over `http://localhost` | PASS in Chrome and Edge | the browser accepts and returns it: HttpOnly, Secure, SameSite=Strict, Path=/v1/auth; not readable by script; no token in body or web storage; `Cache-Control: no-store`. Firefox not tested (no Playwright Firefox installed) |
| Reload stays signed in, token rotates; two tabs reloading at once | PASS | |
| Sign out removes the cookie; reload stays signed out | PASS | |
| Forgot password: email in Mailpit, link to the admin base URL, token leaves the address bar | PASS | |
| Reset link works once; old password refused; earlier sessions ended | PASS | |
| Change password: wrong current refused; others signed out, current kept | PASS | |
| Sessions list; device name and platform; log out one device; push token removed | PASS | database row checked |
| Log out from all devices: both refresh tokens 401, both browsers signed out | PASS | |
| Idle timeout (`Auth:IdleTimeoutMinutes=2`) | PASS | open tab signed out at 117 s with the message; closed tab refused with 401 `session-expired`, `revoke_reason = idle-timeout`. See F-3 |
| Lockout: 6th attempt refused, also with the right password and by email | PASS | `Retry-After` above 840 s, "Try again in 15 minutes." |
| Stored password | PASS | Argon2id PHC string only |
| axe (WCAG 2.2 A/AA) on login, login error, locked, forgot, sent, reset, invalid link, change password and error, sessions, log-out-all dialog, inactivity message | PASS | 0 violations |
| API and dev-server logs | PASS | no password, signing key, full email or mobile, JWT or reset token; events login, login-failed, lockout, logout, logout-all, password-reset, password-changed present; 0 error lines after migration |

Runs: first run had 6 of 7 journey tests green, the device test timing out on a test-side race (user menu clicked before the previous page had settled); the test was fixed and the whole journey set reran 7/7, plus Edge 1/1 and lockout 1/1. The idle test passed in the first run and was not repeated.
Teardown: all started processes stopped by PID (one runner and its dev server that hung in my own script were stopped by PID 13332 and 5548), `down -v` on `kalgeeverify112` only; ports 4173, 5000, 5173, 5155, 5183, 55432, 51025, 58025 not listening; the developer containers `kalgee-dev-*` kept running and volume `kalgee-dev_kalgee-pg-data` was not touched.

## 4. Acceptance criteria and scenarios to tests
Paths: integration and unit tests under `tests/`, web tests under `apps/admin/`. These rows are for the Tests column of `docs/traceability.md` (not edited by the verifier).

| Criterion | Named tests | Result |
|-----------|-------------|--------|
| REQ-002 AC-1 / batch AC 1: sign in with mobile reaches the dashboard | live `REQ-002 AC-1 sign in with the mobile number ...` and `... email address`; `Login_WithMobileOrEmail_IssuesTokensAndASessionRow` (BE-T-024); UI-T-005 mobile; e2e "login with the mobile number ..." | PASS |
| REQ-002 AC-2: emailed link sets a new password, old refused | live `REQ-002 AC-2 forgot password: ...`; `Reset_WithValidToken_NewPasswordWorks_OldIsRefused_AllSessionsEnd` (BE-T-038); `Send_ResetEmail_ArrivesInMailpitWithTheLink`; e2e "forgot and reset password ..." | PASS |
| REQ-003 AC-1 / batch AC 3: log out from all devices | live `REQ-003 AC-1 ...`; `LogoutAll_WithTwoSessions_StopsBothRefreshTokens` (BE-T-031); UI-T-008 | PASS |
| REQ-003 AC-2 / batch AC 4: 30 minutes without activity | live `REQ-003 AC-2 ...` (2 minute setting); `ApiCallAndRefresh_After31IdleMinutes_...`, `Refresh_After31IdleMinutes...` (BE-T-032); UI-T-009 and `signs out on the first action after the limit ...` | PASS |
| REQ-003 AC-3 / batch AC 5: device listed, push token removed | live `REQ-003 AC-3 ...`; `MobileSession_IsListedByDeviceName_AndLogoutRemovesItsPushToken` (BE-T-033) | PASS (API level; the app itself is PH-6) |
| REQ-NFR-002 AC-1 / batch AC 2: 6th attempt refused | live `REQ-NFR-002 AC-1 ...`; `Login_SixthAttemptAfterFiveFailures_...` (BE-T-026); UI-T-005 429 | PASS |
| REQ-NFR-002 AC-2: no readable password | live `REQ-NFR-002 AC-2 ...`; `UsersTable_AfterSettingPasswords_HoldsOnlyArgon2idStringsAndNoPlaintext` (BE-T-021) | PASS |
| REQ-NFR-002 text: HTTPS | `HstsTests` (WB-1.1.1); real TLS depends on hosting | not an acceptance criterion; deployment later |

REQ-002 and REQ-NFR-002 have no other items outside this batch in traceability. REQ-003 also lists SEC-012 (BE-T-029, PASS).

| Scenarios | Tests | Result |
|-----------|-------|--------|
| BE-T-021 to BE-T-023 | `UserAccountTests`, `SecurityTests`, `IdentifierAndUserTests` | PASS |
| BE-T-024 to BE-T-027, BE-T-030 | `LoginTests`, unit lockout and mask tests | PASS (BE-T-030: log only, see F-4) |
| BE-T-028, BE-T-029 | `RefreshTests` | PASS |
| BE-T-031 to BE-T-036 | `SessionTests` | PASS |
| BE-T-037 to BE-T-040 | `PasswordTests`, new `PasswordChangeRaceTests` | PASS |
| BE-T-012 contract | `OpenApiContractTests` (12 implemented operations) | PASS |
| UI-T-004 | `session.test.ts`, `AuthProvider.test.tsx` | PASS |
| UI-T-005 / 006 / 007 / 008 / 009 | `LoginPage`, `recovery`, `ChangePasswordPage`, `SessionsPage`, `use-inactivity-timer` tests | PASS |
| Journey J-2 | live spec (real API) and `e2e/auth.spec.ts` (mock) | PASS |
| SEC-BE-001 to 005 | tests above; SEC-BE-002 rate limits `*_IsRateLimited` | PASS |
| SEC-012, SEC-010 no-store, SEC-UI-001, SEC-UI-004 | BE-T-029, header assertions, storage checks, CSP e2e | PASS |
| SEC-005 | events in the structured log only | PARTIAL by design until WB-1.1.3 (F-4) |

### Tests added or changed by the verifier (no product code changed)
- `tests/Kalgee.IntegrationTests/Auth/PasswordChangeRaceTests.cs`: change succeeds while a sign-in rehashes the same password; change is refused (422) when another change replaced the password meanwhile.
- `apps/admin/src/api/session.test.ts`: refresh 500, 502, 503 and body-less 503 keep the session.
- `apps/admin/src/features/auth/use-inactivity-timer.test.tsx`: activity from another tab resets the timer.
- `apps/admin/e2e/mock-api.ts`: mock bodies typed by the contract types, so `npm run typecheck` fails when the mock drifts (mock versus real API contract guard).
- `apps/admin/e2e-live/auth.live.spec.ts`, `apps/admin/playwright.live.config.ts`: live journeys, `@smoke` on the mobile sign-in. They need a throwaway stack; never point them at a kept database.

## 5. Security scan (ship-checks)
| Tool | Result |
|------|--------|
| `dotnet list package --vulnerable --include-transitive` | PASS, 8 projects, none vulnerable |
| `npm audit --audit-level=high` | PASS: no high or critical; 10 moderate (development tooling chain) |
| secret scan | see section 1 (built-in rules) |
| gitleaks | NOT RUN, install: `winget install Gitleaks.Gitleaks` |
| Semgrep | NOT RUN, install: `pip install semgrep` (Python is not installed) |
| Terraform | n/a (no cloud in this batch) |

## 6. Findings (none fails the batch)
- **F-1 (medium, developer experience, run kit): an existing development database does not get the new migrations on `start.cmd`.** `run/start.ps1` runs `prepare` only when the app id is missing from `run/.first-run-done`; that file lists `api` and `admin`, and the dry run shows no prepare step. Reproduced with a database at `InitialCreate` and the new API: `/health` answers 200 `healthy`, login answers 500, Super Admin seeding fails, so start.cmd reports success. Workaround (in CHANGELOG, confirmed by `-DryRun -Reinstall`): run `start.cmd -Reinstall` once; the same `dotnet ef database update` upgraded the old database. It is a defect for the developer because every future batch with a migration repeats it and nothing on screen says so. Suggested: move the migration into the API `start` line in `run/run.json` (orchestrator or builder decision).
- **F-2 (info): the admin calls `GET /v1/me`, which does not exist until BE-015 (WB-1.1.3).** Live: 404 after each reload. The user and company still show because they come from the login or refresh answer. The mocked e2e hides this. Recheck J-2 when BE-015 lands.
- **F-3 (low): the development health poll keeps the server session alive.** `/health` is called every 30 s with the bearer token (3 of 3 observed) and any authenticated request updates `last_activity_at`. In the live idle run a visible tab with clicks and no other API call was still signed in after 135 s with a 120 s timeout. Production builds do not poll, and the browser timer still signs out an idle user, so AC-2 holds. Suggested: treat `/health` as anonymous in `session.ts`, or skip activity updates on anonymous endpoints.
- **Related behaviour to confirm (by design in TS-002, from code reading):** the server counts only API requests as activity, so in a production build a user who types in one form for more than 30 minutes without a request is signed out on the next request.
- **F-4 (known shortcut, BE-008): security events go to the log only;** `audit_log` (TS-002 step 12, SEC-005, BE-T-030 "audit/security entries") arrives with WB-1.1.3.
- **F-5 (info):** if the silent refresh at app start answers 5xx, the app shows the login page (the cookie stays, a reload recovers). In a running session a 5xx keeps the user signed in, as required.
- Developer setup: sign-in needs `Seed:SuperAdmin:Email` and `Seed:SuperAdmin:Password` in user secrets (`dotnet user-secrets --project src/Kalgee.Api`); the seeded Super Admin has no mobile number, so mobile sign-in cannot be tried by hand until users with a mobile can be created.
- Carried-over items: chunked body over 1 MB answers 413 and a failing exception handler still logs (`CarriedOverTests`, PASS).
