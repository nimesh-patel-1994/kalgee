import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { MAHARASHTRA_GSTIN, MASALA_BARCODE, today } from '../src/test/sales-fixtures.ts'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-081 to UI-083 (WB-2.2.4): a credit note against a B2B invoice, a delivery challan invoiced in part and the rest
// returned, and the sales tax summary, against the production build with the mocked API, with the accessibility scan in
// light and dark, on a phone and a desktop.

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
    test.describe(`@WB-2.2.4 ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 }, reducedMotion: 'reduce' })

      test('credit note and a challan invoiced in part', async ({ page }) => {
        test.setTimeout(240_000)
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

        // A credit invoice of 5 (560 with 12 % IGST) to a new customer of Maharashtra: B2B.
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
        await expect(page.getByLabel('Quantity (pcs)')).toHaveValue('1')
        await page.getByLabel('Quantity (pcs)').fill('5')
        await page.getByRole('button', { name: 'Save invoice' }).click()
        await heading('INV/2627/00001')
        await expect(figure('Outstanding')).toHaveText('₹560.00')

        // Two of them come back: a B2B credit note, the outstanding falls, and cancelling the invoice is no longer offered.
        await page.getByRole('button', { name: 'Return goods' }).click()
        await page.getByLabel('Quantity to return (pcs)').fill('2')
        await expect(page.getByRole('status', { name: 'Tax reversal estimate' })).toContainText('₹224.00')
        await page.getByLabel('Reason').fill('Packs were damaged in transit')
        await scan(page, 'return goods form')
        await page.getByRole('button', { name: 'Save credit note' }).click()
        await expect(page.getByRole('link', { name: 'CN/2627/00001' })).toBeVisible()
        await expect(figure('Outstanding')).toHaveText('₹336.00')
        await expect(page.getByRole('button', { name: 'Cancel invoice' })).toHaveCount(0)
        await scan(page, 'invoice with a credit note')
        await page.getByRole('link', { name: 'CN/2627/00001' }).click()
        await heading('CN/2627/00001')
        await expect(figure('Type')).toHaveText('B2B')
        await expect(figure('Total')).toHaveText('₹224.00')
        await scan(page, 'credit note')
        await page.goto('/sales/credit-notes')
        await expect(page.getByRole('table', { name: 'Credit notes' }).getByRole('row', { name: /CN\/2627\/00001/ })).toContainText('₹224.00')
        await scan(page, 'credit note list')

        // A challan of 6 on approval: the stock leaves without an invoice.
        await page.goto('/sales/challans')
        await expect(page.getByText('No delivery challans yet.')).toBeVisible()
        await page.getByRole('link', { name: 'New challan' }).first().click()
        await heading('New delivery challan')
        await page.getByLabel('Consignee name').fill('Pune Food Fair')
        await scanBarcode()
        await expect(page.getByLabel('Quantity (pcs)')).toHaveValue('1')
        await page.getByLabel('Quantity (pcs)').fill('6')
        await scan(page, 'challan form')
        await page.getByRole('button', { name: 'Save challan' }).click()
        await heading('DC/2627/00001')
        await expect(figure('Status')).toHaveText('Open')
        await scan(page, 'challan')

        // 4 are sold: the invoice covers only those, a cash bill, with no second movement of stock.
        await page.getByRole('link', { name: 'Invoice sold units' }).click()
        await expect(page.getByRole('form', { name: 'Invoice from challan' })).toBeVisible()
        await expect(page.getByText(/Stock already left with the challan/)).toBeVisible()
        await page.getByLabel(/^Quantity sold/).fill('7')
        await page.getByRole('button', { name: 'Save invoice' }).click()
        await expect(page.getByText('Only 6 pcs are still open.')).toBeVisible()
        await page.getByLabel(/^Quantity sold/).fill('4')
        await expect(page.getByText('₹448.00')).toBeVisible()
        await scan(page, 'invoice from a challan')
        await page.getByRole('button', { name: 'Save invoice' }).click()
        await heading('INV/2627/00002')
        await expect(figure('Outstanding')).toHaveText('₹0.00')

        // The 2 unsold units go back to their batch and the challan closes.
        await page.goto('/sales/challans')
        await page.getByRole('link', { name: 'DC/2627/00001' }).click()
        await expect(page.getByRole('link', { name: 'INV/2627/00002' })).toBeVisible()
        await page.getByRole('button', { name: 'Return unsold' }).click()
        const returns = page.getByRole('dialog', { name: 'Return unsold stock' })
        await returns.getByLabel(/quantity to return/).fill('3')
        await returns.getByRole('button', { name: 'Return stock' }).click()
        await expect(returns.getByText('Only 2 pcs are still open.')).toBeVisible()
        await scan(page, 'return unsold dialog with an error')
        await returns.getByLabel(/quantity to return/).fill('2')
        await returns.getByRole('button', { name: 'Return stock' }).click()
        await expect(returns).toHaveCount(0)
        await expect(figure('Status')).toHaveText('Closed')
        await expect(page.getByRole('button', { name: 'Return unsold' })).toHaveCount(0)
        await scan(page, 'closed challan')
        await page.goto('/sales/challans')
        await expect(page.getByRole('table', { name: 'Delivery challans' }).getByRole('row', { name: /DC\/2627\/00001/ })).toContainText('Closed')
        await scan(page, 'challan list')

        // The customer's ledger links the credit note.
        await page.goto('/sales/customers')
        await page.getByRole('link', { name: 'Sahyadri Traders' }).click()
        await page.getByRole('tab', { name: 'Ledger' }).click()
        await expect(page.getByRole('table', { name: 'Customer ledger' }).getByRole('link', { name: 'CN/2627/00001' })).toBeVisible()
        await expect(figure('Closing balance')).toHaveText('₹336.00')

        // The tax summary: the B2B invoice less its credit note, and the B2C cash bill, apart.
        await page.goto('/sales/tax-summary')
        await heading('Sales tax summary')
        await page.getByLabel('From date').fill(today())
        await page.getByLabel('To date').fill(today())
        const table = page.getByRole('table', { name: 'Sales tax summary' })
        await expect(table.getByRole('row', { name: /^B2B/ })).toContainText('₹336.00')
        await expect(table.getByRole('row', { name: /^B2C/ })).toContainText('₹448.00')
        await scan(page, 'sales tax summary')
        // A range of more than 366 days is refused on the page.
        await page.getByLabel('From date').fill('2025-01-01')
        await expect(page.getByRole('alert')).toContainText('at most 366 days')
        await scan(page, 'sales tax summary with a range error')
      })
    })
  }
}
