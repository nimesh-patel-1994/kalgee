# WB-1.3.0 test results: Slate theme (light and dark) and required-field marks

- Date: 2026-12-05 15:57. Base: b6f10f6, changes uncommitted. Scope: `apps/admin` only. Backend tests not re-run (no backend change).
- Verdict: **PASS**. One item to clear before a commit: the secret scan (section 5).

## 1. Mechanical checks (run by the tester in `apps/admin`)
| Check | Result |
|---|---|
| `npm run lint` (ESLint and token contrast) | PASS, 30 pairs in both themes meet WCAG 2.2 AA |
| `npm run typecheck` | PASS |
| `npm test -- --run --coverage` | PASS, 33 files, 333 tests |
| `npm run build` | PASS |
| `npx playwright test` | PASS, 75 of 75 |

Coverage: statements 93.16 % (2837/3045), branches 87.95 % (1913/2175), functions 91.16 % (1156/1268), lines 95.33 % (2454/2574). No percentage target was found in SystemDesign, ui-scope or tech-spec. Lowest touched file: `ListSettingsForms.tsx` (about 10 % in unit tests; covered in part by the browser journeys).

## 2. UI-T scenarios
| ID | Test | Result |
|---|---|---|
| UI-T-061 | `src/design-system.test.ts`, `scripts/check-tokens.mjs` | PASS |
| UI-T-062 | `src/shared/theme.test.tsx` (ThemeStore) | PASS |
| UI-T-063 | `src/shared/theme.test.tsx` (ThemeSwitch, shell and sign-in) | PASS |
| UI-T-064 | `src/shared/required-fields.test.tsx` | PASS |
| UI-T-065 | `src/shared/required-fields.test.tsx` | PASS |
| UI-T-066 | `e2e/theme.spec.ts` (light and dark, 375 and 1280 px, axe, no sideways scroll) | PASS |

## 3. Acceptance criteria
| REQ | AC | Named test | Result |
|---|---|---|---|
| REQ-148 | AC-1 no choice, dark device: dark | UI-T-062 "no choice on a dark device"; `theme.spec.ts` "a chosen Light theme stays..." | PASS |
| REQ-148 | AC-2 Light stays after reload | UI-T-062 "Light stays light after a reload"; same browser test | PASS |
| REQ-148 | AC-3 no contrast finding on any screen, either theme | UI-T-061, UI-T-066, existing axe journeys (light) | PASS (see gap 1) |
| REQ-149 | AC-1 new form: marks, nothing highlighted | UI-T-064; UI-T-066 | PASS (see gap 2) |
| REQ-149 | AC-2 leave or Save: highlight, message, nothing sent | UI-T-064; `theme.spec.ts` "an empty required field is highlighted on blur..." | PASS |
| REQ-149 | AC-3 not applicable: no asterisk | UI-T-065 | PASS |
| REQ-149 | AC-4 screen reader: required, name without asterisk | `theme.spec.ts` "the asterisk follows the title..." (Chromium accessibility tree); UI-T-064 | PASS (see note) |

Note on AC-4: the checkboxes of a required choice group (Roles) carry no `aria-required`; each is described "Required: at least one." No real screen reader was run.

## 4. Extra checks by the tester (temporary specs, removed afterwards)
- All other browser journeys repeated with a dark device (UI-T-066 and the REQ tests excluded): 59 of 59 PASS, including their axe scans.
- Empty submit, both themes, on sign in, forgot password, new staff, new role, change password, new company, new plan, new Company Admin role, and the category, announcement and invoice dialogs: nothing highlighted before, required note shown, nothing sent. Every highlighted control had `aria-required`, except the Roles checkboxes (note above).
- Sortable header hover (companies): light text rgb(23,26,25) on white; dark rgb(231,236,234) on rgb(17,20,19). axe colour contrast clean while hovering the header, a row and a menu link.
- Touch (375 px, touch emulation, both themes): tapping a checkbox or "Show password" while leaving an empty required field was not lost, and the field was highlighted. Real devices not run.
- Screenshots (44, not committed): `C:\Users\yashp\AppData\Local\Temp\claude\s\039865699296\scratchpad\shots`. A sample was viewed: it matches design C of `docs/design/ui-preview.html` (flat surfaces, quiet side menu, teal accent, same roles in both themes) and no unreadable text was seen. Disabled pager buttons are faint in dark (exempt from the contrast rule). The preview's search box, avatar and logo square are not built (DES-031: style only). Cosmetic: on Settings, Billing, the "GST rate (%)" field sits lower than its neighbour with a hint (not compared with the base).

## 5. Security checks
| Check | Result |
|---|---|
| SEC-UI-004 production build under the CSP | PASS for behaviour: the committed CSP journeys pass and the screens above worked under the header. FINDING (low, also on base b6f10f6): the browser raises a `securitypolicyviolation` event, `script-src eval`, from the schemas chunk (probably Zod's eval probe running before `jitless` is set). It is blocked and caught, nothing appeared in the console, and the committed test only reads the console. |
| SEC-UI-007 web storage | PASS: only `theme.ts` uses web storage; browser test asserts that `kalgee.theme` is the only value and is removed for System |
| `npm audit --omit=dev` | PASS, 0 vulnerabilities |
| `npm audit` (with dev tools) | FINDINGS: 10 moderate (minimatch under typescript-eslint); the base lock file also reports 10 moderate |
| `run/secret-scan.ps1` | FINDINGS: 1, `apps/admin/src/shared/required-fields.test.tsx:49`. False positive (the line reads a form field by its label); needs the `secret-scan:ignore` marker or a rename before a commit |
| Semgrep | NOT RUN (not installed): `pip install semgrep` |
| gitleaks | NOT RUN (not installed): `winget install gitleaks` |

## 6. Run kit and smoke
- `make-run-kit.ps1 -CheckOnly`: PASS (1 service, 2 apps, 0 warnings). `run/start.ps1 -DryRun`: PASS, nothing started.
- Smoke: PENDING for the developer (apps not running): `start.cmd`, then `smoke.cmd`. `@smoke` tag present in `e2e/shell.spec.ts`.
- No API or contract change; the browser mock stays typed against the contract (typecheck passes).
- Mobile, cloud, Flutter: not in this batch.

## 7. Gaps
1. The committed tests scan only the main screens in dark. Detail pages, tabs, most dialogs and banners are scanned in light only; they passed in dark in the temporary run (section 4). Suggestion: add a dark Playwright project.
2. No committed test checks every required mark on every form. The sweep in section 4 covers 11 forms; settings sections, profile, company detail dialogs and subscription dialogs rest on the review and the journeys.
3. Test names use `UI-T-nnn` or `(REQ-148)` / `(REQ-149)`, not the `REQ-nnn AC-n` form of the test-automation skill; the mapping is in section 3 and `docs/traceability.md`.
