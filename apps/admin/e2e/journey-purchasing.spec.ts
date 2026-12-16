import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi, USER } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// Journey J-9 (UI-073, UI-T-098, TS-029 WB-2.1.5): purchasing from the low-stock alert to the supplier ledger and the ageing, through the
// screens of the production build with the mocked API. The live run on a throwaway database is e2e-live; the second company
// that sees none of it is checked by the cross-tenant suite of the API.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
const RAVI = { email: 'ravi@example.test', password: 'ravi-password-1' } // secret-scan:ignore (dummy test value or field name, not a secret)
const PIXEL_PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64')

async function scan(page: Page, where: string) {
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, `${where}: ${JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.map((n) => [n.target, n.any[0]?.message]) })))}`).toEqual([])
  expect(await noPageOverflow(page), `${where}: sideways scroll`).toBe(true)
}

async function signIn(page: Page, identifier: string, password: string) {
  await page.getByLabel('Email or mobile number').fill(identifier)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByRole('navigation', { name: 'Main' })).toBeVisible()
}

async function signOut(page: Page) {
  await page.getByRole('button', { name: 'User menu' }).click()
  await page.getByRole('menuitem', { name: 'Sign out' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
}

test('@MS-2.1 J-9: purchasing, from the low-stock alert to the supplier ledger', async ({ page }) => {
  test.setTimeout(180_000)
  // No toast transitions, so a scan never meets a half-faded toast.
  await page.emulateMedia({ reducedMotion: 'reduce' })
  await mockApi(page, { stockStaff: true, buyerStaff: true })
  const menu = page.getByRole('navigation', { name: 'Main' })
  const heading = (name: string) => expect(page.getByRole('heading', { level: 1, name })).toBeVisible()
  const choose = async (label: RegExp, option: string | RegExp) => {
    await page.getByRole('combobox', { name: label }).click()
    await page.getByRole('option', { name: option, exact: true }).click()
  }
  const outstanding = (amount: string) => expect(page.getByText('Outstanding', { exact: true }).locator('xpath=following-sibling::dd[1]')).toHaveText(amount)
  await page.goto('/login')

  // Staff: the low-stock alert becomes a draft order; above the approval value it waits.
  await signIn(page, RAVI.email, RAVI.password)
  await menu.getByRole('link', { name: 'Alerts' }).click()
  await page.getByRole('button', { name: 'Create PO for Turmeric powder' }).click()
  await heading('PO/2627/00001')
  // The draft takes the suggested quantity; the buyer orders 100 at 220.
  await page.getByRole('button', { name: 'Edit' }).click()
  await page.getByLabel(/^Quantity/).fill('100')
  await page.getByLabel(/^Rate/).fill('220')
  await page.getByRole('button', { name: 'Save draft' }).click()
  await page.getByRole('button', { name: 'Submit' }).click()
  await expect(page.getByText('Waiting for approval')).toBeVisible()
  await scan(page, 'order waiting for approval')
  await signOut(page)

  // The Company Admin approves it.
  await signIn(page, USER.email, USER.password)
  await menu.getByRole('link', { name: /^Approvals/ }).click()
  await page.getByRole('tab', { name: 'Purchase orders' }).click()
  await scan(page, 'purchase order approvals')
  await page.getByRole('button', { name: 'Approve PO/2627/00001' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Approve' }).click()
  await expect(page.getByText('No purchase order waits for your approval.')).toBeVisible()

  // Receive 60 of 100: a scanned code and a photo; the order is partly received. Then the other 40: closed.
  const receive = async (quantity: string, withPhoto: boolean) => {
    await page.getByRole('link', { name: 'Receive goods' }).click()
    await page.getByLabel('Scan or type code').fill('RM-TUR')
    await page.getByLabel('Scan or type code').press('Enter')
    await expect(page.getByLabel(/^Quantity/)).toBeFocused()
    await page.keyboard.type(quantity)
    if (withPhoto) {
      await page.getByLabel('Add photos').setInputFiles({ name: 'delivery.png', mimeType: 'image/png', buffer: PIXEL_PNG })
      await expect(page.getByRole('list', { name: 'Delivery photos' }).getByRole('listitem')).toHaveCount(1)
    }
    await page.getByRole('button', { name: 'Receive goods' }).click()
  }
  await menu.getByRole('link', { name: 'Purchase orders' }).click()
  await page.getByRole('link', { name: 'PO/2627/00001' }).click()
  await receive('60', true)
  await heading('GRN/2627/00001')
  await expect(page.getByRole('list', { name: 'Delivery photos' }).getByRole('listitem')).toHaveCount(1)
  await page.getByRole('link', { name: 'PO/2627/00001' }).click()
  await expect(page.getByText('Partly received')).toBeVisible()
  await scan(page, 'partly received order')
  await receive('40', false)
  await heading('GRN/2627/00002')
  await page.getByRole('link', { name: 'PO/2627/00001' }).click()
  await expect(page.getByText('Closed', { exact: true })).toBeVisible()
  await scan(page, 'closed order')

  // The bill on the first receipt, at a higher rate than the order; then a direct bill of 30 units at 100.
  await menu.getByRole('link', { name: 'Goods receipts' }).click()
  await page.getByRole('link', { name: 'GRN/2627/00001' }).click()
  await page.getByRole('link', { name: 'Create bill' }).click()
  await heading('New purchase bill')
  await expect(page.getByLabel(/^Quantity/)).toHaveValue('60')
  await scan(page, 'bill on a receipt')
  await page.getByLabel(/^Rate/).fill('240')
  await choose(/^GST rate$/, '0 %')
  await page.getByLabel('Supplier bill number').fill('BPW/301')
  await page.getByRole('button', { name: 'Save bill' }).click()
  await heading('PB/2627/00001')
  await outstanding('₹14,400.00')
  await menu.getByRole('link', { name: 'Purchase bills' }).click()
  await page.getByRole('link', { name: 'New bill' }).click()
  await heading('New purchase bill')
  await choose(/^Supplier/, 'Banyan Packaging Works')
  await page.getByLabel('Supplier bill number').fill('BPW/302')
  await choose(/^Item/, /^Turmeric powder/)
  await page.getByLabel(/^Quantity/).fill('30')
  await page.getByLabel(/^Rate/).fill('100')
  await choose(/^GST rate$/, '0 %')
  await page.getByRole('button', { name: 'Save bill' }).click()
  await heading('PB/2627/00002')
  await outstanding('₹3,000.00')

  // A partial payment of 6,000 against the first bill; an advance of 5,000, of which 3,000 settles the second bill.
  const pay = async (amount: string, mode: string) => {
    await menu.getByRole('link', { name: 'Supplier payments' }).click()
    await page.getByRole('button', { name: 'Record payment' }).click()
    await choose(/^Supplier/, 'Banyan Packaging Works')
    await page.getByLabel(/^Amount \(₹\)/).fill(amount)
    await choose(/^Mode/, mode)
  }
  await pay('6000', 'UPI')
  await page.getByLabel('Amount for PB/2627/00001').fill('6000')
  await expect(page.getByText('Nothing left over')).toBeVisible()
  await scan(page, 'payment form with an allocation')
  await page.getByRole('button', { name: 'Save payment' }).click()
  await heading('PAY/2627/00001')
  await pay('5000', 'Bank')
  await expect(page.getByText('Advance after saving: ₹5,000.00 (estimate)')).toBeVisible()
  await page.getByRole('button', { name: 'Save payment' }).click()
  await heading('PAY/2627/00002')
  await page.getByLabel('Amount for PB/2627/00002').fill('3000')
  await page.getByRole('button', { name: 'Settle bills from advance' }).click()
  await expect(page.getByText('Advance available: ₹2,000.00.')).toBeVisible()
  await scan(page, 'payment after settling')

  // A return of 5 units against the first bill: 1,200 less owed.
  await menu.getByRole('link', { name: 'Purchase bills' }).click()
  await page.getByRole('link', { name: 'PB/2627/00001' }).click()
  await outstanding('₹8,400.00')
  await page.getByRole('button', { name: 'Return goods' }).click()
  await page.getByLabel(/^Quantity to return/).fill('5')
  await page.getByLabel('Reason').fill('Damaged in transit')
  await page.getByRole('button', { name: 'Save debit note' }).click()
  await expect(page.getByRole('link', { name: 'DN/2627/00001' })).toBeVisible()
  await outstanding('₹7,200.00')
  const download = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Download PDF' }).click()
  expect((await download).suggestedFilename()).toBe('PB-2627-00001.pdf')

  // The ledger: 17,400 billed, 11,000 paid, 1,200 returned = 5,200; the ageing nets the 2,000 of advance off the 7,200 owed.
  await menu.getByRole('link', { name: 'Suppliers' }).click()
  await page.getByRole('link', { name: 'Banyan Packaging Works', exact: true }).click()
  await page.getByRole('tab', { name: 'Ledger' }).click()
  await expect(page.getByText('Closing balance', { exact: true }).locator('xpath=following-sibling::dd[1]')).toHaveText('₹5,200.00')
  await scan(page, 'supplier ledger')
  await menu.getByRole('link', { name: 'Payable ageing' }).click()
  await expect(page.getByRole('table', { name: 'Totals of all suppliers' }).getByRole('row', { name: /^Totals/ })).toContainText('₹5,200.00')
  await scan(page, 'payable ageing')
})
