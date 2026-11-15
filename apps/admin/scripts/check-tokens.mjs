// Design-token contrast check (SD-108 / REQ-NFR-004 #1; stands in for the unavailable "Hallmark lint").
// Reads the --color-* tokens in src/index.css and fails when a required pair misses WCAG 2.2 AA.
// Usage: node scripts/check-tokens.mjs [--table]   (--table prints the Markdown table for docs/design-brief.md)
import { readFileSync } from 'node:fs'

const css = readFileSync(new URL('../src/index.css', import.meta.url), 'utf8')
const tokens = Object.fromEntries([...css.matchAll(/--color-([a-z0-9-]+):\s*(#[0-9A-Fa-f]{6})\s*;/g)].map((m) => [m[1], m[2].toUpperCase()]))
const white = '#FBFCFE'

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

const resolve = (name) => (name === 'white' ? white : tokens[name])
// [foreground, background, minimum ratio, use]. 4.5 = normal text, 3 = large text, icons, borders of controls and focus rings (WCAG 1.4.3, 1.4.11).
const pairs = [
  ['neutral-900', 'white', 4.5, 'Body text on page and cards'],
  ['neutral-600', 'white', 4.5, 'Muted text on page'],
  ['neutral-600', 'neutral-100', 4.5, 'Muted text on muted background'],
  ['neutral-900', 'neutral-50', 4.5, 'Text on the side menu'],
  ['on-primary', 'primary-500', 4.5, 'Primary button label'],
  ['primary-500', 'white', 4.5, 'Primary text, links, wordmark'],
  ['primary-700', 'primary-50', 4.5, 'Active menu item'],
  ['on-success', 'success', 4.5, 'Success badge label'],
  ['on-warning', 'warning', 4.5, 'Warning banner label'],
  ['on-danger', 'danger', 4.5, 'Danger button / badge label'],
  ['danger', 'white', 4.5, 'Error text on page'],
  ['success', 'white', 4.5, 'Success text on page'],
  ['warning', 'white', 4.5, 'Warning text on page'],
  ['neutral-500', 'white', 3, 'Input border (UI component, 1.4.11)'],
  ['primary-500', 'white', 3, 'Focus ring (1.4.11)'],
]

const rows = pairs.map(([fg, bg, min, use]) => {
  const a = resolve(fg)
  const b = resolve(bg)
  if (!a || !b) throw new Error(`Unknown token in pair ${fg} / ${bg}`)
  const ratio = contrast(a, b)
  return { fg, bg, a, b, min, use, ratio, ok: ratio >= min }
})

if (process.argv.includes('--table')) {
  console.log('| Foreground | Background | Ratio | Needed | Result | Use |\n|---|---|---|---|---|---|')
  for (const r of rows) console.log(`| ${r.fg} ${r.a} | ${r.bg} ${r.b} | ${r.ratio.toFixed(2)} | ${r.min} | ${r.ok ? 'pass' : 'FAIL'} | ${r.use} |`)
}
const failed = rows.filter((r) => !r.ok)
for (const r of failed) console.error(`FAIL ${r.fg} on ${r.bg}: ${r.ratio.toFixed(2)} < ${r.min} (${r.use})`)
if (failed.length) process.exit(1)
console.log(`Token contrast: ${rows.length} pairs checked, all meet WCAG 2.2 AA.`)
