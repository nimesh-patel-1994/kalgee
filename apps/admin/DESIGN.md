# Kalgee Admin: design system (UI-001)

Locked design contract for `apps/admin`. Source of truth for values: `src/index.css`; rationale and the contrast table: `docs/design-brief.md` section 2. Light theme only (DES-012). Status: proposed palette, to be confirmed in the first demo.

## Tokens
| Group | Tokens | Notes |
|---|---|---|
| Primary | `--color-primary-50..900`, `--color-on-primary` | `primary-500` = #2563EB (DES-010). Tailwind: `bg-primary-500`, `text-primary-700`. |
| Neutrals | `--color-neutral-50..900` | Cool grey. Input border = `neutral-500` (3:1). |
| Status | `--color-success`, `--color-warning`, `--color-danger` (+ `--color-on-*`) | All pass 4.5:1 with white. |
| Roles (page, card and popover surfaces are #FBFCFE, a hair-tinted paper; `on-*` labels stay pure #FFFFFF) | `--background`, `--foreground`, `--primary`, `--muted`, `--border`, `--input`, `--ring`, `--sidebar*` ... | shadcn role variables bound to the raw tokens; components use these (`bg-primary`, `text-muted-foreground`). |
| Font | `--font-body` (system stack) | No web fonts (DES-020). |
| Type | `text-xs/sm/base/lg/2xl/3xl` = 12 / 14 / 16 / 20 / 24 / 32 px | Line height 1.5 body. |
| Spacing | `--space-1..8` = 4, 8, 12, 16, 24, 32, 48, 64 px | Use Tailwind's spacing scale (`p-4`, `gap-2`), which is built on `--spacing`. |
| Radius | `--radius-1..3` = 4, 8, 12 px | Mapped to `rounded-sm/md/lg/xl..4xl`; no pill shapes. |

## Rules
1. No hex colours and no `[..px]` literals in class names outside `src/shared/ui` (lint rule, UI-T-002). Use tokens.
2. Components live in `src/shared/ui` (shadcn copies, edited deliberately: `sonner.tsx` no longer uses `next-themes`); features in `src/features`; the shell in `src/app`.
3. Interactive controls need an accessible name; icons are `aria-hidden`; focus ring is `ring-ring/50` (primary-500). Target: WCAG 2.2 AA (`eslint-plugin-jsx-a11y`, `npm run lint:tokens`).
4. Dialogs, sheets and menus use the Radix-based components (Esc closes, focus returned). Dialogs and sheets trap focus and lock page scroll; the user menu is non-modal (a modal menu fails the axe aria-hidden-focus rule).
5. `dark:` classes in the copies are inert until dark mode is agreed.

## Shell (responsive)
- 1280 px and 768 px: top bar plus collapsible side menu (240 px, collapsed 64 px, icons only).
- Below 768 px: the menu opens as a left sheet from the "Open menu" button.
- Top bar: menu toggle, wordmark "Kalgee" (placeholder, DES-002), company name (placeholder until UI-003), bell placeholder (disabled), user menu.
- Content: skip link, page header with breadcrumb, route-level Suspense skeleton, route error boundary with Retry, 404 page.
