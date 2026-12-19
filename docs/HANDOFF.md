# Handoff: ERPKalagee

> Newest entry on top. Written by the `session-handoff` skill at stage checkpoints and whenever a session must stop
> (usage limit, user stop). Resume with `/resume`. This file records state only; the documents in `docs/` stay the source
> of truth for scope.


## 2026-12-19 12:00 - WB-2.2.3 and WB-2.2.4 DONE (replaces the notes below)

- Branch `feature/ms-2.2-sales`; the 2.2.3 and 2.2.4 work is uncommitted (2.2.1 and 2.2.2 are committed as 2c853a5).
- WB-2.2.2 stays ACTIVE until the CA reviews the invoice layout (`docs/test-results/samples/WB-2.2.2/`) and OQ-86; then mark DONE and add its calibration row.
- CA questions: OQ-65 to OQ-100 in the Batch-1 and Batch-4 requirement files.
- Developer: run `docs/demo/MS-2.1.md` then `docs/demo/MS-2.2.md`; `start.cmd` then `smoke.cmd`.
- Next: WB-2.2.5 (integration: journey J-10, sample seed data, accessibility, demo script).

## 2026-12-17 22:00 - WB-2.2.1 DONE, WB-2.2.2 built and tested (replaces the usage-limit note below)

- Branch `feature/ms-2.2-sales`; nothing committed on it yet.
- WB-2.2.2 stays ACTIVE until the CA reviews `docs/test-results/samples/WB-2.2.2/` and OQ-86; then mark it DONE and add its calibration row.
- Developer: test with `docs/demo/MS-2.1.md` then `docs/demo/MS-2.2.md`; check OQ-65 to OQ-99 in the Batch-1 requirement file.
- Next build: WB-2.2.3 (payments, ledger, offline sync).

## 2026-12-17 - usage limit during WB-2.2.2 (resume here)

- Branch `feature/ms-2.2-sales`; nothing committed on it yet.
- MS-2.2 specs written and G2 approved in advance (assumptions OQ-65 to OQ-99 to check).
- WB-2.2.1 DONE: independent test PASS (docs/test-results/WB-2.2.1.md).
- WB-2.2.2 ACTIVE, both builders stopped early. Code under src/, tests/ and apps/admin may be half-written and may not build: check `git status`, then finish BE-086, BE-087, UI-078 per Batch-2/requirement.md (CHG-181 to CHG-187), review, test. It stays open until the CA reviews the invoice layout.

## 2026-12-16 11:30: WB-2.1.5 DONE; MS-2.1 built, waiting for your acceptance (CHG-142 to CHG-161)
- Both batches finished in one session, nothing committed (base 214221c). WB-2.1.5: journey BE-T-194, mocked J-9 `@MS-2.1`, live J-9 (3 of 3 on throwaway DBs), axe matrix, sample data in tools/DevSeed; independent test PASS (docs/test-results/WB-2.1.5.md). Full backend 1,066 passed.
- For the developer: (1) follow docs/demo/MS-2.1.md by hand and fill section 18; (2) CA review of the bill PDF layout and debit note tax reversal; (3) smoke; (4) commit and push when you want (/push-plan); (5) a role that raises orders needs Stock: View; (6) rolling size 14.7 points vs about 6 planned: approve a re-size of the batches not started, or keep them; (7) usage for WB-2.1.4 and WB-2.1.5 was not measured (weekly reset); calibration rows written by hand.
- Known shortcuts: ledger merge in memory (BE-080), insufficient-stock matched by item name and 100-note page (UI-070), sample purchasing data only for the first demo company (BE-081). One rare axe colour-contrast flake seen once on the ageing page.
- Next: after acceptance, PH-2 MS-2.2 (sales): /dev-pipeline:batch next needs its specs approved (G2) first.

## 2026-12-16 10:00: WB-2.1.4 DONE (CHG-138 to CHG-141)
- Returns, supplier payments, ledger, ageing and bill PDF built; backend review (1 major) and admin review (1 major) fixed in one round each; independent tester PASS (docs/test-results/WB-2.1.4.md); admin lint, typecheck, 569 unit and 166 e2e re-run green after the fixes. WB-2.1.3 leftovers (BE-T-183 PDF assertion, billed-quantity UI test) done. Calibration row recorded by hand (usage not measured, weekly reset). Nothing committed; base 214221c.
- Next: WB-2.1.5 (integration, demo script docs/demo/MS-2.1.md) in this session; Docker needed.

## 2026-12-14: smoke passed; both batches committed
- The developer ran start.cmd and smoke.cmd: both PASS (sign-in journey). Receiving and billing not yet clicked through by hand. WB-2.1.2 and WB-2.1.3 committed on the developer's request, not pushed. This replaces the "commit" and "smoke" items below.

## 2026-12-14 15:45: WB-2.1.3 DONE (CHG-137); unattended run finished
- WB-2.1.2 and WB-2.1.3 built, reviewed, tested; both Done-when PASS. Nothing committed; base d453134. 10% weekly usage after the reset.
- For the developer: (1) commit and push; (2) confirm the added `version` field on PurchaseBill (api-contract.approved.yaml not replaced; oasdiff not run); (3) smoke: start.cmd then smoke.cmd, and click through receiving and billing; (4) a database that applied the first Ms21PurchaseBills migration (20261214072001) needs those two tables dropped or a reset; (5) full backend suite took 62 minutes here with coverage, so watch the 60-minute CI limit; 6 timeout failures passed on rerun; (6) rolling size is now 14.7 points per batch: approve a re-size of the batches not started, or keep them.
- WB-2.1.4 to add: bill PDF assertion (BE-T-183), UI test of billed quantity on order and receipt views.
- Next: /dev-pipeline:batch next (WB-2.1.4) in a fresh session.

## 2026-12-14 13:00: WB-2.1.3 ACTIVE (unattended, same session as WB-2.1.2)
- The app refused to start a new session from an automated turn, so WB-2.1.3 runs in the same session. 5% weekly at start. Do not commit; the developer will not answer. Order: backend (BE-076, BE-077, BE-T-179 to BE-T-185), admin (UI-069, UI-T-093, UI-T-094, e2e @WB-2.1.3), review, tester, Done-when, close-out.

## 2026-12-14 12:45: WB-2.1.2 DONE (CHG-134)
- Goods receipt built, reviewed, fixed and independently tested; Done-when PASS (docs/test-results/WB-2.1.2.md). Nothing committed; base d453134. WB-2.1.3 runs next in its own session in this folder.
- For the developer: (1) a role that receives goods also needs purchase_orders:view; (2) staff roles need the purchasing permissions granted; (3) manual smoke: start.cmd then smoke.cmd; (4) WB-2.1.1 and 2.1.2 changes need commit and push; (5) WB-2.1.2 usage not measured (weekly reset).
- Low: a toast colour-contrast flake can also hit the @WB-2.1.1 and @WB-1.2.3 journeys (scanned while fading).

## 2026-12-14 08:35: WB-2.1.2 ACTIVE (unattended)
- The developer asked: finish WB-2.1.2 with all testing, then WB-2.1.3 in a new session with all testing, without stopping; go past the weekly stop line (93% at start) and continue after each limit reset. They will not answer. Base d453134, nothing committed; do not commit.
- Order: backend (BE-074, BE-075, BE-T-173 to BE-T-178), admin (UI-068, UI-T-091, UI-T-092, e2e @WB-2.1.2), review, tester, Done-when, close-out, then start WB-2.1.3 in a new session.

## 2026-12-13 15:30: upload purposes added (CHG-132)
- The contract test passes again; this closes item (1) of the entry below. WB-2.1.2 must still re-encode delivery photos (SEC-BE-025). Nothing committed.

## 2026-12-13 15:11: WB-2.1.1 DONE (CHG-131)
- Purchase orders built; Done-when PASS. Nothing committed; base 091aa80.
- Waiting for the developer: (1) contract test red on upload purposes delivery-photo / purchase-bill: add them now or leave until WB-2.1.2/2.1.3; (2) commit and push.
- Not done: independent tester; review of migration, screens, tests. Staff roles need purchase_orders permissions granted.
- Next: `/dev-pipeline:batch next` (WB-2.1.2) in a fresh session after the weekly reset (2026-12-14 10:30), Docker running.

## 2026-12-13: WB-2.1.1 ACTIVE
- Developer chose to start before the weekly reset. Weekly 84% at start, stop new work at 93%. Backend first (BE-071 to BE-073, BE-T-166 to BE-T-172), then admin (UI-065 to UI-067). Base 091aa80, nothing committed.

## 2026-12-13: MS-2.1 G2 approved (CHG-128)
- Approved contract updated. Next: a fresh session, `/batch next` (WB-2.1.1) after the weekly reset (2026-12-14 10:30). Docker must be running. Nothing committed.

## 2026-12-13 12:10: MS-2.1 specs written (CHG-127); waiting for G2
- TS-025 to TS-029, BE-071 to BE-081, UI-065 to UI-073, 28 new contract operations; defaults OQ-55 to OQ-64. api-contract.approved.yaml not replaced yet. oasdiff not run (Docker off).
- Next: developer approves G2, copy api-contract.yaml over api-contract.approved.yaml, then `/batch next` (WB-2.1.1) after the weekly reset. Weekly 84%. Nothing committed.

## 2026-12-13: MS-2.1 batch files written (CHG-126); specs next
- 5 batches per milestone kept. Next: developer approves the batches, then MS-2.1 specs and G2, then `/batch next` (WB-2.1.1) after the weekly reset.
- Open for G2: bill on a GRN adds no stock; receipt over the PO quantity refused; lot takes the bill rate. Nothing committed.

## 2026-12-13 11:50: PH-2 ACTIVE; waiting for the batch re-size decision (CHG-125)
- Proposed: 4 work batches per milestone (3 build of about 8 points + integration), 20 to 16. Not applied; batch files are still outlines.
- Next: after the answer, write the MS-2.1 batches in detail, then specs and G2. Weekly usage 81%, resets 2026-12-14 10:30; build starts after that. Nothing committed.

## 2026-12-13 11:34: PH-1 DELIVERED; next PH-2 (fresh session)
- phase: PH-1 delivered, next: PH-2. Commits up to a2ef520 pushed; CI green. These close-out records are not committed.
- Next, in a new session: `/phase next`: re-plan PH-2 with 11.1 points per batch (re-size needs the developer's OK), then G2 for the MS-2.1 specs.
- With the developer: CA check of invoice layout and GST rates (before WB-2.2.2 closes), manual checks, start.cmd on a fresh clone, label printer and paper, demo questions 2, 3, 4, 6, 7 (SEC-001) and 8 not confirmed.
- Carried: REQ items partly open for later phases; SEC-004 not built (decision); BUG-008 low; CI backend takes 30+ minutes (consider parallel jobs); local .NET SDK 10.0.404 is older than CI.

## 2026-12-12 20:11: demo fixes CHG-119, CHG-120; developer walking PH-1
- Scroll-to-top, wastage in Adjustments, view-only product page. Nothing committed; base 987a195.
- Demo reached step 29/30. Demo questions 2, 3, 4, 6, 8 and SEC-001 (question 7 of the old list) are not yet confirmed by the developer. Weekly usage 79%+.

## 2026-12-12 16:49: eight security gaps fixed (CHG-118); PH-1 waits for gate G-P
- Nothing committed; base 987a195. New packages.lock.json files must be committed. SEC-001 and SEC-004 wait for the developer.
- Next: developer walks docs/demo/PH-1.md, then PH-2 re-plan. Watch: ExpiryJobTests failed once in a loaded full run.

## 2026-12-12 14:45: labels and security check (CHG-116, CHG-117); PH-1 not yet accepted
- Open before G-P: fix SEC-014, SEC-002, SEC-020, SEC-010 (reviewer: should block) and SEC-001, 011, 013, UI-005 (small); waiting for the developer OK. Then the developer walks docs/demo/PH-1.md.
- Nothing committed; base 987a195.

## 2026-12-12 13:50: WB-1.4.4 DONE (CHG-115), PH-1 waits for gate G-P
- Done-when PASS (docs/test-results/WB-1.4.4.md). Nothing committed; base 987a195.
- Waiting for the developer: (1) walk docs/demo/PH-1.md and accept (G-P); (2) OK to carry the PH-2 re-plan (1 point) to after G-P; (3) open decisions in section 10 of the demo; (4) commit and push.
- Next: after G-P, re-plan PH-2 in detail with rolling points per batch, then G2 for MS-2.1.

## 2026-12-12 12:15: WB-1.4.4 ACTIVE
- Base 987a195. Budget 18 weekly points (stop at 74%). Building BE-061, BE-063, BE-070 (be-builder) and UI-055, UI-056 (fe-builder). Then review, tester, Done-when, demo, G-P.
## 2026-12-12 09:15: WB-1.4.3 DONE (CHG-113)
- Done-when PASS; review PASS; calibration 8 points for 14 weekly points (rolling 10.4). Weekly about 54%. Nothing committed; base 76f7c2c.
- Waiting for the developer: (1) show wastage requests on /stock/adjustments? (2) alerts raised later the same day are not notified again (as TS-019 says), change it? (3) re-size of unstarted batches (rolling 10.4, not applied); (4) manual checks in the test report; (5) commit and push.
- Next: WB-1.4.4 (integration, barcodes, milestone demo and phase gate G-P) in a fresh session, /batch next.

## 2026-12-11 18:10: WB-1.4.3 stock-alerts notification added (CHG-111); review still to run
- Developer approved the contract change. 5-hour 87% (resets 14:50 UTC), weekly 47% (batch stops at 57%). Nothing committed; base 76f7c2c.
- Open decision: wastage approval requests show on no requester screen (UI-047).
- Next: code review (all of CHG-108 to CHG-111), fixes, tester, Done-when, statuses, FEATURE.html, calibration, redate.

## 2026-12-11 18:03: WB-1.4.3 built; paused before review (5-hour window 85%)
- CHG-108 backend, CHG-109 admin, CHG-110 package pin. Nothing committed; base 76f7c2c. Batch still ACTIVE. Weekly 47% (batch stops at 57%); 5-hour resets 14:50 UTC.
- Open decisions: (1) add stock-alerts to NotificationType (contract change; BE-059 stays IN-PROGRESS without it); (2) wastage approval requests show on no requester screen (/stock/adjustments filters kind=adjustment); needs a UI-047 decision.
- To check in review: three existing tests changed (ProductImageTests, ProfileAndFileTests, StockTestBase); extra module permissions the new forms need (units, products, categories, suppliers, stock view).
- Next: code review, fixes, tester, Done-when, statuses, FEATURE.html, calibration (make-plan.ps1 -Action close), redate.

## 2026-12-11 17:15: WB-1.4.3 ACTIVE (stock masters, alerts, valuation)
- Items: BE-056 to BE-060, UI-050 to UI-054, SEC-BE-019 to SEC-BE-022; migration Ms14StockMasters. Base 76f7c2c, clean tree. Weekly 39% (batch stops at 57%), 5-hour 22%.
- Next: backend and admin builders, review, tester, Done-when, close-out.

## 2026-12-07 23:30: Approval notifications DONE (CHG-107)
- Built, reviewed (4 minor findings fixed), tester PASS. BE-054, REQ-026, TS-009, UI-022, UI-047 IMPLEMENTED. Nothing committed; base 05d1749. Manual checks in docs/test-results/WB-1.4.2-approval-notifications.md (throwaway database).
- Next: developer commits and pushes; then WB-1.4.3 in a fresh session (`/batch next`).

## 2026-12-07 19:35: Approval notifications: G1 passed, specs written, waiting for G2 (CHG-103)
- Follow-up of WB-1.4.2 (about 2 points, before WB-1.4.3): NotificationType += approval-requested, approval-decided; notification links stored; per-type email defaults; StockRefused lists 422 approval-failed. Changed: REQ-026 criterion 3, TS-009, TS-017 steps 6/6a/9, BE-054, BE-T-157, UI-022, UI-047 (`?status=` filter), UI-T-086, SEC-BE-020, traceability. api-contract.approved.yaml not replaced yet.
- Open: developer approves G2 and the 4 defaults (decision link `/stock/adjustments?status=...`; deactivated requester gets nothing; follow-up not a new batch; REQ-026 tag stays IN-PROGRESS). Then copy api-contract.yaml over api-contract.approved.yaml and build (be-builder, fe-builder), review, test.

## 2026-12-07 19:15: WB-1.4.2 DONE (CHG-102)
- Done-when PASS; tester PASS after one test-fix round (docs/test-results/WB-1.4.2.md, 6 manual checks on a throwaway database). Review: 2 rounds (round 1 major double-posting on idempotency takeover, fixed). Calibration 7 points for 15 weekly points; rolling 11.4. Usage: 5-hour 84%, 7-day 15%. Nothing committed; base 2749aa0.
- Waiting for the developer: approval notifications (contract change, BE-054 stays IN-PROGRESS); contract text for 422 `approval-failed`; re-size of the batches not started (proposal: no move inside MS-1.4, WB-1.4.3 at 8 points fits 11.4 and WB-1.4.4 is integration; apply the measured figure at the Phase 2 re-plan); commit and push.
- Next: WB-1.4.3 (raw material, packing and label stock, alerts, valuation) in a fresh session, `/batch next`.

## 2026-12-07 17:00: WB-1.4.2 ACTIVE (stock engine)
- Items: BE-051 to BE-055, UI-046 to UI-049, SEC-BE-019, SEC-BE-020, SEC-UI-009; migration Ms14StockEngine. Base 2749aa0 (WB-1.4.1 committed). Budget: weekly window reset, 0% to 18% (developer reported about 0%, 5-hour 0%).
- Re-size proposal from CHG-097 (rolling 12.1 points per batch) is still waiting for the developer; WB-1.4.2 runs as planned (7 points).
- Next: backend and admin builders, review, tester, Done-when, close-out.

## 2026-12-06 21:42: WB-1.4.1 DONE (CHG-097)
- Tester PASS (docs/test-results/WB-1.4.1.md). Statuses and FEATURE.html done; secret scan clean. Calibration: 8 points for 12 weekly points (71% to 83%), rolling 12.1 points per batch; re-size of the batches not started proposed, NOT applied (waits for the developer). Timeline redated. Nothing committed; base f9f917d.
- Next: WB-1.4.2 (stock engine) in a fresh session. Developer manual checks listed in the test report (use a throwaway database).

## 2026-12-06 18:03: G2 approved for MS-1.4, WB-1.4.1 starting (CHG-093)
- Specs and OQ defaults approved, re-size applied (8 / 7 / 8 / 6), approved contract replaced. Budget: weekly 71% to 89%, stop line 95%. Nothing committed; base f9f917d plus the uncommitted spec changes.
- Next: build WB-1.4.1 (BE-050, BE-068, BE-069, BE-062; UI-044, UI-045, UI-059, UI-064).

## 2026-12-06 18:00: MS-1.4 specs written, waiting for G2 (CHG-092)
- Detailed specs for WB-1.4.1 to WB-1.4.4 in tech-spec, backend/ui scopes, security, api-contract.yaml and the batch files. Open: developer answers OQ-38 to OQ-54 and C-5 to C-7, decides the re-size (barcodes to WB-1.4.4), approves (G2) and copies api-contract.yaml over api-contract.approved.yaml. Before the build: lint the contract (`npm run gen:api` in apps/admin). Next after G2: `/batch next` (WB-1.4.1).
## 2026-12-06 17:30: MS-1.3 follow-ups closed (CHG-091)
- Done: demo mail subject, audit 365/366 explained, npm audit 0 findings, plan re-size checked (not applied), test Postgres without disk flushes. Open: one clean full backend run (do it first thing, nothing else running; about 15 to 30 min). Next: WB-1.4.1 in a fresh session (`/batch next`).
## 2026-12-06 15:20: UI-043 Hallmark gates cleared (CHG-088)
- Gates 48 and 67 fixed in code (see CHG-088). Open: F1 intermittent connection timeouts in full backend runs.
## 2026-12-06 14:44: MS-1.3 ACCEPTED by the developer (CHG-087)
- Developer tested and accepted MS-1.3; committed as 9f9d13f, not pushed (developer pushes). Next: MS-1.4 (Products and the stock engine), start with `/batch next` in a fresh session.
## 2026-12-06 09:04: WB-1.3.4 DONE (CHG-086); MS-1.3 waits for the developer
- Done-when passed (backend 810/810 full run, admin suites, e2e 123/123, live J-7 3/3 and J-6, smoke, demo steps covered). Nothing committed or pushed. Milestone MS-1.3 is NOT accepted: the developer walks docs/demo/MS-1.3.md and runs the manual checks in docs/test-results/WB-1.3.4.md.
- Next: developer test of MS-1.3, then MS-1.4 (not started).
## 2026-12-06 06:52: WB-1.3.4 built and reviewed; tester running
- Built: BE-049 (journey test BE-T-104, docs/demo/MS-1.3.md and data), UI-043 (J-7 mocked and live, axe test, staff-meter fix). Review PASS with five minor findings, all fixed. Full backend runs: 498/529 then 521/529 (connection timeouts); test fixture changed since, tester is the first full run with it.
- Next: tester verdict (docs/test-results/WB-1.3.4.md), fixes, Done-when, CHANGELOG, statuses, FEATURE.html, calibration, redate, push plan; leave MS-1.3 waiting for the developer. Weekly 63% (stop 90%).

## 2026-12-06 05:21: WB-1.3.4 ACTIVE
- Integration batch (BE-049, UI-043). Base 45f2839 plus the uncommitted WB-1.3.2 and WB-1.3.3 tree. Weekly 59% (stop 90%), 5-hour 0%.
- Next: journey tests, demo script and data, then regression (the Done-when check needs the full backend suite green in one run), review, tester, close-out.

## 2026-12-06 03:30: WB-1.3.3 DONE (CHG-085); ready for WB-1.3.4
- Tester PASS (docs/test-results/WB-1.3.3.md): batch 71/71, admin 421 unit, 106 mocked browser, live walk on a throwaway database. Full integration run 501/528, the 27 failed passed on rerun (26 Npgsql timeouts; 1 DatabaseRoleGuard case with no exception; causes not established). After the tester: review round 3 xlsx fixes; batch 76/76, unit 271/271, architecture 10/10.
- Calibration: 7 points for 11 weekly points; rolling 8.3. Usage 5-hour 77% (resets 05:10), weekly 59% (stop 90%). Nothing committed; base 45f2839.
- Developer to check: smoke.cmd after stop.cmd and start.cmd (migration Ms13ImportExport; recreate a local database that applied an earlier version of it); manual checks in the test report; the integration suite's timeouts on this computer; commit and push when ready.
- Follow-ups: WB-1.4.1 products (apply-to-selected, propagation, product import definition); audit log history uses 365 days against the server's 366 (same clock margin as the one fixed for tax history).
- Next: WB-1.3.4 (integration batch) in its own session.

## 2026-12-06 02:50: WB-1.3.3 review rounds 1 and 2 fixed (CHG-082 to CHG-084); round 3 review and tester running
- Last builder results: unit 266/266, architecture 10/10, Batch=WB-1.3.3 integration 30/30, admin 421 unit and 106 mocked browser. Full backend suite not rerun since the fixes (tester does it). Report: docs/test-results/WB-1.3.3.md.
- Next: close-out (statuses, changelog, calibration, FEATURE.html, TIMELINE, batch DONE). 5-hour 63% (resets about 05:10), weekly 58%.

## 2026-12-06 01:36: WB-1.3.3 built; review round 1 running
- Built: BE-045, BE-066 (CHG-079), BE-046 to BE-048 (CHG-080, migration Ms13ImportExport 20261205191554), UI-041, UI-042, UI-058 (CHG-081). CORS now exposes Content-Disposition (to log at close-out). Builder results: Batch=WB-1.3.3 50/50, unit 251/251, architecture 10/10, integration 515/522 (4 Npgsql timeouts, 2 slow 500s passed on rerun, 1 permission test fixed); admin 419 unit, 106 mocked browser.
- Next: review fixes, tester (Done-when check, real-API wiring), close-out. 5-hour 40% (resets about 05:10), weekly 54%.
- For the developer: a local database that applied an earlier Ms13ImportExport must be recreated.

## 2026-12-06 00:15: WB-1.3.3 ACTIVE
- Base 45f2839 plus the uncommitted WB-1.3.2 tree. Developer away: batch budget and one-per-day do not stop; weekly stop 90% (49% at start); 5-hour reset resumes by itself.
- Building: backend unit A (BE-045, BE-066; CHG-079) and admin (UI-058, UI-041, UI-042; CHG-081); then backend unit B (BE-046, BE-048, BE-047; CHG-080). Then review, test with the Done-when check, close-out.

## 2026-12-06 00:07: WB-1.3.3 session has go; waiting for the 5-hour reset
- 5-hour 89% (resets 00:10), weekly 48% (stop 90%). Nothing of WB-1.3.3 built yet; resume scheduled 00:13. Next: open the batch (/batch next), then build, review, test, close-out.
- tax_rate_changes rate columns must be numeric(6,3) like the CGST and SGST columns of WB-1.3.2.

## 2026-12-06 00:06: WB-1.3.2 DONE (CHG-078); go sent to the WB-1.3.3 session
- Tester PASS (docs/test-results/WB-1.3.2.md). Full integration run 485/499, failures passed on rerun (mostly Npgsql timeouts; 3 causes not established). Calibration: 7 points for 6 weekly points; rolling 7. Re-size of unstarted batches proposed by the tool, not applied. Usage 5-hour 88% (resets 00:10), weekly 48%. Nothing committed; base 45f2839.
- Developer to check: smoke.cmd after stop.cmd and start.cmd (new migrations; recreate a local database that applied an earlier Ms13CatalogueAndTax); the manual look at the new screens; CA to confirm seeded GST rates; commit and push when ready.

## Decisions taken for the developer
- WB-1.3.4: side-menu group headings stay uppercase as in the approved mock-up; Hallmark source gate 67 (and gate 48 on the .dark token block, judged a tool false positive) therefore stay open. Say if the headings should lose the uppercase.
- WB-1.3.4: test fixture only: connection timeout 60 s, retry of the set-up connection and more spare thread pool threads against the full-run timeouts on this computer.
- WB-1.3.3: a units import that changes or removes a saved conversion needs `units:delete`; without it the row is invalid (`forbidden`).
- WB-1.3.3: no per-company cap on the one import worker (needs a new problem code, so a contract change). Marked shortcut(BE-046). Validation of 5,000 rows also holds row locks for about 20 s.
- WB-1.3.3: xlsx files with array or data table formulas (including Excel dynamic arrays), over 10,000 hyperlinked cells, or very large ranges, names or column spans are refused as unreadable. A worst-case file can still use a few hundred MB while read (estimate).
- WB-1.3.3: first save of tax defaults and a change of only 'Prices include tax' save without the confirm dialog; rate history shows the last 360 days; export applies only the search text, not the category 'Show' or supplier 'Status' filters (contract has only q).
- WB-1.3.3: place of supply without a rate returns no components; a column missing from an import file keeps the saved value, an empty cell clears it. CORS now exposes Content-Disposition. CsvHelper pinned at 33.1.0.
- WB-1.3.3: the plan re-size proposed after calibration (rolling 8.3 points) is not applied; it waits for your OK.
- WB-1.3.2: tax defaults stay Company Admin only (approved contract), no login-as; UI-040 text records it. Say if staff with tax:view should read it (contract change).
- WB-1.3.2: CGST and SGST take 3 decimals so 0.25% can be a default. No tax type, HSN usual rate or brand active flag (not in the contract).

## 2026-12-05 23:08: developer away; weekly stop 90%; sessions for WB-1.3.3 and WB-1.3.4
- Developer, in chat: auto-resume after a 5-hour limit; finish WB-1.3.3 and WB-1.3.4 with full testing without stopping, each in a new session; take decisions yourself; work until the weekly limit reaches 90%, then stop.
- Applied: delivery.json stop_line 90, project_share_pct 100. Order: this session closes WB-1.3.2, then sends go to local_86c73680-963a-4029-bb2a-d21ec319e05f (WB-1.3.3); when that is DONE, go to local_f2f68c34-f5ec-4b01-91d1-d34a6867de2f (WB-1.3.4). One writer at a time, same folder, nothing committed or pushed. Milestone acceptance stays with the developer.

## 2026-12-05 23:03: WB-1.3.2 built and reviewed; tester running
- Built (CHG-075, CHG-076), review round 1 fixed (CHG-077 backend; two admin fixes in CompanyCategoryDialog and tax-settings.test, log them at close-out). Tester running; report goes to docs/test-results/WB-1.3.2.md.
- Usage 5-hour 79% (resets 00:10, resume scheduled 00:13), weekly 47%. Next: close-out, then WB-1.3.3.
- For the developer: tax defaults company-admin only versus UI-040 read-only for tax:view (and no login-as); a local database that applied an earlier Ms13CatalogueAndTax must be recreated.

## 2026-12-05 22:12: WB-1.3.2 ACTIVE; developer: continue until the limits
- Developer, in chat: do not stop; continue while the weekly and 5-hour limits allow. Applied as: the batch budget (42% to 55% weekly) and the project share do not stop the run; the 95% stop line stays; if limits remain after WB-1.3.2, go on to WB-1.3.3 (MS-1.3 specs approved). Nothing committed or pushed; base 45f2839.
- Running: be-builder (BE-039, 040, 042, 043, 044; CHG-075) and fe-builder (UI-036, 037, 039, 040; CHG-076). Then review, test with the Done-when check, close-out.

## 2026-12-05 21:29: F1 fixed (CHG-074)
- Message now "Details and keys needed"; smoke passed on the developer's running app earlier (21:2x). Committed on the developer's request (base 2a0d181), not pushed. Next: developer pushes and checks GitHub CI, tries the screens, WB-1.3.2 in a fresh session.

## 2026-12-05 20:31: WB-1.3.1 DONE (CHG-073)
- Tester PASS with finding F1 (WhatsApp on an empty company says "Details needed", not keys needed): developer decision. Nothing committed; base 2a0d181.
- Developer: stop.cmd then start.cmd (two new migrations), smoke.cmd, manual checks in docs/test-results/WB-1.3.1.md; commit when asked (after run/secret-scan.ps1); on approval docs/api-contract.approved.yaml is already the current contract.
- Next: WB-1.3.2 in a fresh session (/batch next).

## 2026-12-05 19:31: WB-1.3.1 all items built; review round 1
- Backend unit 2 (CHG-070) and admin screens (CHG-071) built. Builder results: Batch=WB-1.3.1 41/41, admin 360 unit, 85 mocked browser. Full backend suite not run since unit 2.
- In progress: backend+security review and admin review. Then fixes, tester (Done-when check, full suites), close-out. 7-day window 38% (budget stop 46.5%).

## 2026-12-05 18:13: WB-1.3.1 unit 1 built; paused for the 5-hour window (92%, resets 19:10)
- Built, NOT reviewed (CHG-069): BE-036, BE-041, IN-PROGRESS. Builder report: Release build and format clean, unit 190/190, architecture 9/9, integration 477/479 (2 Npgsql timeouts in OffboardingLoginAsTests passed 4/4 on rerun), filter Batch=WB-1.3.1 15/15.
- Next at 19:14 (one-time resume scheduled): unit 2 (BE-037, BE-038), fe-builder, review, test with the Done-when check, close-out. 7-day window 36% (budget stop 46.5%).
- For unit 2: master_configuration is not in migration Ms13CompanySetup; add a second migration (regenerate the first only if no database has applied it). Add the table to CompanyExportReader, CompanyPurger, SchemaSql grants, the cross-tenant seed, CompanySetupOffboardingTests.NewTables and the contract test ImplementedOperations. Reuse SecretScopes.Company, SecretMaskDto.Of, SecurityEvents.SecretSaved, PartialUpdate; secret-used event missing. ISecretStore calls pass the scope inline (architecture test). New login-as routes go in PermissionTests.CompanySetupRoutes.
- For review to confirm: new RequireCompanySetup policy admits login-as on profile and settings (TS-012 step 9); contract followed over scope text (stale version 409, idle 401 session-expired, approvalValue max 99999999).

## 2026-12-05 17:22: WB-1.3.1 ACTIVE
- Developer: start now; if the 5-hour limit hits, continue after the reset (19:10 IST). Project share raised to 75. Budget: 7-day window 33% to 46.5%; 5-hour 73% at start. Base commit 2a0d181; the MS-1.3 documents are uncommitted.
- Order: be-builder unit 1 (BE-041 units, BE-036 settings), unit 2 (BE-037, BE-038); fe-builder (UI-033, 034, 035, 038); review (max 3 rounds); test with the Done-when check; close-out.
- Kalgee.Api is running from the developer's session: build and test with -c Release.
- In progress: unit 1.

## 2026-12-05 17:17: G2 approved for MS-1.3, WB-1.3.1 not started (CHG-068)
- Approved contract replaced. Next: /batch next for WB-1.3.1 in a fresh session, after a higher project share (/batch share N) or the weekly reset (2026-12-07 10:30 IST). Nothing committed; base 2a0d181.

## 2026-12-05 17:05: MS-1.3 specs wait for G2 (CHG-067)
- Developer: review and approve; answer or accept OQ-21 to OQ-37 (tech-spec 5.1), above all OQ-21 to OQ-24 (contradictions). On approval copy docs/api-contract.yaml over docs/api-contract.approved.yaml before committing.
- Then /batch next for WB-1.3.1. The budget script reports this project's weekly share used (54 points counted against 50%); the live meter showed weekly 29%, 5-hour 40% (resets 2026-12-07 10:30 and 2026-12-05 19:10 IST). Starting before the reset needs a higher share.
- WB-1.3.3 looks larger than 7 points (export is the first carry-over candidate). Nothing committed; base 2a0d181.

## 2026-12-05 15:58: WB-1.3.0 DONE (CHG-063)
- Tester PASS. Nothing committed; base b6f10f6. Open: BUG-008; developer to look at both themes via start.cmd; commit when asked (after run/secret-scan.ps1).
- Next: WB-1.3.1 (company settings), best in a fresh session.

## 2026-12-05 15:18: G2 approved, WB-1.3.0 building (CHG-062)
- fe-builder: UI-060 to UI-063. Then lint, typecheck, tests, build, e2e, review, test, close-out. Nothing committed; base b6f10f6.

## 2026-12-05 15:11: WB-1.3.0 documents written, waiting for G2 (CHG-060)
- G1 passed. REQ-148/149, TS-024, UI-060..063, SEC-UI-007. Next after approval: fe-builder work for WB-1.3.0. MS-1.2 is committed (d9d7c57, b6f10f6); only the WB-1.3.0 documents are uncommitted. Written inline, without the spec-writer agent.

## 2026-12-05 14:55: MS-1.2 committed (d9d7c57) and pushed; admin audit fix waits for commit (CHG-059)
- GitHub run 12: backend, api-contract, secret-scan passed; admin failed on the dependency audit. cross-spawn updated locally, checks pass. Next: commit when asked, developer pushes, confirm GitHub green. The integration suite passed on GitHub; the intermittent timeouts seen so far are on the developer computer.

## 2026-12-05 14:35: test connection pooling in; full integration run still not reliably green (CHG-058)
- Stopped after the allowed fix rounds. Open: intermittent 15 s connection timeouts to the test container on this computer (cause unknown); compare with GitHub CI after the push. Nothing committed; base fa1115e.

## 2026-12-05 14:16: Slate theme + required-field marks, Stage 1 (waiting for G1)
- Developer picked design C (Slate) from docs/design/ui-preview.html (CHG-058) and asked for a red asterisk and highlight on required fields. No code or specs changed yet; MS-1.2 work still uncommitted.

## 2026-12-05 13:20: full integration run 464/472; failures pass on rerun (CHG-057)
- No single full run has passed since CHG-052. Suspect local port or database connection pressure in the test setup; not established. Nothing committed; base fa1115e.

## 2026-12-05 12:55: payment checks complete (CHG-054 to CHG-056)
- Successful and failed Razorpay test payments and Checkout on a production build passed; retention confirmed. Tunnel and preview server stopped. Nothing committed; base fa1115e.
- Open: CA check of the invoice PDF; integration tests in one single run; commit, push, GitHub CI; disable the Razorpay webhook; then G2 for MS-1.3.

## 2026-12-05 12:50: failed Razorpay payment verified (CHG-055)
- Tunnel stopped. Open: developer to confirm the payment window on the production build (localhost:4173, SEC-UI-004 headers) showed no Content Security Policy error.

## 2026-12-05 12:45: retention confirmed; failed-payment and production-build checks running (CHG-054)
- Developer confirmed what offboarding deletion keeps. Waiting for the developer to run a failed Razorpay test payment on a production build served at localhost:4173 with the SEC-UI-004 headers; a temporary tunnel is open and must be stopped afterwards.

## 2026-12-05 12:36: MS-1.2 accepted by the developer (CHG-053)
- MS-1.2 DONE; BE-M-001 passed; REQ-011 IMPLEMENTED. Nothing committed or pushed; base fa1115e.
- Developer: commit (when asked, after run/secret-scan.ps1) and push, then check GitHub CI; CA check of the invoice PDF; disable the Razorpay webhook that points to the stopped tunnel.
- Next: G2 for the MS-1.3 specs in a fresh session. Open items: see CHG-053.

## 2026-12-03 20:23: BUG-007 and offboarding expiry fixed (CHG-052)
- All tests pass, the 472 integration tests only group by group (two single runs hit database timeouts on this computer). Nothing committed; base fa1115e. MS-1.2 still waits for the developer's test (docs/demo/MS-1.2.md).

## 2026-11-30 09:40: WB-1.2.3 and WB-1.2.4 DONE; MS-1.2 waits for the developer's test
- Both batches built, reviewed (one round each, fixes not re-reviewed) and tested: docs/test-results/WB-1.2.3.md, WB-1.2.4.md. Last full run 661/661 on the second attempt (first: one load timeout); after it one test-helper change, 89 subscription tests pass. Admin 322 unit, 59 mocked browser; live journeys and smoke on a throwaway stack. Nothing committed or pushed; base fa1115e.
- Developer: follow docs/demo/MS-1.2.md (read section 1 first: local database must be recreated, Secrets:MasterKey), BE-M-001, CA check of the invoice PDF, then accept MS-1.2; commit and push (CI not run for this work).
- To confirm: purge keeps billing and Super Admin audit entries (CHG-045); retention in Asia/Kolkata and other assumptions in the test reports. Open: BUG-007; some 422s missing from the contract; SEC-UI-004 lacks the Razorpay frame address; expiry job still acts on a company being offboarded.
- Re-size proposal, NOT applied: rolling 6.9 points per batch (weekly measure spread over a reset, rough). Remaining batches 5 to 9 points; only WB-1.4.1 (8) and WB-1.4.3 (9) are well above it: decide at the MS-1.4 G2.
- Weekly share: this project went past its 50% share on the developer instruction (weekly 82% at close, stop line 95% never reached).

## 2026-11-30 08:36: WB-1.2.4 review fix running; demo script drafted
- docs/demo/MS-1.2.md drafted from code and the live J-6 spec; not yet walked through (tester to verify).
- Review: major soft-delete / login-as hole being fixed. Open observation: at 375 px the success toast covers "Add staff member" for about 4 s.
- Next: final tester (full suites, live J-6, smoke, demo walk-through), close-out, re-size proposal, FEATURE.html.

## 2026-11-30 08:13: WB-1.2.4 backend built
- BE-067, BE-035 built (CHG-048): dotnet 658/658, journey found no product defect. Not reviewed. To check: soft delete does not end an open login-as session.
- Usage 5-hour 71% (resets 09:20), weekly 79% (resets 10:30). Next: UI-057, UI-032, review, full test, demo script.

## 2026-11-30 07:47: WB-1.2.3 DONE; WB-1.2.4 ACTIVE
- WB-1.2.3 closed (CHG-047), tester PASS (MANUAL PENDING: BE-M-001), docs/test-results/WB-1.2.3.md. Nothing committed; base fa1115e.
- Calibration: 8 points for 14 weekly points; rolling 8.5.
- WB-1.2.4 started on the developer instruction although the project's 50% weekly share has only 2 points left (stop line 95% still applies; delivery.json share unchanged). Order: be-builder (BE-067, BE-035), fe-builder (UI-057, UI-032), review, full test with live J-6 and smoke, demo script, close-out, re-size proposal (not applied).

## 2026-11-30 07:12: WB-1.2.3 review fixes done; tester running
- Backend fix CHG-045 (dotnet 650/650), admin fix CHG-046 (319 unit, 57 e2e). Next: tester, close-out, then WB-1.2.4.

## 2026-11-30 05:16: WB-1.2.3 all items built; review round 1
- UI-025..031 built (CHG-044): 310 unit, 57 e2e. Backend review: changes requested, fixes in progress (offboarding invoices, purge keeps billing and Super Admin audit rows = developer to confirm). Admin review starting.
- Usage 5-hour 35% (resets 09:20), weekly 75% (resets 10:30).

## 2026-11-30 04:41: WB-1.2.3 backend complete
- BE-034 built (CHG-043); builder: dotnet 634/634, format and secret scan clean. All backend items built, not reviewed.
- For the review fix round: renewal invoices still issued during offboarding; manual payment on a purged company's invoice not blocked.
- Usage 5-hour 8%, weekly 71%. Next: UI-025..031, then review, test, close-out; then WB-1.2.4.

## 2026-11-30 04:20: BE-034 builder resumed after a stall
- It stopped about 23:22 (no progress for 600 s). Offboarding code, migration and tests are partly written; not yet verified. Usage 5-hour 0% (reset), weekly 70% (resets 10:30).

## 2026-11-29 23:09: WB-1.2.3 unit 2 done
- BE-029, BE-030, BE-031, BE-033 built (CHG-042); builder: dotnet 627/627, batch filter 64/64, build and format clean. Not reviewed. Open at close-out: traceability rows; REQ-083 fields not in compliance profiles (decide before WB-1.4.1).
- Usage 5-hour 72% (resets 01:10), weekly 68%. Next: unit 3 (BE-034).

## 2026-11-29 22:18: WB-1.2.3 unit 1 done
- BE-032 and BE-065 built (CHG-041); builder: dotnet 595/595, batch filter 38/38, build and format clean. Not reviewed yet. Tags IN-PROGRESS.
- Developer: set Secrets:MasterKey (user secret) before saving provider keys. BE-M-001 not run.
- Usage 5-hour 60% (resets 01:10), weekly 67%. Next: unit 2 (BE-029, BE-030, BE-031, BE-033).

## 2026-11-29: developer instruction, unattended run (WB-1.2.3 and WB-1.2.4)
- Developer, in chat: complete batch 4 in this session too, with complete testing and a demo script; if the usage limit is reached, continue after the reset; complete MS-1.2 with all batches, accurately tested. The developer is away and cannot approve or answer.
- Applied as: run WB-1.2.3 then WB-1.2.4; the per-batch budget and the one-per-day mode do not stop the run today; the 95% stop line stays (pause there and continue after the reset). delivery.json unchanged.
- MS-1.2 is NOT marked complete and the next milestone does not start: the developer tests first. Nothing is committed or pushed. Open product decisions stay open and are listed.

## 2026-11-29 21:47: WB-1.2.3 ACTIVE
- Started with /batch next. Budget: 7-day window 64% to 73% (5-hour 43% at start). Base commit fa1115e.
- Order, with a usage check before each unit: (1) BE-032, BE-065; (2) BE-029, BE-030, BE-031, BE-033; (3) BE-034; (4) UI-025..031; review (security SEC-BE-011, 012, 015); test; close-out.
- BE-M-001 (real Razorpay test-mode checkout) needs the developer's keys and a public tunnel; automation uses a fake gateway.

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
