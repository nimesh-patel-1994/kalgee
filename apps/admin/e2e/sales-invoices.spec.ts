import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { MAHARASHTRA_GSTIN, MASALA_BARCODE } from '../src/test/sales-fixtures.ts'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-074 to UI-077 (WB-2.2.1): a walk-in cash bill by barcode and a B2B credit invoice to a customer of another state,
// against the production build with the mocked API, with the accessibility scan in light and dark, on a phone and a desktop.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function scan(page: Page, where: string) {
  // Toasts and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect.soft(results.violations.map((v) => `${where}: ${v.id} (${v.impact}) ${v.nodes.map((n) => n.target).join(' ')}`)).toEqual([])
  expect.soft(await noPageOverflow(page), `${where}: sideways scroll`).toBe(true)
}

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(`@WB-2.2.1 ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 }, reducedMotion: 'reduce' })

      test('walk-in cash bill and a B2B credit invoice', async ({ page }) => {
        test.setTimeout(120_000)
        await mockApi(page, { signedIn: true })
        const heading = (name: string) => expect(page.getByRole('heading', { level: 1, name })).toBeVisible()
        const choose = async (label: string, option: string) => {
          await page.getByRole('combobox', { name: label }).click()
          await page.getByRole('option', { name: option, exact: true }).click()
        }
        const scanBarcode = async () => {
          await page.getByLabel('Scan or search product').fill(MASALA_BARCODE)
          await page.getByLabel('Scan or search product').press('Enter')
        }
        const preview = page.getByRole('region', { name: 'Preview' })

        await page.goto('/sales/invoices')
        await heading('Sales invoices')
        await expect(page.getByText('No invoices yet.')).toBeVisible()
        await scan(page, 'invoice list, empty')

        // The walk-in cash bill: two scans make one line of 2 from the earliest batch.
        await page.getByRole('link', { name: 'New invoice' }).first().click()
        await heading('New invoice')
        await scanBarcode()
        await expect(page.getByLabel('Quantity (pcs)')).toHaveValue('1')
        await scanBarcode()
        await expect(page.getByLabel('Quantity (pcs)')).toHaveValue('2')
        await expect(page.getByText('Batch MM-JAN10, expires 10 Jan 2099')).toBeVisible()
        await expect(preview.getByText('₹224.00')).toBeVisible()
        await expect(preview.getByText('CGST')).toBeVisible()
        await scan(page, 'cash bill form')
        await page.getByRole('button', { name: 'Save invoice' }).click()
        await heading('INV/2627/00001')
        await expect(page.getByRole('region', { name: 'Buyer' })).toContainText('Cash customer')
        await scan(page, 'cash bill')

        // The B2B credit invoice: a customer of Maharashtra added from the form.
        await page.goto('/sales/invoices/new')
        await heading('New invoice')
        await choose('Bill type', 'Credit')
        await page.getByRole('button', { name: 'New customer' }).click()
        const dialog = page.getByRole('dialog', { name: 'New customer' })
        await dialog.getByLabel('Name').fill('Sahyadri Traders')
        await dialog.getByLabel('GSTIN').fill(MAHARASHTRA_GSTIN)
        await expect(dialog.getByRole('combobox', { name: 'State' })).toBeDisabled()
        await scan(page, 'quick add dialog')
        await dialog.getByRole('button', { name: 'Save customer' }).click()
        await expect(dialog).toHaveCount(0)
        await scanBarcode()
        await expect(page.getByText('B2B (suggested from GSTIN)')).toBeVisible()
        await expect(preview.getByText('IGST')).toBeVisible()
        await page.getByRole('button', { name: 'Choose batch for line 1' }).click()
        await choose('Batch', 'Batch MM-JAN20, expires 20 Jan 2099, 5 pcs')
        await expect(page.getByText('Batch MM-JAN20, expires 20 Jan 2099', { exact: true })).toBeVisible()
        await scan(page, 'credit invoice form')
        await page.getByRole('button', { name: 'Remove line 1' }).click()
        await scanBarcode()
        await expect(preview.getByText('₹112.00')).toBeVisible()
        await page.getByRole('button', { name: 'Save invoice' }).click()
        await heading('INV/2627/00002')
        await expect(page.getByRole('region', { name: 'Buyer' })).toContainText(MAHARASHTRA_GSTIN)

        // Cancelled on its own day, with a reason.
        await page.getByRole('button', { name: 'Cancel invoice' }).click()
        const confirm = page.getByRole('dialog', { name: 'Cancel this invoice?' })
        await scan(page, 'cancel dialog')
        await confirm.getByLabel('Reason').fill('Wrong buyer chosen')
        await confirm.getByRole('button', { name: 'Cancel invoice' }).click()
        await expect(page.getByText('Reason: Wrong buyer chosen')).toBeVisible()
        await scan(page, 'cancelled invoice')

        await page.goto('/sales/invoices')
        const table = page.getByRole('table', { name: 'Sales invoices' })
        await expect(table).toContainText('INV/2627/00001')
        await expect(table).toContainText('Cancelled')
        await scan(page, 'invoice list')

        await page.goto('/sales/customers')
        await expect(page.getByRole('table', { name: 'Customers' })).toContainText('Sahyadri Traders')
        await scan(page, 'customer list')
        await page.getByRole('link', { name: 'Sahyadri Traders' }).click()
        await heading('Sahyadri Traders')
        await scan(page, 'customer form')
      })
    })
  }
}
