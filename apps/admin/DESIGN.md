# Kalagee Admin: design system (UI-001)

Locked design contract for `apps/admin`. Source of truth for values: `src/index.css`; rationale and the contrast table: `docs/design-brief.md` section 2. Look: "Slate" (flat surfaces, teal accent, quiet side menu) in a light and a dark theme (DES-010, DES-012).

## Tokens
| Group | Tokens | Notes |
|---|---|---|
| Surfaces and text | `background`, `card`, `popover`, `muted` (+ `foreground` partners), `border`, `input`, `ring`, `overlay` | Defined on `:root` (light) and `.dark`. Tailwind: `bg-card`, `text-muted-foreground`. `input` is the control border (3:1). |
| Primary and accent | `primary` (teal #0F766E light, #3CC6B7 dark), `accent` (+ `-foreground`) | `accent` for notices and highlighted choices. |
| Side menu | `sidebar`, `sidebar-foreground`, `sidebar-muted-foreground`, `sidebar-accent` (+ foreground), `sidebar-border` | The active item is neutral, not coloured; entries sit under group headings. |
| Status | `success`, `warning`, `danger` (= `destructive`), each with a `-muted` background | Text in the status colour on its `-muted` background. |
| Font | `--font-body` (Inter, system fallback) | Bundled from `@fontsource-variable/inter` (OFL-1.1); no font from another site (DES-020). Digits are tabular. |
| Type | `text-xs/sm/base/lg/2xl/3xl` = 12 / 14 / 16 / 20 / 24 / 32 px | Line height 1.5 body. |
| Spacing | `--space-1..8` = 4, 8, 12, 16, 24, 32, 48, 64 px | Use Tailwind's spacing scale (`p-4`, `gap-2`), which is built on `--spacing`. |
| Radius | 8 px (`--radius-2`); `--radius-1` = 4 px for small parts | `rounded-md/lg/xl..4xl` are all 8 px; no pill shapes. |

## Rules
1. No hex colours and no `[..px]` literals in class names outside `src/shared/ui` (lint rule, UI-T-002). Use tokens.
2. Components live in `src/shared/ui` (shadcn copies, edited deliberately: `sonner.tsx` no longer uses `next-themes`); features in `src/features`; the shell in `src/app`.
3. Interactive controls need an accessible name; icons are `aria-hidden`; focus ring is `ring-ring/50` (primary). Target: WCAG 2.2 AA (`eslint-plugin-jsx-a11y`, `npm run lint:tokens`).
4. Dialogs, sheets and menus use the Radix-based components (Esc closes, focus returned). Dialogs and sheets trap focus and lock page scroll; the user menu is non-modal (a modal menu fails the axe aria-hidden-focus rule).
5. **New screens use the theme roles and the components of `src/shared/ui`** (DES-014): no raw palette steps, no literal colours, and readable in both themes. A role changed in `index.css` must pass `npm run lint:tokens` in both themes. Prefer a role to a `dark:` class.

## Theme
- `src/shared/theme.ts`: Light, Dark or System (default); `dark` class on the root element; stored under `kalgee.theme` only for Light or Dark. The switch (`src/shared/theme-switch.tsx`) is in the top bar and on the signed-out pages.

## Forms (DES-013)
- A required field passes `required` to `FormField` (a choice group wraps its legend in `FieldTitle`); optional and not-applicable fields do not. The asterisk is CSS, so it is not in the label text. Never use the native `required` attribute.
- No "* Required" legend on forms: the asterisk on the field title is the only mark.
- Forms use `mode: 'onTouched'`; a `Controller` passes `field.onBlur` to its control. Highlight and message come from `aria-invalid` and the field's `error`.
- A message shown on blur must not move a control from under the pointer: `FormField` does this itself; a hand-written message that can appear on blur passes through `useAfterPress` (`src/shared/use-after-press.ts`).

## Shell (responsive)
- 1280 px and 768 px: top bar plus collapsible side menu (240 px, collapsed 64 px, icons only).
- Below 768 px: the menu opens as a left sheet from the "Open menu" button.
- Top bar: menu toggle, wordmark "Kalagee" (placeholder, DES-002), company name, theme switch, notification bell, user menu.
- Content: skip link, page header with breadcrumb, route-level Suspense skeleton, route error boundary with Retry, 404 page.
