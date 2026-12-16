import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi, USER } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-065 to UI-067 (WB-2.1.1): a staff member turns a low-stock alert into a draft purchase order and submits it; the
// Company Admin approves it in the inbox. Against the production build with the mocked API, with the accessibility scan.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
const RAVI = { email: 'ravi@example.test', password: 'ravi-password-1' } // secret-scan:ignore (dummy test value or field name, not a secret)

async function scan(page: Page, where: string) {
  // Toasts and dialogs fade in: scan the settled page.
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

test('@WB-2.1.1 low-stock alert to approved purchase order', async ({ page }) => {
  await mockApi(page, { stockStaff: true, buyerStaff: true })
  const menu = page.getByRole('navigation', { name: 'Main' })
  await page.goto('/login')

  // Staff: the alert becomes a draft with item and supplier; above the approval value it waits.
  await signIn(page, RAVI.email, RAVI.password)
  await menu.getByRole('link', { name: 'Alerts' }).click()
  await page.getByRole('button', { name: 'Create PO for Turmeric powder' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'PO/2627/00001' })).toBeVisible()
  await expect(page.getByRole('rowheader', { name: 'Turmeric powder' })).toBeVisible()
  await expect(page.getByText('Banyan Packaging Works')).toBeVisible()
  await scan(page, 'draft purchase order')
  await page.getByRole('button', { name: 'Submit' }).click()
  await expect(page.getByText('Waiting for approval')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Approve' })).toHaveCount(0)
  await signOut(page)

  // The Company Admin approves it in the inbox.
  await signIn(page, USER.email, USER.password)
  await menu.getByRole('link', { name: /^Approvals/ }).click()
  await page.getByRole('tab', { name: 'Purchase orders' }).click()
  await expect(page.getByRole('table', { name: 'Purchase orders to approve' })).toBeVisible()
  await scan(page, 'purchase order approvals')
  await page.getByRole('button', { name: 'Approve PO/2627/00001' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Approve' }).click()
  await expect(page.getByText('No purchase order waits for your approval.')).toBeVisible()
  await menu.getByRole('link', { name: 'Purchase orders' }).click()
  await expect(page.getByRole('table', { name: 'Purchase orders' }).getByText('Approved', { exact: true })).toBeVisible()
  await scan(page, 'purchase order list')
})

// UI-068 (WB-2.1.2): an approved order is received in two parts, the line found by scanning its code.
test('@WB-2.1.2 partial then full receipt of a purchase order', async ({ page }) => {
  // No toast transitions, so a scan never meets a half-faded toast.
  await page.emulateMedia({ reducedMotion: 'reduce' })
  await mockApi(page)
  const menu = page.getByRole('navigation', { name: 'Main' })
  await page.goto('/login')
  await signIn(page, USER.email, USER.password)

  await menu.getByRole('link', { name: 'Purchase orders' }).click()
  await page.getByRole('link', { name: 'New purchase order' }).first().click()
  // The list has a Supplier filter too: wait until the list has gone.
  await expect(page.getByRole('heading', { level: 1, name: 'New purchase order' })).toBeVisible()
  await page.getByRole('combobox', { name: /^Supplier/ }).click()
  await page.getByRole('option', { name: 'Banyan Packaging Works' }).click()
  await page.getByRole('combobox', { name: /^Item/ }).click()
  await page.getByRole('option', { name: /^Turmeric powder/ }).click()
  await page.getByLabel(/^Quantity/).fill('100')
  await page.getByLabel(/^Rate/).fill('220')
  await page.getByRole('combobox', { name: /^GST rate/ }).click()
  await page.getByRole('option', { name: '5 %', exact: true }).click()
  await page.getByRole('button', { name: 'Save draft' }).click()
  await page.getByRole('button', { name: 'Submit' }).click()

  const receive = async (quantity: string) => {
    await page.getByRole('link', { name: 'Receive goods' }).click()
    await page.getByLabel('Scan or type code').fill('RM-TUR')
    await page.getByLabel('Scan or type code').press('Enter')
    await expect(page.getByLabel(/^Quantity/)).toBeFocused()
    await page.keyboard.type(quantity)
    await scan(page, `receive ${quantity}`)
    await page.getByRole('button', { name: 'Receive goods' }).click()
  }
  const figures = page.getByRole('row').filter({ has: page.getByRole('rowheader', { name: 'Turmeric powder' }) }).getByRole('cell')

  await receive('60')
  await expect(page.getByRole('heading', { level: 1, name: 'GRN/2627/00001' })).toBeVisible()
  await scan(page, 'goods receipt')
  await page.getByRole('link', { name: 'PO/2627/00001' }).click()
  await expect(page.getByText('Partly received')).toBeVisible()
  await expect(figures.nth(1)).toHaveText('60')
  await expect(figures.nth(3)).toHaveText('40')
  await scan(page, 'partly received order')

  await receive('40')
  await expect(page.getByRole('heading', { level: 1, name: 'GRN/2627/00002' })).toBeVisible()
  await page.getByRole('link', { name: 'PO/2627/00001' }).click()
  await expect(page.getByText('Closed', { exact: true })).toBeVisible()
  await expect(figures.nth(3)).toHaveText('0')
  await expect(page.getByRole('link', { name: 'Receive goods' })).toHaveCount(0)
  await menu.getByRole('link', { name: 'Goods receipts' }).click()
  await expect(page.getByRole('table', { name: 'Goods receipts' }).getByRole('link')).toHaveCount(2)
  await scan(page, 'goods receipt list')
})

// UI-069 (WB-2.1.3): the bill for received goods starts from the receipt; a direct bill takes new stock and the supplier's file.
test('@WB-2.1.3 bill on a receipt and a direct bill', async ({ page }) => {
  // No toast transitions, so a scan never meets a half-faded toast.
  await page.emulateMedia({ reducedMotion: 'reduce' })
  await mockApi(page)
  const menu = page.getByRole('navigation', { name: 'Main' })
  const heading = (name: string) => expect(page.getByRole('heading', { level: 1, name })).toBeVisible()
  const choose = async (label: RegExp, option: string | RegExp) => {
    await page.getByRole('combobox', { name: label }).click()
    await page.getByRole('option', { name: option, exact: true }).click()
  }
  await page.goto('/login')
  await signIn(page, USER.email, USER.password)

  // An approved order, received in full.
  await menu.getByRole('link', { name: 'Purchase orders' }).click()
  await page.getByRole('link', { name: 'New purchase order' }).first().click()
  await heading('New purchase order')
  await choose(/^Supplier/, 'Banyan Packaging Works')
  await choose(/^Item/, /^Turmeric powder/)
  await page.getByLabel(/^Quantity/).fill('100')
  await page.getByLabel(/^Rate/).fill('220')
  await choose(/^GST rate/, '5 %')
  await page.getByRole('button', { name: 'Save draft' }).click()
  await page.getByRole('button', { name: 'Submit' }).click()
  await page.getByRole('link', { name: 'Receive goods' }).click()
  await heading('Receive goods')
  await page.getByLabel(/^Quantity/).fill('100')
  await page.getByRole('button', { name: 'Receive goods' }).click()
  await heading('GRN/2627/00001')

  // The bill on the receipt: lines prefilled, no new stock.
  await page.getByRole('link', { name: 'Create bill' }).click()
  await heading('New purchase bill')
  await expect(page.getByText('Stock is added from the goods receipt; this bill records price and tax.')).toBeVisible()
  await expect(page.getByLabel(/^Quantity/)).toHaveValue('100')
  await page.getByLabel('Supplier bill number').fill('BPW/118')
  await scan(page, 'bill on a receipt')
  await page.getByRole('button', { name: 'Save bill' }).click()
  await heading('PB/2627/00001')
  await expect(page.getByRole('rowheader', { name: /^Turmeric powder/ })).toBeVisible()
  await scan(page, 'saved bill')

  // The direct bill, with the supplier's PDF.
  await menu.getByRole('link', { name: 'Purchase bills' }).click()
  await heading('Purchase bills')
  await page.getByRole('link', { name: 'New bill' }).click()
  await heading('New purchase bill')
  await expect(page.getByText('Each line creates a new lot or batch.')).toBeVisible()
  await choose(/^Supplier/, 'Banyan Packaging Works')
  await page.getByLabel('Supplier bill number').fill('BPW/119')
  await choose(/^Item/, /^Turmeric powder/)
  await page.getByLabel(/^Quantity/).fill('25')
  await page.getByLabel(/^Rate/).fill('230')
  await choose(/^GST rate$/, '5 %')
  await page.getByLabel("Attach the supplier's bill").setInputFiles({ name: 'bpw-119.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4 dummy') })
  await expect(page.getByText('Attached: bpw-119.pdf')).toBeVisible()
  await scan(page, 'direct bill')
  await page.getByRole('button', { name: 'Save bill' }).click()
  await heading('PB/2627/00002')
  await expect(page.getByRole('button', { name: 'Download bill (PDF)' })).toBeVisible()
  await page.getByLabel('Replace the attached file').setInputFiles({ name: 'bpw-119-signed.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4 dummy signed') })
  await expect(page.getByText('File attached.')).toBeVisible()
  await scan(page, 'saved bill with a replaced file')

  await menu.getByRole('link', { name: 'Purchase bills' }).click()
  await heading('Purchase bills')
  await expect(page.getByRole('table', { name: 'Purchase bills' }).getByRole('link')).toHaveCount(2)
  await scan(page, 'purchase bill list')
})

// UI-070 to UI-072 (WB-2.1.4): a partial payment, an advance set against a later bill, and a return to the supplier; the ledger, the
// ageing and the bill PDF agree with them.
test('@WB-2.1.4 partial payment, advance and a purchase return', async ({ page }) => {
  // No toast transitions, so a scan never meets a half-faded toast.
  await page.emulateMedia({ reducedMotion: 'reduce' })
  await mockApi(page)
  const menu = page.getByRole('navigation', { name: 'Main' })
  const heading = (name: string) => expect(page.getByRole('heading', { level: 1, name })).toBeVisible()
  const choose = async (label: RegExp, option: string | RegExp) => {
    await page.getByRole('combobox', { name: label }).click()
    await page.getByRole('option', { name: option, exact: true }).click()
  }
  const outstanding = (amount: string) => expect(page.getByText('Outstanding', { exact: true }).locator('xpath=following-sibling::dd[1]')).toHaveText(amount)
  const directBill = async (supplierBillNumber: string, quantity: string) => {
    await menu.getByRole('link', { name: 'Purchase bills' }).click()
    await page.getByRole('link', { name: 'New bill' }).click()
    await heading('New purchase bill')
    await choose(/^Supplier/, 'Banyan Packaging Works')
    await page.getByLabel('Supplier bill number').fill(supplierBillNumber)
    await choose(/^Item/, /^Turmeric powder/)
    await page.getByLabel(/^Quantity/).fill(quantity)
    await page.getByLabel(/^Rate/).fill('100')
    await choose(/^GST rate$/, '0 %')
    await page.getByRole('button', { name: 'Save bill' }).click()
  }
  const pay = async (amount: string, mode: string) => {
    await menu.getByRole('link', { name: 'Supplier payments' }).click()
    await page.getByRole('button', { name: 'Record payment' }).click()
    await choose(/^Supplier/, 'Banyan Packaging Works')
    await page.getByLabel(/^Amount \(₹\)/).fill(amount)
    await choose(/^Mode/, mode)
  }
  await page.goto('/login')
  await signIn(page, USER.email, USER.password)

  // A bill of 10,000, paid 4,000 against it: 6,000 is outstanding.
  await directBill('BPW/201', '100')
  await heading('PB/2627/00001')
  await outstanding('₹10,000.00')
  await pay('4000', 'UPI')
  await page.getByLabel('Amount for PB/2627/00001').fill('4000')
  await expect(page.getByText('Nothing left over')).toBeVisible()
  await scan(page, 'payment form with an allocation')
  await page.getByRole('button', { name: 'Save payment' }).click()
  await heading('PAY/2627/00001')
  await scan(page, 'payment with allocation')
  await menu.getByRole('link', { name: 'Purchase bills' }).click()
  await page.getByRole('link', { name: 'PB/2627/00001' }).click()
  await outstanding('₹6,000.00')

  // An advance of 5,000, set against a later bill of 3,000.
  await pay('5000', 'Bank')
  await expect(page.getByText('Advance after saving: ₹5,000.00 (estimate)')).toBeVisible()
  await page.getByRole('button', { name: 'Save payment' }).click()
  await heading('PAY/2627/00002')
  await directBill('BPW/202', '30')
  await heading('PB/2627/00002')
  await menu.getByRole('link', { name: 'Supplier payments' }).click()
  await page.getByRole('link', { name: 'PAY/2627/00002' }).click()
  await heading('PAY/2627/00002')
  await page.getByLabel('Amount for PB/2627/00002').fill('3000')
  await scan(page, 'settle from advance')
  await page.getByRole('button', { name: 'Settle bills from advance' }).click()
  await expect(page.getByText('Advance available: ₹2,000.00.')).toBeVisible()
  await scan(page, 'payment after settling')

  // A return of 5 units against the first bill.
  await menu.getByRole('link', { name: 'Purchase bills' }).click()
  await page.getByRole('link', { name: 'PB/2627/00001' }).click()
  await page.getByRole('button', { name: 'Return goods' }).click()
  await page.getByLabel(/^Quantity to return/).fill('5')
  await page.getByLabel('Reason').fill('Damaged in transit')
  await scan(page, 'return form')
  await page.getByRole('button', { name: 'Save debit note' }).click()
  await expect(page.getByRole('link', { name: 'DN/2627/00001' })).toBeVisible()
  await outstanding('₹5,500.00')
  const download = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Download PDF' }).click()
  expect((await download).suggestedFilename()).toBe('PB-2627-00001.pdf')
  await scan(page, 'bill with a debit note')
  await menu.getByRole('link', { name: 'Purchase returns' }).click()
  await expect(page.getByRole('table', { name: 'Purchase returns' }).getByRole('link', { name: 'DN/2627/00001' })).toBeVisible()
  await scan(page, 'purchase returns')

  // The ledger: 13,000 billed, 9,000 paid, 500 returned = 3,500; the ageing nets the 2,000 of advance off the 5,500 owed.
  await menu.getByRole('link', { name: 'Suppliers' }).click()
  await page.getByRole('link', { name: 'Banyan Packaging Works', exact: true }).click()
  await page.getByRole('tab', { name: 'Ledger' }).click()
  await expect(page.getByRole('table', { name: 'Supplier ledger' }).getByRole('row')).toHaveCount(6)
  await expect(page.getByText('Closing balance', { exact: true }).locator('xpath=following-sibling::dd[1]')).toHaveText('₹3,500.00')
  await scan(page, 'supplier ledger')
  await menu.getByRole('link', { name: 'Payable ageing' }).click()
  const totals = page.getByRole('table', { name: 'Totals of all suppliers' })
  await expect(totals.getByRole('row', { name: /^Totals/ })).toContainText('₹3,500.00')
  await scan(page, 'payable ageing')
})
