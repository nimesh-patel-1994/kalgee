import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-043 (WB-1.3.4): every MS-1.3 screen, with its main dialog, scanned with axe (WCAG 2.2 A/AA) in light and dark on a
// phone and a desktop width: no serious or critical finding (none of any impact is accepted) and no sideways page scroll.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function scan(page: Page, where: string) {
  // Toasts, sheets and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect.soft(results.violations.map((v) => `${where}: ${v.id} (${v.impact}) ${v.nodes.map((n) => n.target).join(' ')}`)).toEqual([])
  expect.soft(await noPageOverflow(page), `${where}: sideways scroll`).toBe(true)
}

async function open(page: Page, path: string) {
  await page.goto(path)
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await expect(page.getByRole('status', { name: /^Loading/ })).toHaveCount(0)
}

/** Scans the dialog or sheet that `button` opens, then closes it with Esc. */
async function dialog(page: Page, button: string, where: string) {
  await page.getByRole('button', { name: button, exact: true }).click()
  await expect(page.getByRole('dialog').or(page.getByRole('alertdialog'))).toBeVisible()
  await scan(page, where)
  await page.keyboard.press('Escape')
  await expect(page.getByRole('dialog').or(page.getByRole('alertdialog'))).toHaveCount(0)
}

async function chooseRate(page: Page, name: string) {
  await page.getByRole('combobox', { name: 'Default rate' }).click()
  await page.getByRole('option', { name, exact: true }).click()
}

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(`@WB-1.3.4 UI-043 MS-1.3 screens: ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 } })

      test('company settings, Master Configuration and subscription', async ({ page }) => {
        test.slow()
        await mockApi(page, { signedIn: true, companyInvoice: true })
        for (const tab of ['profile', 'bank', 'invoices', 'alerts', 'stock-rules', 'session']) {
          await open(page, `/settings/company?tab=${tab}`)
          await scan(page, `company settings, ${tab}`)
        }
        await open(page, '/settings/master-configuration')
        await scan(page, 'master configuration')
        await dialog(page, 'Configure WhatsApp', 'WhatsApp sheet')
        await dialog(page, 'Configure Monthly CA pack', 'CA pack sheet')
        await open(page, '/settings/subscription')
        await expect(page.getByText('Staff 3 of 5')).toBeVisible()
        await expect(page.getByRole('table', { name: 'Your invoices' })).toBeVisible()
        await scan(page, 'subscription')
      })

      test('categories, brands, units and suppliers', async ({ page }) => {
        test.slow()
        await mockApi(page, { signedIn: true, mayExport: true })
        await open(page, '/masters/categories')
        await scan(page, 'categories')
        await dialog(page, 'New category', 'category dialog')
        await open(page, '/masters/brands')
        await scan(page, 'brands')
        await dialog(page, 'New brand', 'brand dialog')
        await open(page, '/masters/units')
        await scan(page, 'units')
        await dialog(page, 'New unit', 'unit dialog')
        await open(page, '/masters/suppliers')
        await scan(page, 'suppliers')
        await open(page, '/masters/suppliers/new')
        await scan(page, 'new supplier')
        await page.getByRole('button', { name: 'Create supplier' }).click()
        await expect(page.getByText('Choose the state.')).toBeVisible()
        await scan(page, 'supplier form with errors')
        await open(page, '/masters/suppliers')
        await page.getByRole('link', { name: 'Banyan Packaging Works', exact: true }).click()
        await expect(page.getByLabel('GSTIN')).toBeVisible()
        await scan(page, 'supplier edit form')
      })

      test('global categories', async ({ page }) => {
        await mockApi(page, { signedIn: true, role: 'super_admin' })
        await open(page, '/platform/categories')
        await expect(page.getByRole('table', { name: 'Category list' })).toBeVisible()
        await scan(page, 'global categories')
        await dialog(page, 'New category', 'global category dialog')
      })

      test('tax settings, rate history and import wizard', async ({ page }) => {
        test.slow()
        await mockApi(page, { signedIn: true })
        await open(page, '/settings/tax')
        await scan(page, 'tax settings, not set')
        await chooseRate(page, 'GST 12%')
        await page.getByRole('button', { name: 'Save tax defaults' }).click()
        await expect(page.getByText('Tax defaults not set.')).toHaveCount(0)
        await chooseRate(page, 'GST 18%')
        await page.getByRole('button', { name: 'Save tax defaults' }).click()
        await expect(page.getByRole('alertdialog')).toBeVisible()
        await scan(page, 'default change dialog')
        await page.getByRole('alertdialog').getByRole('button', { name: 'Change rate' }).click()
        await expect(page.getByText('Products that followed it: 0.')).toBeVisible()
        await scan(page, 'tax settings, changed')
        await page.getByRole('tab', { name: 'Rate history' }).click()
        await expect(page.getByRole('table', { name: 'Tax rate changes' }).getByRole('row')).toHaveCount(3)
        await scan(page, 'rate history')
        await open(page, '/imports/new?entity=units')
        await scan(page, 'import, template and upload')
        await page.getByLabel('File', { exact: true }).setInputFiles({ name: 'units.csv', mimeType: 'text/csv', buffer: Buffer.from('code,name,decimals\r\ncrate,Crate,0\r\n') })
        await page.getByRole('button', { name: 'Upload and check' }).click()
        await expect(page.getByRole('table', { name: 'Rows of the file' })).toBeVisible()
        await scan(page, 'import preview')
        await dialog(page, 'Fix row 3', 'fix row dialog')
        await page.getByRole('button', { name: 'Confirm import' }).click()
        await scan(page, 'import confirmation')
        await page.getByRole('alertdialog').getByRole('button', { name: 'Import' }).click()
        await expect(page.getByText('Import completed.')).toBeVisible({ timeout: 10_000 })
        await scan(page, 'import result')
      })
    })
  }
}
