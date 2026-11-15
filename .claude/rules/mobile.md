---
paths:
  - "mobile/**"
---
# Mobile app rules (path-scoped; loaded only when working on the mobile app)

- Headless checks only (static analysis, unit, widget or component tests). No emulator, simulator or iOS build; do not start one. Device tests count only if they ran on a device I provided or I supplied the output (label it USER-RUN).
- The API stays backward compatible with every supported app version; the minimum version is in `docs/tech-spec.md` and `docs/mobile-scope.md`.
- Use the design tokens in `docs/design-brief.md`; logos come from `assets/brand/` and are never edited or redrawn.
- Never publish: no store uploads, no signing keys, keystores or provisioning profiles in the repository.
- Handle every state on the item, including offline and permission denied.
- The mobile app starts from the Clean Pattern Boilerplate (`F:\AndroidProjects\KalageeProject\Clean Pattern Boilerplate`, repo `yashASIT/CleanArchitectureBoilerplate`). Read its `AGENTS.md` and the `docs/` file for the task first. Scaffold new features and APIs with `jt_flutter_cli`, extend existing ones, keep mock repos and mock JSON for every API, run `flutter pub run build_runner build --delete-conflicting-outputs`, `dart format` and `flutter analyze`, and append an entry to the app's `docs/CHANGELOG_FOR_AI.md`. Never copy the boilerplate's secrets or env values; env files stay git-ignored.
