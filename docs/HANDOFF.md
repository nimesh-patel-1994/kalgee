# Handoff: ERPKalagee

> Newest entry on top. Written by the `session-handoff` skill at stage checkpoints and whenever a session must stop
> (usage limit, user stop). Resume with `/resume`. This file records state only; the documents in `docs/` stay the source
> of truth for scope.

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
