# WB-1.2.2 test results (2026-11-29)

Tree: uncommitted, base 065cd3f. Release configuration, Docker 29.9.3. Verdict: **PASS WITH OPEN ITEMS**.

## 1. Runs
| Check | Result |
|-------|--------|
| `dotnet test Kalgee.sln -c Release --filter "Batch=WB-1.2.2"` | PASS 40 (unit 10, integration 30), 0 failed, 0 skipped. The architecture project has no match (expected) |
| `dotnet test Kalgee.sln -c Release` with coverage | PASS 554 (unit 174, architecture 8, integration 372), 0 failed, 0 skipped |
| `dotnet format --verify-no-changes` | PASS |
| admin `npm test -- --run --maxWorkers=3 --coverage` | PASS 291/291. First run, in parallel with the .NET suite: `design-system.test.ts` hit its 60 s hook timeout (286 passed, 5 skipped); passed when run without that load |
| admin `npm run e2e -- --grep @WB-1.2.2 --workers=3` | PASS 6/6 (mock API) |
| admin full mock e2e `--workers=3` | PASS 53/53 |
| admin lint, typecheck, build | PASS |
| `run/secret-scan.ps1` | PASS |
| `make-run-kit.ps1 -CheckOnly`, `run/start.ps1 -DryRun` | PASS (1 service, 2 apps, 0 warnings) |
| Smoke | PENDING for the developer (`start.cmd`, then `smoke.cmd`); apps not running |
| Live billing journey against the real API | NOT RUN (budget). The API paths are covered by integration tests on PostgreSQL |

## 2. Coverage
| Target | Measured |
|--------|----------|
| `Kalgee.Application` 80% lines | 97.3%, three test projects merged: MET |
| `Kalgee.Domain` 80% lines | 97.5%: MET |
| `Gstin`, `PermissionSet` 100% branches | all branches covered: MET |
| Admin app (reported) | lines 96.92%, statements 95.35%, branches 91.13%, functions 94.07% |

## 3. Scenarios and acceptance criteria
BE-T-079 to 082 and BE-T-127 to 130 each have at least one passing tagged test. UI-T-023, 024, 025 and 058 pass.

| Criterion | Named tests | Result |
|-----------|-------------|--------|
| WB #1 / REQ-010 AC-1: sixth staff refused with limit and hint | BE-T-079, UI-T-024, `@WB-1.2.2` journey | PASS |
| WB #2 / REQ-010 AC-2: 429, other companies unaffected | BE-T-080 | PASS |
| WB #3 / REQ-009 AC-3: reminder in-app and email | BE-T-081 | PASS |
| WB #4 / REQ-011 AC-3: paid, extended, in history | BE-T-130, UI-T-025, `@WB-1.2.2` journey | PASS |
| REQ-009 AC-1, AC-2 (WB-1.2.1) | see WB-1.2.1.md; still passing in the full suite | PASS |
| REQ-011 AC-1, AC-2 (Razorpay) | - | NOT RUN (WB-1.2.3) |
| REQ-123 AC-1: unread in bell, read when opened | UI-T-023, BE-T-128 | PASS |
| REQ-123 AC-2: email off gives in-app only | BE-T-081 `EmailSwitchedOff_LeavesTheInAppNotificationOnly` | PASS |
| CHG-035: start date after today refused | `Assign_StartingAfterTheCompanysToday_IsRefusedOnStartDate`, UI-T-022, `@WB-1.2.2` mock | PASS |
| CHG-035: manual suspension not lifted by renewal or payment | `ManualSuspension_OverASubscriptionSuspension_IsNotLiftedByARenewal`, `AManualSuspension_IsNeverLiftedByAPayment` | PASS |
| CHG-035: reactivation with paused subscription gives active | `ManualReactivation_WithAPausedSubscription_SetsTheCompanyActive`, UI-T-022, `@WB-1.2.2` mock | PASS |
| Review fix: overlapping invoice periods give 409 | `APeriodThatOverlapsAnInvoice_IsRefused_AndRenewStillWorks` | PASS |

## 4. Scans
| Tool | Result |
|------|--------|
| `dotnet list package --vulnerable --include-transitive` | PASS |
| `npm audit --omit=dev` (admin) | PASS, 0 |
| `npm audit` (admin, with dev) | FINDINGS: 10 moderate, development tooling only (shadcn, ts-morph, typescript-eslint, minimatch chain) |
| Semgrep | NOT RUN, not installed (`pipx install semgrep`) |
| SEC-BE-016 (BE-T-126 to 128, cross-tenant suite) | PASS in the full suite; BE-REV-024 is the reviewer's check |

## 5. Open items
- REQ-010: only the staff limit, module and eCommerce gating and the request rate are enforced. Product and monthly order limits follow with their modules (`PlanLimitService`).
- REQ-011: online payment is WB-1.2.3. UI-T-025 cites "AC REQ-011 #3", which is the third criterion (manual payment).
- REQ-123: this batch raises subscription-expiring, subscription-expired and payment-received only; low stock, orders and payment due come later.
- Tests are named by scenario ID (BE-T, UI-T) with the AC mapping above, not literally `REQ-nnn AC-n`.

