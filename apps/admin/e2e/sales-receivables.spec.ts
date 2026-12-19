import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { MAHARASHTRA_GSTIN, MASALA_BARCODE } from '../src/test/sales-fixtures.ts'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-079, UI-080 (WB-2.2.3): a part payment, an advance settled against an invoice, the customer ledger, the receivable
// ageing and the turnover, against the production build with the mocked API, with the accessibility scan in light and dark,
// on a phone and a desktop.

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
    test.describe(`@WB-2.2.3 ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 }, reducedMotion: 'reduce' })

      test('part payment, advance and the customer ledger', async ({ page }) => {
        test.setTimeout(180_000)
        await mockApi(page, { signedIn: true })
        const heading = (name: string) => expect(page.getByRole('heading', { level: 1, name })).toBeVisible()
        const choose = async (label: string, option: string) => {
          await page.getByRole('combobox', { name: label }).click()
          await page.getByRole('option', { name: option, exact: true }).click()
        }
        const figure = (term: string) => page.getByText(term, { exact: true }).locator('xpath=following-sibling::dd[1]')
        const scanBarcode = async () => {
          await page.getByLabel('Scan or search product').fill(MASALA_BARCODE)
          await page.getByLabel('Scan or search product').press('Enter')
        }
        const receive = async (amount: string, mode: string) => {
          await page.getByRole('button', { name: 'Record payment' }).click()
          await choose('Customer', 'Sahyadri Traders')
          await page.getByLabel(/^Amount \(₹\)/).fill(amount)
          await choose('Mode', mode)
        }

        // A credit invoice of 2 units (224 with 12 % IGST) to a new customer of Maharashtra.
        await page.goto('/sales/invoices/new')
        await heading('New invoice')
        await choose('Bill type', 'Credit')
        await page.getByRole('button', { name: 'New customer' }).click()
        const dialog = page.getByRole('dialog', { name: 'New customer' })
        await dialog.getByLabel('Name').fill('Sahyadri Traders')
        await dialog.getByLabel('GSTIN').fill(MAHARASHTRA_GSTIN)
        await dialog.getByRole('button', { name: 'Save customer' }).click()
        await expect(dialog).toHaveCount(0)
        await scanBarcode()
        await scanBarcode()
        await expect(page.getByLabel('Quantity (pcs)')).toHaveValue('2')
        await page.getByRole('button', { name: 'Save invoice' }).click()
        await heading('INV/2627/00001')
        await expect(figure('Outstanding')).toHaveText('₹224.00')

        // A part payment of 100 by UPI, set against the invoice.
        await page.goto('/sales/receipts')
        await heading('Customer payments')
        await expect(page.getByText('No payments yet.')).toBeVisible()
        await receive('100', 'UPI')
        await page.getByLabel('Amount for INV/2627/00001').fill('100')
        await expect(page.getByText('Nothing left over')).toBeVisible()
        await scan(page, 'payment form with an allocation')
        await page.getByRole('button', { name: 'Save payment' }).click()
        await heading('RCT/2627/00001')
        await scan(page, 'payment with an allocation')
        await page.goto('/sales/invoices')
        await page.getByRole('link', { name: 'INV/2627/00001' }).click()
        await expect(figure('Outstanding')).toHaveText('₹124.00')
        await expect(page.getByRole('table', { name: 'Receipts' })).toContainText('UPI')
        await scan(page, 'invoice with a part payment')

        // An advance of 300 by bank transfer, of which 124 settles the invoice.
        await page.goto('/sales/receipts')
        await receive('300', 'Bank')
        await expect(page.getByText('Advance after saving: ₹300.00 (estimate)')).toBeVisible()
        await page.getByRole('button', { name: 'Save payment' }).click()
        await heading('RCT/2627/00002')
        await page.getByLabel('Amount for INV/2627/00001').fill('124')
        await page.getByRole('button', { name: 'Settle invoices from advance' }).click()
        await expect(page.getByText('Advance available: ₹176.00.')).toBeVisible()
        await scan(page, 'payment after settling')
        await page.goto('/sales/invoices')
        await page.getByRole('link', { name: 'INV/2627/00001' }).click()
        await expect(figure('Outstanding')).toHaveText('₹0.00')
        await expect(page.getByRole('link', { name: 'Record payment' })).toHaveCount(0)

        // A walk-in cash bill paid by card makes its own receipt.
        await page.goto('/sales/invoices/new')
        await scanBarcode()
        await choose('Paid by', 'Card')
        await page.getByRole('button', { name: 'Save invoice' }).click()
        await heading('INV/2627/00002')
        await expect(figure('Outstanding')).toHaveText('₹0.00')
        await expect(page.getByRole('table', { name: 'Receipts' })).toContainText('Card')
        // Paid by its own receipt, it can still be cancelled on its day.
        await page.getByRole('button', { name: 'Cancel invoice' }).click()
        const confirm = page.getByRole('dialog', { name: 'Cancel this invoice?' })
        await confirm.getByLabel('Reason').fill('Wrong item')
        await confirm.getByRole('button', { name: 'Cancel invoice' }).click()
        await expect(page.getByText('Reason: Wrong item')).toBeVisible()
        await page.goto('/sales/receipts')
        await expect(page.getByRole('row', { name: /RCT\/2627\/00003/ })).toContainText('Void')
        await scan(page, 'payment list with a void receipt')

        // The ledger: 224 billed, 400 received = 176 in credit; the ageing shows it as unallocated credit.
        await page.goto('/sales/customers')
        await expect(page.getByRole('table', { name: 'Customers' }).getByRole('row', { name: /Sahyadri Traders/ })).toContainText('-₹176.00')
        await page.getByRole('link', { name: 'Sahyadri Traders' }).click()
        await page.getByRole('tab', { name: 'Ledger' }).click()
        await expect(figure('Closing balance')).toHaveText('-₹176.00')
        await expect(page.getByRole('table', { name: 'Customer ledger' })).toContainText('UPI')
        await scan(page, 'customer ledger')
        await page.goto('/sales/ageing')
        await expect(page.getByRole('table', { name: 'Totals of all customers' }).getByRole('row', { name: /^Totals/ })).toContainText('-₹176.00')
        await scan(page, 'receivable ageing')

        // The turnover of the year without GST: 200 of the credit invoice; the cancelled cash bill does not count.
        await page.goto('/sales/invoices')
        const turnover = page.getByRole('region', { name: 'Turnover' })
        await expect(turnover.getByText('Total', { exact: true }).locator('xpath=following-sibling::dd[1]')).toHaveText('₹200.00')
        await turnover.getByRole('button', { name: 'Show months' }).click()
        await expect(turnover.getByRole('table', { name: 'Turnover by month' })).toBeVisible()
        await scan(page, 'invoice list with the turnover')
      })
    })
  }
}
