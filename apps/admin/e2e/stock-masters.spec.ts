import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi, USER } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-050 to UI-054 (WB-1.4.3): the stock masters, wastage, alerts, expiry and valuation, against the production build with the
// mocked API, with the accessibility scan (WCAG 2.2 A/AA) in light and dark.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
const LABEL = 'Masala Mix front label'

async function scan(page: Page, where: string) {
  // Toasts and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, `${where}: ${JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.map((n) => [n.target, n.any[0]?.message]) })))}`).toEqual([])
  expect(await noPageOverflow(page), `${where}: sideways scroll`).toBe(true)
}

async function open(page: Page, path: string) {
  await page.goto(path)
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await expect(page.getByRole('status', { name: /^Loading/ })).toHaveCount(0)
}

test('@WB-1.4.3 journey: record misprinted labels', async ({ page }) => {
  const api = await mockApi(page)
  const menu = page.getByRole('navigation', { name: 'Main' })
  await page.goto('/login')
  await page.getByLabel('Email or mobile number').fill(USER.email)
  await page.getByLabel('Password', { exact: true }).fill(USER.password)
  await page.getByRole('button', { name: 'Sign in' }).click()

  // In-app navigation: the session lives in memory, so a full page load would sign out.
  await menu.getByRole('link', { name: 'Labels' }).click()
  const labels = page.getByRole('table', { name: 'Labels' })
  await expect(labels.getByRole('cell', { name: '1,000' })).toBeVisible()
  await labels.getByRole('link', { name: `Stock of ${LABEL}` }).click()
  await expect(page.getByRole('heading', { level: 1, name: LABEL })).toBeVisible()

  await page.getByRole('button', { name: 'Record wastage' }).click()
  const dialog = page.getByRole('dialog', { name: 'Record wastage' })
  await dialog.getByRole('combobox', { name: 'Reason' }).click()
  await page.getByRole('option', { name: 'Misprint' }).click()
  await dialog.getByLabel('Quantity (pcs)').fill('20')
  await dialog.getByLabel('Note').fill('Colour shifted on the print run')
  await scan(page, 'record wastage')
  await dialog.getByRole('button', { name: 'Save wastage' }).click()
  await expect(page.getByText('Wastage recorded.')).toBeVisible()
  await expect(page.locator('dt:text-is("On hand") + dd')).toHaveText('980 pcs')
  expect(api.calls.filter((call) => call === 'POST /v1/stock/wastage')).toHaveLength(1)

  // The wastage report lists them.
  await menu.getByRole('link', { name: 'Wastage' }).click()
  const row = page.getByRole('table', { name: 'Wastage, newest first' }).getByRole('row', { name: new RegExp(LABEL) })
  await expect(row).toContainText('Misprint')
  await expect(row).toContainText('20 pcs')
  await expect(row).toContainText('Colour shifted on the print run')
  await scan(page, 'wastage')
})

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(() => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 } })
      test(`@WB-1.4.3 accessibility of the stock master screens, ${theme}, ${width}px`, async ({ page }) => {
        test.slow()
        await mockApi(page, { signedIn: true })
        await open(page, '/')
        await expect(page.getByRole('region', { name: 'Low stock' }).getByRole('listitem')).toHaveCount(1)
        await scan(page, 'dashboard')
        for (const [path, name] of [
          ['/raw-materials', 'raw materials'],
          ['/packing-items', 'packing items'],
          ['/labels', 'labels'],
          ['/alerts', 'alerts'],
          ['/stock/wastage', 'wastage'],
          ['/stock/expiry', 'expiry'],
          ['/stock/valuation', 'valuation'],
        ]) {
          await open(page, path)
          await scan(page, name)
        }
        await open(page, '/raw-materials')
        await page.getByRole('button', { name: 'New raw material' }).click()
        await page.getByRole('button', { name: 'Create raw material' }).click()
        await expect(page.getByText('Choose a unit.', { exact: true }).last()).toBeVisible()
        await scan(page, 'raw material form with errors')
        await page.keyboard.press('Escape')
        await page.getByRole('button', { name: 'Stock in Turmeric powder' }).click()
        await expect(page.getByRole('dialog', { name: 'Stock in' }).getByLabel('Unit cost (₹)')).toHaveValue('220')
        await scan(page, 'stock in')
        await page.keyboard.press('Escape')
        await page.getByRole('button', { name: 'Price history of Turmeric powder' }).click()
        await expect(page.getByRole('dialog', { name: 'Price history' }).getByText(/No prices yet/)).toBeVisible()
        await scan(page, 'price history')
        await open(page, '/labels')
        await page.getByRole('button', { name: 'New label' }).click()
        await expect(page.getByRole('dialog', { name: 'New label' })).toBeVisible()
        await scan(page, 'label form')
      })
    })
  }
}
