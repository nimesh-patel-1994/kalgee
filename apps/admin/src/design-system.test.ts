// @vitest-environment node
import { execFileSync } from 'node:child_process'
import { ESLint } from 'eslint'
import { beforeAll, describe, expect, it } from 'vitest'

const eslint = new ESLint({ cwd: process.cwd() })
const lint = async (code: string, filePath: string) => {
  const [result] = await eslint.lintText(code, { filePath })
  return result.messages.filter((m) => m.ruleId === 'no-restricted-syntax')
}

describe('lint rules (UI-T-002, UI-002)', () => {
  // The first lint loads the config and every plugin (several seconds under load): that is setup, not the test.
  beforeAll(() => lint('export const W = () => <div />\n', 'src/features/x/W.tsx'), 60_000)

  it('rejects hex colour and px literals in a component className', async () => {
    const hex = await lint('export const A = () => <div className="bg-[#ff0000] p-2" />\n', 'src/features/x/A.tsx')
    const px = await lint('export const B = () => <div className="w-[13px]" />\n', 'src/features/x/B.tsx')
    expect(hex.length).toBeGreaterThan(0)
    expect(px.length).toBeGreaterThan(0)
  })

  it('catches bare and unterminated hex colours, allows token classes (UI-001)', async () => {
    for (const c of ['text-#ff0000', 'bg-[#fff', 'bg-[#ff0000]', 'border-#abc']) {
      expect((await lint(`export const E = () => <div className="${c}" />\n`, 'src/features/x/E.tsx')).length, c).toBeGreaterThan(0)
    }
    for (const c of ['bg-primary-500', 'text-neutral-600', 'bg-[var(--color-primary-500)]']) {
      expect(await lint(`export const F = () => <div className="${c}" />\n`, 'src/features/x/F.tsx'), c).toEqual([])
    }
  })

  it('accepts token classes', async () => {
    expect(await lint('export const C = () => <div className="bg-primary p-4 text-muted-foreground" />\n', 'src/features/x/C.tsx')).toEqual([])
  })

  it('forbids fetch outside src/api and allows it inside', async () => {
    expect((await lint("export const f = () => fetch('/v1/me')\n", 'src/features/x/f.ts')).length).toBeGreaterThan(0)
    expect(await lint("export const f = () => fetch('/v1/me')\n", 'src/api/f.ts')).toEqual([])
  })

  it('forbids dangerouslySetInnerHTML', async () => {
    expect((await lint('export const D = ({ h }: { h: string }) => <div dangerouslySetInnerHTML={{ __html: h }} />\n', 'src/features/x/D.tsx')).length).toBeGreaterThan(0)
  })
})

describe('design token contrast (REQ-NFR-004 #1)', () => {
  it('UI-T-061: meets WCAG AA for every required pair in the light and the dark theme', () => {
    const out = execFileSync(process.execPath, ['scripts/check-tokens.mjs'], { cwd: process.cwd(), encoding: 'utf8' })
    expect(out).toContain('in the light and dark themes, all meet WCAG 2.2 AA')
  })
})
