// Design-token contrast check (SD-108 / REQ-NFR-004 #1; stands in for the unavailable "Hallmark lint").
// Reads the role tokens of the `:root` (light) and `[data-theme="dark"]` blocks in src/index.css and fails when a required pair misses
// WCAG 2.2 AA in either theme (UI-060, UI-T-061).
// Usage: node scripts/check-tokens.mjs [--table]   (--table prints a Markdown table)
import { readFileSync } from 'node:fs'

const css = readFileSync(new URL('../src/index.css', import.meta.url), 'utf8')

/** The custom properties of every top-level block with this selector. */
function rolesOf(selector) {
  const blocks = [...css.matchAll(new RegExp(`^${selector.replace(/[.[\]]/g, '\\$&')}\\s*\\{([^}]*)\\}`, 'gm'))]
  return Object.fromEntries(blocks.flatMap((block) => [...block[1].matchAll(/--([a-z0-9-]+):\s*([^;]+);/g)].map((m) => [m[1], m[2].trim()])))
}
const themes = { light: rolesOf(':root'), dark: rolesOf('[data-theme="dark"]') }

/** A role's hex value, following `var(--other)`. */
function resolve(theme, name) {
  const value = themes[theme][name]
  const reference = /^var\(--([a-z0-9-]+)\)$/.exec(value ?? '')
  if (reference) return resolve(theme, reference[1])
  if (!/^#[0-9A-Fa-f]{6}$/.test(value ?? '')) throw new Error(`No colour for --${name} in the ${theme} theme`)
  return value.toUpperCase()
}

const channel = (v) => {
  const c = v / 255
  return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
}
const luminance = (hex) => {
  const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16))
  return 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b)
}
const contrast = (a, b) => {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (hi + 0.05) / (lo + 0.05)
}

// [foreground, background, minimum ratio, use]. 4.5 = normal text, 3 = borders of controls and focus rings (WCAG 1.4.3, 1.4.11).
const pairs = [
  ['foreground', 'background', 4.5, 'Body text on the page'],
  ['card-foreground', 'card', 4.5, 'Text on cards'],
  ['popover-foreground', 'popover', 4.5, 'Text in menus and dialogs'],
  ['foreground', 'muted', 4.5, 'Text on muted surfaces'],
  ['secondary-foreground', 'secondary', 4.5, 'Secondary button and badge'],
  ['muted-foreground', 'background', 4.5, 'Muted text on the page'],
  ['muted-foreground', 'card', 4.5, 'Muted text on cards and dialogs'],
  ['muted-foreground', 'muted', 4.5, 'Table headings'],
  ['primary-foreground', 'primary', 4.5, 'Primary button label'],
  ['primary', 'background', 4.5, 'Links and wordmark'],
  ['primary', 'card', 4.5, 'Links on cards'],
  ['accent-foreground', 'accent', 4.5, 'Notices and highlighted choices'],
  ['sidebar-foreground', 'sidebar', 4.5, 'Side menu'],
  ['sidebar-muted-foreground', 'sidebar', 4.5, 'Side menu group headings'],
  ['sidebar-accent-foreground', 'sidebar-accent', 4.5, 'Active menu item'],
  ['success', 'background', 4.5, 'Success text'],
  ['success', 'success-muted', 4.5, 'Success text on its background'],
  ['warning', 'background', 4.5, 'Warning text'],
  ['warning', 'warning-muted', 4.5, 'Warning banners'],
  ['foreground', 'warning-muted', 4.5, 'Maintenance announcement'],
  ['danger', 'background', 4.5, 'Error text and required mark on the page'],
  ['danger', 'card', 4.5, 'Error text and required mark in dialogs'],
  ['danger', 'danger-muted', 4.5, 'Error box and destructive button'],
  ['foreground', 'danger-muted', 4.5, 'Typed text in a highlighted field'],
  ['muted-foreground', 'danger-muted', 4.5, 'Placeholder in a highlighted field'],
  ['input', 'background', 3, 'Control border (1.4.11)'],
  ['input', 'card', 3, 'Control border in dialogs (1.4.11)'],
  ['danger', 'background', 3, 'Highlighted control border'],
  ['ring', 'background', 3, 'Focus ring'],
  ['ring', 'sidebar', 3, 'Focus ring in the side menu'],
]

const rows = Object.keys(themes).flatMap((theme) =>
  pairs.map(([fg, bg, min, use]) => {
    const a = resolve(theme, fg)
    const b = resolve(theme, bg)
    const ratio = contrast(a, b)
    return { theme, fg, bg, a, b, min, use, ratio, ok: ratio >= min }
  }),
)

if (process.argv.includes('--table')) {
  console.log('| Theme | Foreground | Background | Ratio | Needed | Result | Use |\n|---|---|---|---|---|---|---|')
  for (const r of rows) console.log(`| ${r.theme} | ${r.fg} ${r.a} | ${r.bg} ${r.b} | ${r.ratio.toFixed(2)} | ${r.min} | ${r.ok ? 'pass' : 'FAIL'} | ${r.use} |`)
}
const failed = rows.filter((r) => !r.ok)
for (const r of failed) console.error(`FAIL ${r.theme}: ${r.fg} on ${r.bg}: ${r.ratio.toFixed(2)} < ${r.min} (${r.use})`)
if (failed.length) process.exit(1)
console.log(`Token contrast: ${pairs.length} pairs checked in the ${Object.keys(themes).join(' and ')} themes, all meet WCAG 2.2 AA.`)
