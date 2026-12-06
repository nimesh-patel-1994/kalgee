import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-041, UI-042, UI-058 (WB-1.3.3): the default change dialog and the rate history, the import wizard and the export
// menu, against the production build with the mocked API, with the accessibility scan (WCAG 2.2 A/AA) in light and dark.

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

async function chooseRate(page: Page, name: string) {
  await page.getByRole('combobox', { name: 'Default rate' }).click()
  await page.getByRole('option', { name, exact: true }).click()
}

async function saveFirstRate(page: Page) {
  await open(page, '/settings/tax')
  await chooseRate(page, 'GST 12%')
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  await expect(page.getByText('Tax defaults not set.')).toHaveCount(0)
}

const csv = { name: 'units.csv', mimeType: 'text/csv', buffer: Buffer.from('code,name,decimals\r\ncrate,Crate,0\r\n') }

async function upload(page: Page) {
  await page.getByLabel('File', { exact: true }).setInputFiles(csv)
  await page.getByRole('button', { name: 'Upload and check' }).click()
  await expect(page.getByRole('table', { name: 'Rows of the file' })).toBeVisible()
}

test('@WB-1.3.3 journey: a changed default rate is confirmed and listed in the history', async ({ page }) => {
  const api = await mockApi(page, { signedIn: true })
  await saveFirstRate(page)
  await chooseRate(page, 'GST 18%')
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  const dialog = page.getByRole('alertdialog')
  await expect(dialog).toContainText('Old rate: 12% (CGST 6 + SGST 6)')
  await expect(dialog).toContainText('New rate: 18% (CGST 9 + SGST 9)')
  await page.keyboard.press('Escape')
  await expect(page.getByRole('button', { name: 'Save tax defaults' })).toBeFocused()
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  await dialog.getByRole('button', { name: 'Change rate' }).click()
  await expect(page.getByText('Products that followed it: 0.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Save tax defaults' })).toBeFocused()
  await page.getByRole('tab', { name: 'Rate history' }).click()
  await expect(page).toHaveURL(/tab=history/)
  const rows = page.getByRole('table', { name: 'Tax rate changes' }).getByRole('row')
  await expect(rows).toHaveCount(3)
  await expect(rows.nth(1)).toContainText('18% (CGST 9 + SGST 9)')
  await expect(rows.nth(2)).toContainText('Not set')
  expect(api.calls.filter((call) => call === 'PUT /v1/company/tax-defaults')).toHaveLength(2)
})

test('@WB-1.3.3 journey: import with one invalid row, fixed, and a double confirm imports once', async ({ page }) => {
  const api = await mockApi(page, { signedIn: true })
  await open(page, '/masters/units')
  await page.getByRole('main').getByRole('link', { name: 'Import' }).click()
  const template = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Download Excel (.xlsx) template' }).click()
  expect((await template).suggestedFilename()).toBe('units-template.xlsx')
  await upload(page)
  await expect(page.getByText('3 rows: 2 valid, 1 invalid')).toBeVisible()
  await expect(page.getByRole('row', { name: /crate/ })).toContainText('convertsTo: No unit has this code.')

  await page.getByRole('button', { name: 'Confirm import' }).click()
  await expect(page.getByRole('alertdialog')).toContainText('Import 2 valid rows; 1 invalid row is skipped.')
  await page.getByRole('alertdialog').getByRole('button', { name: 'Cancel' }).click()

  await page.getByRole('button', { name: 'Fix row 3' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('convertsTo').fill('pcs')
  await dialog.getByRole('button', { name: 'Save row' }).click()
  await expect(page.getByText('3 rows: 3 valid, 0 invalid')).toBeVisible()
  await page.getByRole('button', { name: 'Re-validate' }).click()
  await expect(page.getByText('3 rows: 3 valid, 0 invalid')).toBeVisible()

  await page.getByRole('button', { name: 'Confirm import' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Import' }).dblclick()
  await expect(page.getByText('Import completed.')).toBeVisible({ timeout: 10_000 })
  await expect(page.getByRole('button', { name: 'Confirm import' })).toBeDisabled()
  expect(api.calls.filter((call) => call.endsWith('/confirm'))).toHaveLength(1)
  await page.getByRole('link', { name: 'Back to units' }).click()
  await expect(page).toHaveURL(/\/masters\/units$/)
})

test('@WB-1.3.3 export: hidden without the permission; with it the file downloads with the search', async ({ page }) => {
  await mockApi(page, { signedIn: true })
  await open(page, '/masters/suppliers')
  await expect(page.getByRole('main').getByRole('link', { name: 'Import' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Export' })).toHaveCount(0)

  const other = await page.context().newPage()
  await mockApi(other, { signedIn: true, mayExport: true })
  await open(other, '/masters/suppliers')
  await other.getByLabel('Search').fill('banyan')
  await expect(other.getByRole('table', { name: 'Suppliers' }).getByRole('row')).toHaveCount(2)
  await other.getByRole('button', { name: 'Export' }).click()
  const asked = other.waitForRequest((request) => request.url().includes('/v1/exports/suppliers'))
  const download = other.waitForEvent('download')
  await other.getByRole('menuitem', { name: 'CSV' }).click()
  expect((await download).suggestedFilename()).toBe('suppliers-20261206.csv')
  expect(new URL((await asked).url()).searchParams.get('q')).toBe('banyan')
})

for (const theme of ['light', 'dark'] as const) {
  for (const width of [390, 1280]) {
    test.describe(`@WB-1.3.3 accessibility: ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 } })

      test('default change dialog and rate history', async ({ page }) => {
        await mockApi(page, { signedIn: true })
        await open(page, '/settings/tax?tab=history')
        await expect(page.getByText('No rate changes in the last 12 months.')).toBeVisible()
        await scan(page, 'rate history, empty')
        await saveFirstRate(page)
        await chooseRate(page, 'GST 18%')
        await page.getByRole('button', { name: 'Save tax defaults' }).click()
        await expect(page.getByRole('alertdialog')).toBeVisible()
        await scan(page, 'default change dialog')
        await page.getByRole('alertdialog').getByRole('button', { name: 'Change rate' }).click()
        await expect(page.getByText('Products that followed it: 0.')).toBeVisible()
        await scan(page, 'after the change')
        await page.getByRole('tab', { name: 'Rate history' }).click()
        await expect(page.getByRole('table', { name: 'Tax rate changes' })).toBeVisible()
        await scan(page, 'rate history')
      })

      test('import wizard and export menu', async ({ page }) => {
        await mockApi(page, { signedIn: true, mayExport: true })
        await open(page, '/masters/units')
        await scan(page, 'units with import and export')
        await page.getByRole('button', { name: 'Export' }).click()
        await expect(page.getByRole('menu')).toBeVisible()
        await scan(page, 'export menu')
        await page.keyboard.press('Escape')
        await open(page, '/imports/new?entity=units')
        await page.getByRole('button', { name: 'Upload and check' }).click()
        await expect(page.getByText('Choose a file.')).toBeVisible()
        await scan(page, 'template and upload')
        await upload(page)
        await scan(page, 'preview')
        await page.getByRole('button', { name: 'Fix row 3' }).click()
        await scan(page, 'fix row dialog')
        await page.keyboard.press('Escape')
        await expect(page.getByRole('button', { name: 'Fix row 3' })).toBeFocused()
        await page.getByRole('button', { name: 'Confirm import' }).click()
        await scan(page, 'confirmation')
        await page.getByRole('alertdialog').getByRole('button', { name: 'Import' }).click()
        await expect(page.getByText('Import completed.')).toBeVisible({ timeout: 10_000 })
        await scan(page, 'result')
      })
    })
  }
}
