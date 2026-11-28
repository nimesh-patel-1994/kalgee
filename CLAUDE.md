# ERPKalagee: Project Rules

Uses the `dev-pipeline` toolkit. Documents are in `docs/` (see `docs/SystemDesign.md` first; its YAML header names the stack). `.dev-pipeline/intake.md` is the agreed
starting brief; `docs/` is the source of truth after `/init-project`. This folder is its own git repository and Claude session; do not touch other projects.
Keep this file short: detail lives in the documents, the skills and `.claude/rules/`. Each rule that came from a past failure carries a `(why: ...)` note, so `/tidy` never removes it blindly.

## Project commands and pitfalls
<!-- Filled by /init-project and kept current by the builders. Exact commands only; remove lines that stop being true. -->
- Layout (from `docs/SystemDesign.md`): API in `src/` (`Kalgee.Api`, `.Application`, `.Domain`, `.Infrastructure`), tests in `tests/`, web apps in `apps/admin` and `apps/storefront`, Flutter app in `mobile/` (PH-6). The delivery plan lives in `Initial-Requirement/` (`plan_root`), requirements source `Initial-Requirement/FeatureListing.md`.
- Build: API `dotnet build -warnaserror`; web apps `npm ci` then `npm run build` in each app folder; mobile `flutter pub get` in `mobile/`.
- Test (unit / integration, what they need): API `dotnet test` (integration tests need Docker for a PostgreSQL Testcontainer); web `npm test -- --run --coverage` plus Playwright for journeys; mobile `flutter test`.
- Lint / format: API `dotnet format --verify-no-changes`; web `npm run lint` and `npm run typecheck` (plain `npx tsc --noEmit` checks nothing there); mobile `dart format lib test` and `flutter analyze`.
- Run locally: double-click `start.cmd` (created by `/run-kit` at each phase close-out; `stop.cmd` stops it). Android test build: `build-apk.cmd` (output in `mobile-publish\android`)
- Re-date the timeline after every work batch close-out: `node .dev-pipeline/redate.mjs` (writes `Initial-Requirement/TIMELINE.md`; add `--per-day N` to force a pace). `/batch mode until-limit` switches to several batches a day.
- Pitfalls and checks that catch them: tenant leaks (cross-tenant regression suite in every integration batch); negative or concurrent stock (stock engine concurrency tests); GST invoice numbering and tax maths (CA review of the invoice layout before WB-2.2.2 closes); mobile API breaking changes (`/v1` contract tests); line endings on Windows (git `autocrlf=true`, keep CRLF files consistent).

## Rules for every agent
1. Read the `docs/SystemDesign.md` header before acting. Never assume a stack; a missing answer is a question for me.
2. Status tags follow the `status-tracker` skill; never change a tag outside your role.
3. Gates, never skipped: (G1) I say "proceed" on the agreed idea, stack and environment; (G2) I approve the documents; (G3) I run `terraform apply`
   myself; (G4) I run device checks and publish to stores myself; (G-P) I accept each delivered phase.
4. Never run `terraform apply` or `destroy`, change live cloud resources, upload to a store, or create signing keys. I run `start.cmd`; you only dry-check it.
5. Every change is logged in `docs/CHANGELOG.md` with date, time and change-set ID.
6. Review and test fix loops stop after 3 rounds and report.
7. If `mcp_servers` in the SystemDesign header is not empty, use those servers for platform facts; if one is not connected, say so and stop that step.
8. No emulator by default: mobile is verified headless; device checks are `MOB-M-*` items for me; never report a device-only check as passed. (Detailed mobile rules: `.claude/rules/mobile.md` when the project has a mobile app.)
9. Never copy text, images, logos, fonts or code from reference sites; content is original or dummy data. A UI reference (`/inspire`) gives design only, never requirements, features or data.
10. UI-first: for a project with a UI the first phase is a prototype on a mock API; after I freeze the design (`/ui-review freeze`) visible changes need an explicit unfreeze (`ui-first` skill).
11. Fast path: `/quick` for a small change in one layer with no contract, security or frozen-UI impact; everything else goes through `/feature`.
13. Client guide: `docs/FEATURE.html` (skill `feature-guide`) lists only implemented and tested features in plain language; update it after every phase, feature, bug or visible change. `requirements.md` is internal, never for the client.
12. Before a commit run `run/secret-scan.ps1`; never print a secret value; acceptance criteria need named tests (`test-automation` skill).
10. Work in phases (`docs/phases.md`, `/phase`) and follow the `token-economy` skill; models per role are in `.dev-pipeline/models.json` (`/models`).
11. Long work: keep `docs/HANDOFF.md` current; follow `/budget`, `/handoff`, `/resume`. If `.dev-pipeline/STOP` exists, finish the current unit and stop.
12. Git: never commit secrets or `.env`; commit only when I ask; never push: I push from my own terminal (`/push-plan` lists the commands); never force-push or rewrite history.
    Not through the app's "Continue in cloud" (it skips hooks). Never enable auto-fix or "Merge when ready" on a pull request.
14. Safety is enforced, not only written: the deny rules in `.claude/settings.json` and the toolkit's guard hook block `git push`, `terraform apply`/`destroy`, live cloud changes, store publishing, signing keys, secret reads and `--no-verify`. A blocked call is a gate, never something to work around. Personal, machine-specific notes or settings go in `CLAUDE.local.md` and `.claude/settings.local.json` (git-ignored).
15. Code follows the `coding-discipline` skill: assumptions stated first, the smallest complete change inside the agreed architecture, surgical diffs, a verifiable check per item, shortcuts marked `shortcut(<ID>)`.
16. Impact before change: when the code graph exists (`code-graph` skill, `scripts/code-graph.ps1`), every change that touches shared code starts with `affected` on what it changes.
17. Delivery: Phase â†’ Milestone â†’ Work batch (`phasing` skill, `.dev-pipeline/delivery.json`, plan in `docs/plan/`). Run one work batch with `/batch`; it uses at most its share of the day's usage budget, closes out with a calibration row, and carries over what is unfinished. Milestone specs are approved at the start of the week (G2).

## Pipeline
/feature -> requirements -> (G1) -> phase plan + SystemDesign + specs for the active phase -> (G2) -> build -> review -> test -> IMPLEMENTED -> phase gate (G-P) -> next phase
