import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-073 (WB-2.1.5): every purchasing screen, with the data of a whole purchase, scanned with axe (WCAG 2.2 A/AA) in light and dark on
// a phone and a desktop width: no finding of any impact and no sideways page scroll.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function scan(page: Page, where: string) {
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect.soft(results.violations.map((v) => `${where}: ${v.id} (${v.impact}) ${v.nodes.map((n) => n.target).join(' ')}`)).toEqual([])
  expect.soft(await noPageOverflow(page), `${where}: sideways scroll`).toBe(true)
}

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(`@MS-2.1 UI-073 purchasing screens: ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 }, reducedMotion: 'reduce' })

      test('orders, receipts, bills, payments, returns and ageing', async ({ page }) => {
        test.setTimeout(180_000)
        await mockApi(page, { signedIn: true })
        const heading = (name: string) => expect(page.getByRole('heading', { level: 1, name })).toBeVisible()
        const go = async (path: string, name: string) => {
          await page.goto(path)
          await heading(name)
          await expect(page.getByRole('status', { name: /^Loading/ })).toHaveCount(0)
        }
        const choose = async (label: RegExp, option: string | RegExp) => {
          await page.getByRole('combobox', { name: label }).click()
          await page.getByRole('option', { name: option, exact: true }).click()
        }
        const link = async (name: string) => {
          await page.getByRole('link', { name, exact: true }).first().click()
          await heading(name)
        }

        // An order, received in full, billed, paid in part and returned in part.
        await go('/purchasing/orders', 'Purchase orders')
        await scan(page, 'purchase order list, empty')
        await go('/purchasing/orders/new', 'New purchase order')
        await choose(/^Supplier/, 'Banyan Packaging Works')
        await choose(/^Item/, /^Turmeric powder/)
        await page.getByLabel(/^Quantity/).fill('100')
        await page.getByLabel(/^Rate/).fill('100')
        await choose(/^GST rate/, '0 %')
        await scan(page, 'new purchase order')
        await page.getByRole('button', { name: 'Save draft' }).click()
        await heading('PO/2627/00001')
        await scan(page, 'draft purchase order')
        await page.getByRole('button', { name: 'Submit' }).click()
        await page.getByRole('link', { name: 'Receive goods' }).click()
        await heading('Receive goods')
        await page.getByLabel(/^Quantity/).fill('100')
        await scan(page, 'receive goods')
        await page.getByRole('button', { name: 'Receive goods' }).click()
        await heading('GRN/2627/00001')
        await scan(page, 'goods receipt')
        await go('/purchasing/receipts', 'Goods receipts')
        await scan(page, 'goods receipt list')
        await link('GRN/2627/00001')
        await page.getByRole('link', { name: 'Create bill' }).click()
        await heading('New purchase bill')
        await page.getByLabel('Supplier bill number').fill('BPW/401')
        await scan(page, 'bill on a receipt')
        await page.getByRole('button', { name: 'Save bill' }).click()
        await heading('PB/2627/00001')
        await scan(page, 'purchase bill')
        await go('/purchasing/bills', 'Purchase bills')
        await scan(page, 'purchase bill list')
        await go('/purchasing/bills/new', 'New purchase bill')
        await scan(page, 'direct bill')
        await go('/purchasing/payments', 'Supplier payments')
        await page.getByRole('button', { name: 'Record payment' }).click()
        await choose(/^Supplier/, 'Banyan Packaging Works')
        await page.getByLabel(/^Amount \(₹\)/).fill('4000')
        await choose(/^Mode/, 'UPI')
        await page.getByLabel('Amount for PB/2627/00001').fill('4000')
        await scan(page, 'payment form')
        await page.getByRole('button', { name: 'Save payment' }).click()
        await heading('PAY/2627/00001')
        await scan(page, 'payment')
        await go('/purchasing/payments', 'Supplier payments')
        await scan(page, 'payment list')
        await go('/purchasing/bills', 'Purchase bills')
        await link('PB/2627/00001')
        await page.getByRole('button', { name: 'Return goods' }).click()
        await page.getByLabel(/^Quantity to return/).fill('5')
        await page.getByLabel('Reason').fill('Damaged in transit')
        await scan(page, 'return form')
        await page.getByRole('button', { name: 'Save debit note' }).click()
        await expect(page.getByRole('link', { name: 'DN/2627/00001' })).toBeVisible()
        await scan(page, 'purchase bill with a debit note')
        await go('/purchasing/returns', 'Purchase returns')
        await scan(page, 'purchase return list')
        await link('DN/2627/00001')
        await scan(page, 'debit note')
        await go('/purchasing/ageing', 'Payable ageing')
        await scan(page, 'payable ageing')
        await go('/masters/suppliers', 'Suppliers')
        await link('Banyan Packaging Works')
        await page.getByRole('tab', { name: 'Ledger' }).click()
        await expect(page.getByRole('table', { name: 'Supplier ledger' })).toBeVisible()
        await scan(page, 'supplier ledger')
        await go('/approvals', 'Approvals')
        await page.getByRole('tab', { name: 'Purchase orders' }).click()
        await scan(page, 'purchase order approvals')
      })
    })
  }
}
