import AxeBuilder from '@axe-core/playwright'
import { expect, test } from '@playwright/test'

// UI-001 / REQ-NFR-004: accessibility scan (WCAG 2.2 A/AA) of every shell state added in WB-1.1.1.
const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

for (const width of [375, 768, 1280]) {
  test(`axe: dashboard has no violations at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    await page.goto('/')
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    const results = await new AxeBuilder({ page }).withTags(tags).analyze()
    expect(results.violations, JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.length })))).toEqual([])
  })
}

test('axe: mobile menu sheet has no violations', async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 800 })
  await page.goto('/')
  await page.getByRole('button', { name: 'Open menu' }).click()
  await expect(page.getByRole('dialog')).toBeVisible()
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.length })))).toEqual([])
})

test('axe: 404 page has no violations', async ({ page }) => {
  await page.goto('/does-not-exist')
  await expect(page.getByRole('heading', { name: 'Page not found' })).toBeVisible()
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.length })))).toEqual([])
})
