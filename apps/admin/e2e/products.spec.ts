import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-044, UI-045, UI-059, UI-064 (WB-1.4.1): products, their compliance section, images and the apply-to-selected picker, against
// the production build with the mocked API, with the accessibility scan (WCAG 2.2 A/AA) in light and dark.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
const PIXEL_PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64')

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

const FOOD: [string, string][] = [
  ['Ingredients', 'Coriander, cumin, turmeric'],
  ['Nutrition per 100 g or 100 ml', 'Energy 310 kcal per 100 g'],
  ['Allergens', 'None'],
  ['Storage and usage instructions', 'Keep dry and cool'],
  ['Manufacturer or packer name and address', 'Sunrise Foods, 12 Mill Road, Ahmedabad'],
  ['Generic name', 'Spice blend'],
  ['Net quantity', '300 g'],
  ['Consumer care contact', 'care@example.test'],
]

test('@WB-1.4.1 journey: create a Food product', async ({ page }) => {
  const api = await mockApi(page, { signedIn: true })

  // The company default tax first, so the product can follow it.
  await open(page, '/settings/tax')
  await choose(page, 'Default rate', 'GST 12%')
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  await expect(page.getByText('Tax defaults saved.')).toBeVisible()

  const menu = page.getByRole('navigation', { name: 'Main' })
  await menu.getByRole('link', { name: 'Products' }).click()
  await expect(page).toHaveURL(/\/products$/)
  await expect(page.getByRole('table', { name: 'Products' }).getByRole('link', { name: 'Masala Mix 200 g', exact: true })).toBeVisible()
  await page.getByRole('link', { name: 'New product' }).click()
  await expect(page).toHaveURL(/\/products\/new$/)

  await page.getByLabel('Name', { exact: true }).fill('Masala Mix 300 g')
  await page.getByLabel('SKU').fill('MM-300')
  await choose(page, 'Category', 'Food > Spice mixes')
  await choose(page, 'Unit', 'pcs (Pieces)')
  // The Food category brings the FSSAI and Legal Metrology fields, which are required.
  await expect(page.getByText('Food safety (FSSAI)')).toBeVisible()
  await expect(page.getByText('Legal Metrology', { exact: true })).toBeVisible()
  await expect(page.getByLabel('Ingredients')).toHaveAttribute('aria-required', 'true')
  await expect(page.getByLabel('Country of origin (imports)')).not.toHaveAttribute('aria-required', 'true')

  // The selling price above the MRP and a 3-digit HSN code are refused, and nothing is sent.
  await page.getByLabel('MRP').fill('100')
  await page.getByLabel('Selling price').fill('105')
  await page.getByLabel('HSN code').fill('123')
  await page.getByRole('button', { name: 'Create product' }).click()
  await expect(page.getByText('Selling price cannot be above MRP.')).toBeVisible()
  await expect(page.getByText('The HSN code must have 4 to 8 digits.')).toBeVisible()
  await expect(page.getByText('Enter ingredients.')).toBeVisible()
  expect(api.calls).not.toContain('POST /v1/products')

  await page.getByLabel('Selling price').fill('95')
  await page.getByLabel('HSN code').fill('2106')
  await choose(page, 'Vegetarian or non-vegetarian', 'Vegetarian')
  for (const [label, value] of FOOD) await page.getByLabel(label).fill(value)
  // The tax follows the company default.
  await expect(page.getByRole('switch', { name: 'Use company default' })).toBeChecked()
  await expect(page.getByLabel('IGST (%)')).toHaveValue('12')

  // One image; it is shown as the main image once stored.
  await page.getByLabel('Add images').setInputFiles({ name: 'masala.png', mimeType: 'image/png', buffer: PIXEL_PNG })
  await expect(page.getByRole('img', { name: 'View 1 of the product' })).toBeVisible()
  await expect(page.getByText('Main image')).toBeVisible()
  await page.getByRole('button', { name: 'Create product' }).click()

  await expect(page).toHaveURL(/\/products$/)
  const row = page.getByRole('table', { name: 'Products' }).getByRole('row', { name: /Masala Mix 300 g/ })
  await expect(row).toContainText('MM-300')
  await expect(row.getByRole('img')).toHaveCount(0) // the thumbnail is decorative
  await expect(row.locator('img')).toBeVisible()
  expect(api.calls.filter((call) => call === 'POST /v1/products')).toHaveLength(1)
  expect(api.calls.filter((call) => call.startsWith('PUT /v1/products/') && call.endsWith('/images'))).toHaveLength(1)
  await expect(page.getByRole('alertdialog')).toHaveCount(0)

  // The saved product opens with its values.
  await row.getByRole('link', { name: 'Masala Mix 300 g', exact: true }).click()
  await expect(page.getByLabel('Name', { exact: true })).toHaveValue('Masala Mix 300 g')
  await expect(page.getByLabel('Ingredients')).toHaveValue('Coriander, cumin, turmeric')
  await expect(page.getByRole('img', { name: 'View 1 of the product' })).toBeVisible()
})

test('@WB-1.4.1 apply the default tax to selected products', async ({ page }) => {
  const api = await mockApi(page, { signedIn: true })
  await open(page, '/settings/tax')
  await choose(page, 'Default rate', 'GST 12%')
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  await expect(page.getByText('Tax defaults saved.')).toBeVisible()
  await page.getByRole('button', { name: 'Apply default to products…' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('checkbox', { name: /^Festive hamper/ }).click()
  await dialog.getByRole('button', { name: 'Continue' }).click()
  await expect(dialog.getByText('Apply the default to 1 product?')).toBeVisible()
  await dialog.getByRole('button', { name: 'Apply to 1 product' }).click()
  await expect(page.getByText('1 product updated')).toBeVisible()
  await expect(dialog).toHaveCount(0)
  expect(api.calls.filter((call) => call === 'POST /v1/company/tax-defaults/apply-to-products')).toHaveLength(1)
})

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(`@WB-1.4.1 accessibility: ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 } })

      test('products, product form and apply dialog', async ({ page }) => {
        await mockApi(page, { signedIn: true })
        await open(page, '/products')
        await scan(page, 'products')
        await open(page, '/products/new')
        await choose(page, 'Category', 'Food > Spice mixes')
        await page.getByRole('button', { name: 'Create product' }).click()
        await expect(page.getByText('Enter the name.')).toBeVisible()
        await scan(page, 'product form with errors')
        await open(page, '/products/0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f5001')
        await scan(page, 'product with an image')
        await open(page, '/settings/tax')
        await choose(page, 'Default rate', 'GST 18%')
        await page.getByRole('button', { name: 'Save tax defaults' }).click()
        await expect(page.getByText('Tax defaults saved.')).toBeVisible()
        await page.getByRole('button', { name: 'Apply default to products…' }).click()
        await expect(page.getByRole('dialog').getByRole('checkbox').first()).toBeVisible()
        await scan(page, 'apply default dialog')
      })
    })
  }
}
