# Handoff: ERPKalagee

> Newest entry on top. Written by the `session-handoff` skill at stage checkpoints and whenever a session must stop
> (usage limit, user stop). Resume with `/resume`. This file records state only; the documents in `docs/` stay the source
> of truth for scope.

## 2026-11-29 21:43: WB-1.2.2 DONE
- Completed: CHG-035, BE-022, BE-024..028, UI-022..024. One review fix round each; tester PASS WITH OPEN ITEMS (docs/test-results/WB-1.2.2.md): dotnet 554/554, admin 291 unit, 53 mock e2e. Nothing committed; base 065cd3f.
- Developer: stop.cmd then start.cmd (new migrations), smoke.cmd; try plan limit, notifications, billing settings, invoice, manual payment; get the CA to check the invoice PDF; commit and push, then check the GitHub run.
- If the new migrations were already applied to the dev database before the review fix, kalgee_purge keeps delete on invoices and payments until the database is recreated.
- Open decisions: role save after a downgrade; Suspend button for a subscription-suspended company; Reactivate dialog wording; two migrations per unit.
- Needed for WB-1.2.3: Razorpay test keys, a public tunnel, Secrets:MasterKey. Later: BE-067.
- Next: /batch next for WB-1.2.3 in a fresh session.

## 2026-11-29 21:04: WB-1.2.2 all items built, in review
- BE-027, BE-028 built (CHG-039; builder: 553/553). UI-022..024 built, review round 1 fixes done (CHG-038; 289 unit, 53 mock e2e).
- In progress: backend and security review round 1; small admin alignment with the billing backend. Then fixes, tester, close-out.
- Developer decisions open: downgrade role save; Suspend button; two migrations per unit; Reactivate dialog wording (wrong after CHG-035). Usage 5-hour 29%, 7-day 63% (stop 66%).

## 2026-11-29 19:16: WB-1.2.2 paused for the 5-hour window (85%, resets 20:10)
- Completed (built, builder-tested, NOT reviewed): CHG-035 on BE-022, BE-024, BE-025, BE-026 (CHG-036, CHG-037). Builder: dotnet test -c Release 526/526, build and format clean. Tags stay IN-PROGRESS.
- Not started: unit 3 (BE-027 billing and invoices, BE-028 payments); UI-022..024 and UI-021 check; review (include BE security, SEC-BE-016); tester; close-out. Batch stays ACTIVE.
- BE-028 calls CompanyAdminsAsync, NotifyAsync(users, NotificationTemplates.PaymentReceived(...)), commits, then SendEmailsAsync.
- For the UI builder: npm run gen:api (CompanyUsage maxStaff/maxProducts/maxOrdersPerMonth; users counts all users, maxStaff only invited and active); hide read/preferences actions for Super Admin and login-as; bell in AppShell still disabled; 429 rate-limited with Retry-After; mock-subscriptions.ts must refuse a future start date; check mock reactivation of a paused subscription.
- Developer decisions open: role save after a downgrade (permission-not-grantable); admin Suspend button for a subscription-suspended company (visible change); two migrations in unit 2 versus one per batch (TS 3.5).
- Running Kalgee.Api locks Debug binaries (use -c Release); it needs a restart for the new migrations.
- Usage: 5-hour 85%, 7-day 59% (batch used 2 of 9). Resume: after 20:10 send /resume (or continue here). Nothing committed; base 065cd3f.

## 2026-11-29: WB-1.2.2 unit 1 done
- CHG-035 and BE-024 steps 1-2 built; builder reports dotnet test 518/518 (Release), build and format clean (CHG-036). Not yet reviewed. Open: usage maximums (unit 2); role save after downgrade; admin Suspend button and mock for CHG-035.
- Usage: 5-hour 76%, 7-day 58% (budget to 66%). Next: unit 2 (BE-025, BE-026).

## 2026-11-29 18:22: WB-1.2.2 ACTIVE
- Started with /batch next. Budget: 7-day window 57% to 66% (5-hour 70% at start, resets 20:10). Base commit 065cd3f; the CHG-035 document edits are still uncommitted.
- Order, in small units with a usage check before each: (1) CHG-035 on BE-022 + BE-024; (2) BE-025, BE-026; (3) BE-027, BE-028; (4) UI-022..024 and UI-021 check; review; test; close-out.
- In progress: unit 1 (be-builder).

## 2026-11-29 18:19: subscription decisions recorded (CHG-035)
- TS-008 and BE-022 are CHANGED: three behaviours accepted, not built. Check the admin start date field and mock (UI-021) when building.
- Developer reported the smoke test and remaining checks done; WB-1.2.1 is on main (065cd3f). Developer: build them with WB-1.2.2 (added to its requirement.md). These document edits are not committed.

## 2026-11-29 17:52: WB-1.2.1 DONE
- Completed: BE-064, BE-021..023, UI-020, UI-021. Reviews approved, tester PASS (docs/test-results/WB-1.2.1.md). Nothing committed; base 073641b.
- Developer: stop.cmd then start.cmd (upgrades the dev database with the new roles); check any user secret or .env connection string names kalgee_app; smoke.cmd; try plan, assign, upgrade, renew; commit and push, then check the GitHub run (new roles step not run there yet).
- Open decisions: future start dates (m3); manual suspension over a subscription suspension (m4); paused subscription on reactivate. Re-size of unstarted batches waits for approval.
- Later: BE-067 (purge role audit delete, WB-1.2.3); billing GSTIN, SAC code and rate (WB-1.2.2); Razorpay test keys, tunnel, Secrets:MasterKey (WB-1.2.3).
- Next: /batch next for WB-1.2.2 in a fresh session.

## 2026-11-29: WB-1.2.1 budget raised
- Developer: "Raise 95%". This batch only: weekly stop 95% (was 55%). delivery.json unchanged.
- BE-064 security-approved. BE-021..023 reviewed, fixes running. UI-020, UI-021 now being built.

## 2026-11-29 14:57: WB-1.2.1 ACTIVE
- Started with /batch next. Budget: 7-day window 46% to 55% (5-hour 48% at start). Base commit 073641b.
- Order: be-builder BE-064 (own change set) + security review; be-builder BE-021..023; fe-builder UI-020, UI-021; review (max 3 rounds); test; close-out.

## 2026-11-29 14:51: G2 approved for MS-1.2, next WB-1.2.1
- Specs and OQ-12 to OQ-20 defaults approved (CHG-030); approved contract replaced. No product code, nothing committed.
- Developer: commit and push. Then, in a fresh session, /batch next for WB-1.2.1 (2026-11-30).
- Needed later: billing GSTIN, SAC code and rate (WB-1.2.2); Razorpay test keys, a public tunnel and Secrets:MasterKey (WB-1.2.3, BE-M-001).

## 2026-11-29 14:40: MS-1.2 specs wait for G2
- PH-1 re-sized (CHG-029): MS-1.2 is WB-1.2.1 to WB-1.2.4, from 2026-11-30. Specs written, not approved. No product code, nothing committed.
- Developer: review and approve (G2), answer OQ-12 to OQ-20. On approval copy docs/api-contract.yaml over docs/api-contract.approved.yaml before committing, or the CI contract job fails. Then /batch next for WB-1.2.1.

## 2026-11-29 14:01: MS-1.1 closed, GitHub green, MS-1.2 next
- Commit 0add212 passes all four CI jobs; BUG-005 and BUG-006 closed (CHG-028). These three record files are not committed yet.
- Next: a separate session proposes the batch re-size and drafts the MS-1.2 specs, then stops at G2. Still open: SEC-BE-009; unnamed ids in History; the Products criterion of MS-1.1.

## 2026-11-29 13:12: BUG-005 and BUG-006 wait for the GitHub run
- The developer commits and pushes. Close both when the `admin` job passes; its annotations name any failing test.

## 2026-11-29 12:35: BUG-005 waits for the GitHub run
- Fix in apps/admin/playwright.config.ts; the developer commits and pushes. Close BUG-005 when the `admin` job passes; if it fails, its annotations now name the test.

## 2026-11-29 11:50: MS-1.1 accepted, ready to commit
- Developer accepted the milestone demo and the three CHG-022 behaviours (CHG-025). The developer commits and pushes.
- Open: SEC-BE-009 (due before the PH-1 gate); unnamed ids in History; GitHub CI result after the push; Products criterion of MS-1.1; re-size proposal; G2 for the MS-1.2 specs, then /batch next in a fresh session.

## 2026-11-29 10:48: scanners and Firefox run
- gitleaks clean, Semgrep no product finding, osv-scanner 1 medium in dev tooling, Firefox journeys pass with the axe scan off (axe crashes the page on some screens). Details: docs/test-results/WB-1.1.5.md.
- Open: SEC-BE-009; unnamed ids in History; GitHub CI (needs push); developer: restart, demo acceptance, CHG-022 deviations; re-size proposal; MS-1.2 specs (G2). Nothing committed; base 36ee34b.

## 2026-11-29 10:14: open points closed, MS-1.1 waits for the developer
- BUG-002 to BUG-004 fixed and tested (CHG-023, docs/test-results/WB-1.1.5.md). Nothing committed; base 36ee34b.
- Developer: stop.cmd then start.cmd (the running API is older than the BUG-002 fix), walk docs/demo/MS-1.1.md, accept; decide the three deviations in CHG-022.
- Open: SEC-BE-009 restricted database role (due before the PH-1 gate, own reviewed change); Firefox and the three scanners (need downloads); GitHub CI (needs push); unnamed ids in History; re-size proposal; MS-1.2 specs (G2).

## 2026-11-29 08:50: WB-1.1.5 DONE, MS-1.1 waits for the developer's demo
- Completed: BE-020, UI-019, TS-007. Review PASS, tester PASS WITH OPEN ITEMS (docs/test-results/WB-1.1.5.md). Nothing committed; base 36ee34b.
- Developer: run start.cmd, follow docs/demo/MS-1.1.md, then smoke.cmd; accept or ask for changes; decide the three deviations in CHG-022.
- Open: BUG-002 (@idle fails), BUG-003 (sticky header), SEC-BE-009 (due before the PH-1 gate). Not run: Firefox, Edge on this batch, 30-minute login-as expiry, Semgrep, osv-scanner, gitleaks, GitHub CI.
- Proposed, not applied: re-size the unstarted batches to about 8 points (rolling 8.3, planned 6). Next: G2 for the MS-1.2 specs, then /batch next (fresh session).
- Usage at close: 7-day 37% (batch used 5 of 9).

## 2026-11-29 06:20: WB-1.1.5 ACTIVE
- Started on the developer instruction; the app was stopped. Budget: 7-day window 32% to 41%. Base commit 36ee34b.
- Order: be-builder (BE-020), fe-builder (UI-019, smoke journey, demo script), review (max 3 rounds), test, close-out.

## 2026-11-29 06:18: commit 36ee34b tested, WB-1.1.5 not yet started
- Merged into main by the developer. All checks and live journeys passed (self-test report section 8).
- Before WB-1.1.5: the developer runs stop.cmd (a running API locks the build output). Budget read: 9 weekly points, from 32%.

## 2026-11-29 05:40: self-test done, BUG-001 open
- All automated checks and the live journeys ran on a throwaway stack (docs/test-results/self-test-2026-11-29.md). Smoke passed; start.cmd itself was not run, the developer database was not used.
- BUG-001 fixed and checked in real Chrome (2026-11-29 05:52, CHG-018). Nothing committed.

## 2026-11-29 03:12: WB-1.1.4 DONE, stopped; next WB-1.1.5
**Completed (this session)**
- WB-1.1.3 and WB-1.1.4 (company management, login-as): review 1 round each with fixes, independent test PASS each (docs/test-results/). WB-1.1.4: dotnet 355, vitest 218, mock e2e 36, live 7 plus 9 regression. CHG-009 to CHG-016.
- Calibration: 3 batches recorded, rolling 8 points per batch (WB-1.1.4: 6 points for 5 weekly points).
**Next (ordered)**
1. Developer: run start.cmd then smoke.cmd; recreate the dev database if it applied the first AccessAuditAndFiles migration or holds hand-inserted companies; review, commit and push (nothing committed since 043b821).
2. Decide whether to re-size the batches not yet started (not applied; needs your OK).
3. /budget, then /batch next for WB-1.1.5 (MS-1.1 integration and demo) in a fresh session.
**Open**
- Low: logout accepts a login-as token and expires the Super Admin refresh cookie (WB-1.1.4 F-1); expected refusals log at Error (F-2). SEC-BE-009 non-owner database role due before the PH-1 gate. gitleaks, Semgrep, Firefox and CI not run for these batches.

## 2026-11-29 01:55: WB-1.1.3 DONE, WB-1.1.4 ACTIVE
**Completed**
- WB-1.1.3 roles, permissions, staff, audit trail, profile: BE-011..015, UI-009..014, TS-003, TS-004 IMPLEMENTED. Review 1 round (3 major findings fixed, checked by tester and orchestrator), independent test PASS (docs/test-results/WB-1.1.3.md): dotnet 289, vitest, 33 mocked and 9 live browser tests. Calibration: 6 points, 7 weekly points.
- WB-1.1.2 traceability rows flipped (CHG-012). docs/FEATURE.html created.
**Open for the developer**
- Nothing of WB-1.1.3 is committed. Recreate any dev database that applied the first version of migration AccessAuditAndFiles. Run start.cmd then smoke.cmd.
- SEC-BE-009 (non-owner database role) is open, due before the PH-1 gate. Other shortcuts: CHANGELOG CHG-009..011.
**In progress**
- WB-1.1.4 started on the developer's instruction (same day, on top of the uncommitted WB-1.1.3 work).

## 2026-11-28 23:53: WB-1.1.3 ACTIVE
- Started with /batch next. Budget: 7-day window 19% to 28% (project share 50%); 5-hour 48% at start, reset 00:10 IST.
- Order: be-builder (BE-011..015), fe-builder (UI-009..014), review (max 3 rounds), test, close-out. Still to do at close-out: traceability rows of WB-1.1.2 (docs/test-results/WB-1.1.2.md section 4).

## 2026-11-28 23:27: ready for WB-1.1.3
- WB-1.1.1 and WB-1.1.2 are committed and pushed (043b821); the developer confirmed all three CI jobs green.
- Developer caches moved to D:devcache (Gradle, Pub, npm); Playwright browsers still on C:.
- Next: in a fresh session run /budget (ask for real 5-hour and weekly percentages), then /batch next for WB-1.1.3; read its Carried over section first.

## 2026-11-28 19:49: WB-1.1.2 DONE
**Completed**
- WB-1.1.2 authentication and sessions: BE-007..010, UI-003..008, TS-002 IMPLEMENTED. Security review approved (3 rounds); independent test PASS (docs/test-results/WB-1.1.2.md). WB-1.1.1 earlier.

**Phase**
- PH-1 ACTIVE. Next work batch: WB-1.1.3 (roles, permissions, staff users, audit trail); read its "Carried over from WB-1.1.2" section first.

**Next (ordered)**
1. Developer: commit and push. Super Admin secrets are set on this computer; database migrations now run on every start.
2. /budget, then /batch next for WB-1.1.3. Give real usage numbers so calibration can be recorded (WB-1.1.2 was not measured).

**Open**
- Traceability: REQ-002, REQ-003, REQ-NFR-002 and the SEC items of this batch are not yet flipped; copy the test mapping from section 4 of the test report. CLAUDE.md type-check command corrected; F-1 fixed (CHG-008).
- User menu no longer locks page scroll (accessibility fix); DESIGN.md rule 4 still lists it for menus.
- Not tested: Firefox cookie behaviour, gitleaks and Semgrep scans, Hallmark render tier, CI for this batch.

## 2026-11-15 13:00: WB-1.1.1 DONE, paused for usage
Reason: batch closed out; weekly usage is 88% (stop line 95%) and the 5-hour window is 76%, so the next batch (about 8 weekly points, about 46 five-hour points) must wait for the 5-hour reset.

**Completed**
- WB-1.1.1 (calibration batch 1): solution skeleton, tenancy base, plumbing, API conventions, run kit and CI, admin shell and design tokens, generated API client. TS-001, BE-001..006, UI-002 IMPLEMENTED. Review 2 rounds (approved), test 2 rounds (PASS, manual start.cmd check confirmed by the developer). 88 dotnet, 28 vitest, 9 Playwright tests. Results: docs/test-results/WB-1.1.1.md.
- Calibration row written: 5 of 6 points, 8 weekly usage points, 5.6 points per full budget (1 batch recorded).

**Phase**
- PH-1 ACTIVE. Next work batch: WB-1.1.2 (Authentication and sessions). One batch a day; share 50%; model profile balanced.

**In progress**
- Nothing running.

**Next (ordered)**
1. Developer installs Hallmark (npx skills@1.7.4 add nutlope/hallmark -g); WB-1.1.2 starts by running it on the admin shell and marking UI-001 IMPLEMENTED (carried over).
2. After the 5-hour reset: /budget, then /batch next for WB-1.1.2. Use fewer parallel agents to save usage.
3. Developer commits and pushes (/push-plan): 31 uncommitted files.

**Decisions and open questions**
- Open: storefront SPA vs Next.js (OQ-1), RLS backstop (R-1), spec questions OQ-T1..T11 (several matter for WB-1.1.2: inactivity timeout owner, lock window, password policy).
- Known shortcuts: see docs/CHANGELOG.md (BE-005 idempotency; chunked body over 1 MB returns 500).

**Environment notes**
- Docker Desktop at D:devDocker (start it before tests); .NET 10.0.404; Node 24; Hallmark not installed; Python missing.

**CI**
- GitHub Actions CI is green on main after the CA2026 fix (backend, admin, secret-scan), confirmed by the developer 2026-11-15; everything is pushed.

**Uncommitted files**
- None of substance (the HANDOFF edit above only).

**Resume**
- Open the project with its launcher and run /resume.

## 2026-11-14 11:30: documents written, waiting for gate G2
Reason: `/init-project` finished writing the documents; the developer reviews them (G2) before any build.

**Completed**
- Toolkit project created in place (CLAUDE.md, `.claude/settings.json`, `.dev-pipeline/`, launcher).
- `docs/requirements.md`: 147 REQ + 14 REQ-NFR (19 Release 2 items as `@backlog`), `docs/traceability.md`, CHG-001.
- `docs/SystemDesign.md` (stack, SD-001 to SD-112), `docs/design-brief.md` (defaults; palette deferred to WB-1.1.1), `docs/phases.md`, `.dev-pipeline/delivery.json`, `Initial-Requirement/TIMELINE.md` (via `node .dev-pipeline/redate.mjs`).
- PH-1 specs (CHG-002): `tech-spec.md` TS-001..020, `api-contract.yaml` 169 operations (48 detailed for MS-1.1), `backend-scope.md`, `ui-scope.md`, `security.md`; mobile and cloud scopes marked not applicable for now. MS-1.2 to MS-1.4 are item-level and get full detail at their own milestone G2.

**Phase**
- PH-1 is PLANNED (not ACTIVE until G2 is approved). Model profile: balanced. Delivery: one work batch a day, project share 50%, start 2026-11-14 (a Saturday counted as day 1).

**In progress**
- Nothing.

**Next (ordered)**
1. Developer reviews the documents (G2) and answers the open questions below.
2. Done: .NET SDK and Docker are installed and verified.
3. Run `/budget`, then `/batch next` for WB-1.1.1 (calibration batch).

**Decisions and open questions**
- Open (developer): storefront React SPA vs Next.js (OQ-1); availability/backup targets (OQ-2); approval of suggested decisions SD-102, SD-104, SD-108 to SD-110 (OQ-3); hosting before MS-5.3; holidays; usage share changes next week.
- Spec questions OQ-T1..T11 in `tech-spec.md` (inactivity timeout owner, lock window, password policy, approval threshold, expired batches in FEFO, unique email and mobile scope, PAN vs GSTIN).
- Contradictions C-1..C-4 in `tech-spec.md` (the example GSTIN in WB-1.1.4 fails its checksum; Products need file storage and price history before PH-2).
- Security risks R-1 (no row-level security backstop for tenant isolation) and R-2 (Super Admin access, 2FA is Release 2).

**Environment notes**
- Verified 2026-11-14: .NET SDK 10.0.404, Docker 29.9.3 (daemon running), Node 24.18.1, npm 12.0.2, Java 17, adb 37.0.1, Flutter 3.41.9. Still open: Flutter is below the boilerplate minimum 3.44.9 (run `flutter upgrade` before PH-6); Python missing (only the optional palette helper); no local psql (not needed, PostgreSQL runs in Docker).

**Uncommitted files**
- All project files are untracked or modified (CLAUDE.md, .claude/, .dev-pipeline/, docs/, launcher, plan edits). Nothing is committed since `2cfc173`.

**Resume**
- Open the project with its launcher and run `/resume`.
