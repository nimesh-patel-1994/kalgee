import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-036, UI-037, UI-039, UI-040 (WB-1.3.2): categories, brands, suppliers and tax settings, against the production
// build with the mocked API, with the accessibility scan (WCAG 2.2 A/AA) in light and dark.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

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

async function choose(page: Page, combobox: string, option: string | RegExp) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: typeof option === 'string' }).click()
}

test('@WB-1.3.2 journey: tax settings, categories, brands and suppliers', async ({ page }) => {
  const api = await mockApi(page, { signedIn: true })

  // The link of Master Configuration opens the tax settings; 12% splits into 6 / 6 / 12 and is still there when reopened.
  await open(page, '/settings/master-configuration')
  await page.getByRole('main').getByRole('link', { name: 'Tax settings' }).click()
  await expect(page).toHaveURL(/\/settings\/tax$/)
  await expect(page.getByText('Tax defaults not set.')).toBeVisible()
  await choose(page, 'Default rate', 'GST 12%')
  await expect(page.getByLabel('CGST (%)')).toHaveValue('6')
  await expect(page.getByLabel('SGST (%)')).toHaveValue('6')
  await expect(page.getByLabel('IGST (%)')).toHaveValue('12')
  await page.getByRole('switch', { name: 'Prices include tax' }).click()
  await expect(page.getByText('Price 112 incl. tax → taxable 100.00 + CGST 6.00 + SGST 6.00')).toBeVisible()
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  await expect(page.getByText('Tax defaults saved.')).toBeVisible()
  const menu = page.getByRole('navigation', { name: 'Main' })
  await menu.getByRole('link', { name: 'Dashboard' }).click()
  await menu.getByRole('link', { name: 'Tax', exact: true }).click()
  await expect(page.getByRole('combobox', { name: 'Default rate' })).toHaveText('GST 12%')
  await expect(page.getByRole('switch', { name: 'Prices include tax' })).toBeChecked()
  await page.getByLabel('Search HSN codes').fill('turmeric')
  await expect(page.getByRole('table', { name: 'HSN codes' }).getByRole('row')).toHaveCount(2)

  // A sub-category under a global category takes its profile.
  await menu.getByRole('link', { name: 'Categories', exact: true }).click()
  const categories = page.getByRole('table', { name: 'Categories' })
  await expect(categories.getByRole('row', { name: /^Food Global/ }).getByRole('button')).toHaveCount(0)
  await page.getByRole('button', { name: 'New category' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Name').fill('Pickles')
  await choose(page, 'Parent category', 'Food (global)')
  await expect(dialog.getByLabel('Compliance profile')).toHaveValue('Food')
  await dialog.getByRole('button', { name: 'Create category' }).click()
  await expect(categories.getByRole('row', { name: /^Pickles/ })).toBeVisible()

  await menu.getByRole('link', { name: 'Brands' }).click()
  await page.getByRole('button', { name: 'New brand' }).click()
  await dialog.getByLabel('Name').fill('Morning Harvest')
  await dialog.getByRole('button', { name: 'Create brand' }).click()
  await expect(dialog.getByText('Another brand already has this name.')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('button', { name: 'New brand' })).toBeFocused()
  await page.getByRole('button', { name: 'Delete River Stone Kitchens' }).click()
  await page.getByRole('button', { name: 'Delete brand' }).click()
  await expect(page.getByRole('table', { name: 'Brands' }).getByText('River Stone Kitchens')).toHaveCount(0)

  // A GSTIN fills and locks the state; unsaved changes ask before leaving.
  await menu.getByRole('link', { name: 'Suppliers' }).click()
  await page.getByRole('link', { name: 'Add supplier' }).click()
  await page.getByLabel('Name', { exact: true }).fill('Cedar Traders')
  await page.getByLabel('GSTIN').fill('24AAAAA0000A1Z8')
  const state = page.getByRole('combobox', { name: 'State' })
  await expect(state).toHaveText('Gujarat')
  await expect(state).toBeDisabled()
  await menu.getByRole('link', { name: 'Brands' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Keep editing' }).click()
  await page.getByRole('button', { name: 'Create supplier' }).click()
  await expect(page).toHaveURL(/\/masters\/suppliers$/)
  await expect(page.getByRole('link', { name: 'Cedar Traders', exact: true })).toBeVisible()
  await expect(page.getByRole('alertdialog')).toHaveCount(0)

  expect(api.calls.filter((call) => call === 'PUT /v1/company/tax-defaults')).toHaveLength(1)
  expect(api.calls.filter((call) => call === 'POST /v1/suppliers')).toHaveLength(1)
})

test('@WB-1.3.2 the platform owner, not acting as a company, gets the 403 page', async ({ page }) => {
  await mockApi(page, { signedIn: true, role: 'super_admin' })
  for (const path of ['/settings/tax', '/masters/categories', '/masters/brands', '/masters/suppliers', '/masters/suppliers/new']) {
    await open(page, path)
    await expect(page.getByRole('heading', { name: 'No access' })).toBeVisible()
  }
})

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(`@WB-1.3.2 accessibility: ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 } })

      test('categories and brands', async ({ page }) => {
        await mockApi(page, { signedIn: true })
        await open(page, '/masters/categories')
        await scan(page, 'categories')
        await page.getByRole('button', { name: 'New category' }).click()
        await page.getByRole('dialog').getByRole('button', { name: 'Create category' }).click()
        await expect(page.getByText('Enter a name.')).toBeVisible()
        await scan(page, 'category dialog with errors')
        await choose(page, 'Parent category', 'Food (global)')
        await scan(page, 'category dialog, inherited profile')
        await open(page, '/masters/brands')
        await scan(page, 'brands')
        await page.getByRole('button', { name: 'Delete Morning Harvest' }).click()
        await scan(page, 'delete confirmation')
      })

      test('suppliers and tax settings', async ({ page }) => {
        await mockApi(page, { signedIn: true })
        await open(page, '/masters/suppliers')
        await scan(page, 'suppliers')
        await open(page, '/masters/suppliers/new')
        await page.getByRole('button', { name: 'Create supplier' }).click()
        await expect(page.getByText('Choose the state.')).toBeVisible()
        await scan(page, 'supplier form with errors')
        await open(page, '/settings/tax')
        await scan(page, 'tax settings, not set')
        await choose(page, 'Default rate', 'GST 18%')
        await expect(page.getByText(/^Price 100 plus tax/)).toBeVisible()
        await scan(page, 'tax settings with a rate')
      })
    })
  }
}
