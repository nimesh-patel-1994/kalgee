# Design Brief — ERPKalagee

> Look and feel inputs for every UI. Owned by the `design-brief` skill; read by `ui-scope`, `mobile-scope`,
> `fe-builder` and `mobile-builder`. Status tags: `ID [STATUS YYYY-MM-DD HH:MM]`.
> Every item is optional. A value marked **(default)** was assumed because the user gave none; it can be changed any time
> through `/feature`, which marks the affected `UI-` and `MOB-` items CHANGED.
> At init the developer chose to decide the look with the design system in WB-1.1.1 (a proposed palette and fonts are reviewed in the first demo).

## 1. Brand
- DES-001 [IMPLEMENTED 2026-12-05 16:10] Product / brand name: Kalagee (project folder: ERPKalagee)
- DES-002 [NEW 2026-11-14 10:40] Logo: none (wordmark placeholder "Kalagee"); to be supplied. Place files in `assets/brand/`.
  - Variants: none yet
  - Minimum size and clear space: to be set when a logo exists
- DES-003 [NEW 2026-11-14 10:40] Tone (default): calm, professional, data-dense but readable (an ERP used all day by staff)

## 2. Colour
- DES-010 [IMPLEMENTED 2026-12-05 15:58] Primary: teal #0F766E in light, #3CC6B7 in dark (design C "Slate", chosen 2026-12-05; replaces blue #2563EB)
- DES-011 [NEW 2026-11-14 10:40] Accent: none
- DES-012 [IMPLEMENTED 2026-12-05 15:58] Light and dark mode: both, with a Light / Dark / System switch; System is the default
- DES-013 [IMPLEMENTED 2026-12-05 15:58] Required fields: asterisk in the danger colour directly after the field title, no space ("Name*"); empty-and-touched fields get a danger border, a light danger background and a message
- DES-014 [IMPLEMENTED 2026-12-05 15:58] Every new screen uses the semantic roles below and the components in `src/shared/ui`; no raw palette steps or literal colours in features

### Slate theme: semantic roles (replaces the blue palette below when WB-1.3.0 is built)
| Role | Light | Dark |
|---|---|---|
| background | #FFFFFF | #111413 |
| card, popover | #FFFFFF | #161A19 |
| foreground | #171A19 | #E7ECEA |
| muted | #F2F4F3 | #212725 |
| muted-foreground | #56605D | #A2ADA9 |
| border | #E4E8E7 | #2B3230 |
| input (control border) | #6F7976 | #707C78 |
| primary / on-primary | #0F766E / #FFFFFF | #3CC6B7 / #06201D |
| accent / on-accent | #E3F4F1 / #0B5750 | #15332F / #A7EAE1 |
| sidebar / text | #F7F9F8 / #252B29 | #0D100F / #D6DDDB |
| sidebar muted text | #5C6663 | #96A19D |
| sidebar active / text | #E6ECEA / #101413 | #232A28 / #FFFFFF |
| success / its background | #11683A / #E2F5E9 | #6FDC9C / #12321F |
| warning / its background | #8A4B08 / #FDF0DA | #F5C06A / #372608 |
| danger / its background | #A81B1B / #FDE8E8 | #FF9C9C / #3B1717 |

Radius 8 px; system font stack and type scale unchanged. The preview pairs passed the WCAG 2.2 AA contrast check (CHG-058); WB-1.3.0 moves that check into `npm run lint:tokens` for both themes.

Derived palette and contrast results (WB-1.1.1, UI-001; derived with a small Node script because Python is not installed; the values live in `apps/admin/src/index.css` and are checked by `npm run lint:tokens`, `apps/admin/scripts/check-tokens.mjs`). Status: proposed, to be reviewed in the first demo (open question 1).
- Primary scale: hue 221.2 degrees, `primary-500` is the agreed #2563EB (DES-010); the other steps keep the hue and step the lightness (50: 97%, 100: 94, 200: 87, 300: 77, 400: 65, 600: 46, 700: 38, 800: 31, 900: 24). `on-primary` is #FFFFFF.
- Neutrals: hue 220 with 12 to 14 % saturation, a cool grey. Input borders use `neutral-500` (3:1 against white, WCAG 1.4.11); card and table borders use `neutral-200` (decorative).
- Status colours (text-safe on white and with white labels): success #15803D, warning #B45309, danger #B91C1C, each with `on-*` #FFFFFF.
- Type: system font stack (`--font-body`), scale 12 / 14 / 16 / 20 / 24 / 32 px, line height 1.5. Radius `--radius-1..3` = 4, 8, 12 px (no pill shapes). Spacing `--space-1..8` = 4, 8, 12, 16, 24, 32, 48, 64 px.

| Token | Value |
|---|---|
| primary-50 | #F0F4FF |
| primary-100 | #E1EAFE |
| primary-200 | #BFD2FD |
| primary-300 | #8EB0FA |
| primary-400 | #5588F6 |
| primary-500 | #2563EB |
| primary-600 | #1451D7 |
| primary-700 | #1344AE |
| primary-800 | #14398A |
| primary-900 | #122D68 |
| neutral-50 | #F9FAFB |
| neutral-100 | #F3F4F6 |
| neutral-200 | #E5E7EB |
| neutral-300 | #D0D4DC |
| neutral-400 | #9BA2B0 |
| neutral-500 | #677183 |
| neutral-600 | #515867 |
| neutral-700 | #3F4550 |
| neutral-800 | #282C33 |
| neutral-900 | #191B1F |
| success / warning / danger | #15803D / #B45309 / #B91C1C |

WCAG 2.2 AA contrast (4.5:1 for text, 3:1 for icons, control borders and focus rings); every pair passes (page surface, card and popover use a hair-tinted #FBFCFE; labels on saturated fills stay pure #FFFFFF for maximum contrast):

| Foreground | Background | Ratio | Needed | Result | Use |
|---|---|---|---|---|---|
| neutral-900 #191B1F | surface #FBFCFE | 16.80 | 4.5 | pass | Body text on page and cards |
| neutral-600 #515867 | surface #FBFCFE | 6.95 | 4.5 | pass | Muted text on page |
| neutral-600 #515867 | neutral-100 #F3F4F6 | 6.49 | 4.5 | pass | Muted text on muted background |
| neutral-900 #191B1F | neutral-50 #F9FAFB | 16.50 | 4.5 | pass | Text on the side menu |
| on-primary #FFFFFF | primary-500 #2563EB | 5.17 | 4.5 | pass | Primary button label |
| primary-500 #2563EB | surface #FBFCFE | 5.03 | 4.5 | pass | Primary text, links, wordmark |
| primary-700 #1344AE | primary-50 #F0F4FF | 7.74 | 4.5 | pass | Active menu item |
| on-success #FFFFFF | success #15803D | 5.02 | 4.5 | pass | Success badge label |
| on-warning #FFFFFF | warning #B45309 | 5.02 | 4.5 | pass | Warning banner label |
| on-danger #FFFFFF | danger #B91C1C | 6.47 | 4.5 | pass | Danger button / badge label |
| danger #B91C1C | surface #FBFCFE | 6.30 | 4.5 | pass | Error text on page |
| success #15803D | surface #FBFCFE | 4.89 | 4.5 | pass | Success text on page |
| warning #B45309 | surface #FBFCFE | 4.89 | 4.5 | pass | Warning text on page |
| neutral-500 #677183 | surface #FBFCFE | 4.79 | 3 | pass | Input border (UI component, 1.4.11) |
| primary-500 #2563EB | surface #FBFCFE | 5.03 | 3 | pass | Focus ring (1.4.11) |

## 3. Typography
- DES-020 [IMPLEMENTED 2026-12-05 16:23] Font: Inter (variable), bundled with the app, tabular digits; system fonts as fallback. Licence: SIL OFL 1.1
- DES-021 [NEW 2026-11-14 10:40] Type scale (default): 12 / 14 / 16 / 20 / 24 / 32, body line height 1.5

## 4. Reference designs
| Ref | Kind (URL, screenshot, Figma export, none) | Source | Take from it | Do not copy | Rights |
|-----|--------------------------------------------|--------|--------------|-------------|--------|
| DES-030 [NEW 2026-11-14 10:40] | none | none | no reference supplied | n/a | n/a |
| DES-031 [NEW 2026-12-05 15:11] | own mockup | docs/design/ui-preview.html, design C | colours, flat surfaces, quiet side menu | dashboard figures, chart and search box (style only, not scope) | own work |

Rule: for "inspiration only" references, rebuild structure and behaviour with our own branding, copy and images.
Never reproduce another organisation's login or payment pages so that they could pass as the real thing.

## 5. Platform differences
- DES-040 [NEW 2026-11-14 10:40] Web (Admin Panel): left side menu, top bar, content area, dense data tables with filters and pagination, responsive down to tablet and phone widths (listing §7). The storefront is designed separately and UI-first in WB-4.2.1 (every store screen prototyped and frozen before it is wired).
- DES-041 [NEW 2026-11-14 10:40] Mobile (ERP Mobile App): bottom navigation or a menu built from the user's permissions, large touch targets for billing, camera scan button prominent, same module names, colours and statuses as the web (listing §14.1, §14.7).
- Different on purpose? Layout and navigation differ for the phone; tokens, names and statuses are shared.

## 6. Design tokens (the contract)
Builders use these tokens and never hard-code colours, fonts or spacing in components.
- Web: CSS custom properties `--color-primary-500`, `--color-on-primary`, `--font-body`, `--space-1…8`, `--radius-1…3`, mapped into the Tailwind theme (SD-108).
- Flutter: `ColorScheme.fromSeed(seedColor: <primary>)` plus a `ThemeExtension` for any extra tokens, kept in the boilerplate's theme files (`appColors`, `screenUtil`).

## 7. Design notes (from references)
None (no reference was used).

## 8. Open questions
| # | Question | Owner | Resolved? |
|---|----------|-------|-----------|
| 1 | Logo, brand colour and fonts: supply, or approve the palette proposed in WB-1.1.1. | developer | no |
| 2 | Dark mode: when (after which phase)? | developer | yes: WB-1.3.0 (2026-12-05) |
