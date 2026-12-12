import { expect, test, type Page } from '@playwright/test'
import { mockApi, USER } from './mock-api.ts'
import { OWNER } from './mock-companies.ts'
import { PRODUCTS_CSV } from './mock-journey.ts'

// Journey J-8 (UI-056, UI-T-057, TS-020 WB-1.4.4 step 1): products and stock, from the tax defaults to the alerts, the
// valuation and the labels, through the screens of the production build with the mocked API. The live run is
// e2e-live/products.live.spec.ts.

const PIXEL_PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64')
const RAVI = { email: 'ravi@example.test', password: 'ravi-password-1' } // secret-scan:ignore (dummy test value or field name, not a secret)
const PRODUCT = 'Masala Mix 300 g'
const SOAP = 'Neem soap 100 g'
const LABEL = 'Masala Mix front label'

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

const inDays = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10)

async function choose(page: Page, combobox: string, option: string | RegExp) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: typeof option === 'string' }).click()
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

/** A menu entry, and then its page: until the heading changes, the buttons on screen are the ones of the page before. */
async function open(page: Page, link: string | RegExp, heading: string = String(link)) {
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: link, exact: typeof link === 'string' }).click()
  await expect(page.getByRole('heading', { level: 1, name: heading, exact: true })).toBeVisible()
}

async function follow(page: Page, table: string, name: string) {
  await page.getByRole('table', { name: table }).getByRole('link', { name, exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name, exact: true })).toBeVisible()
}

async function openStock(page: Page) {
  await open(page, 'Stock on hand')
  await follow(page, 'Stock: Finished goods', PRODUCT)
}

const onHand = (page: Page) => page.locator('dt:text-is("On hand") + dd')

/** Types a path: in-app navigation, so a page that has no link for this user can still be asked for. */
const visit = (page: Page, path: string) =>
  page.evaluate((to) => {
    history.pushState({}, '', to)
    dispatchEvent(new PopStateEvent('popstate'))
  }, path)

test('@WB-1.4.4 J-8: products and stock, from the product to the alerts', async ({ page }) => {
  test.setTimeout(120_000)
  const api = await mockApi(page, { stockStaff: true, productJourney: true })
  await page.goto('/login')
  await signIn(page, USER.email, USER.password)

  // The company default: 6 % + 6 %.
  await open(page, 'Tax', 'Tax settings')
  await choose(page, 'Default rate', 'GST 12%')
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  await expect(page.getByText('Tax defaults saved.')).toBeVisible()

  // A Food product: its compliance fields are required; the MRP and HSN rules refuse before anything is sent.
  await open(page, 'Products')
  await page.getByRole('link', { name: 'New product' }).click()
  await page.getByLabel('Name', { exact: true }).fill(PRODUCT)
  await page.getByLabel('SKU').fill('MM-300')
  await choose(page, 'Category', 'Food > Spice mixes')
  await choose(page, 'Unit', 'pcs (Pieces)')
  await expect(page.getByText('Food safety (FSSAI)')).toBeVisible()
  await expect(page.getByText('Legal Metrology', { exact: true })).toBeVisible()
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
  await page.getByLabel('Add images').setInputFiles({ name: 'masala.png', mimeType: 'image/png', buffer: PIXEL_PNG })
  await expect(page.getByRole('img', { name: 'View 1 of the product' })).toBeVisible()
  await page.getByRole('button', { name: 'Create product' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Products' })).toBeVisible()

  // Two more from the file: the row without an HSN code is invalid until it is fixed.
  await page.getByRole('main').getByRole('link', { name: 'Import' }).click()
  await page.getByLabel('File', { exact: true }).setInputFiles(PRODUCTS_CSV)
  await page.getByRole('button', { name: 'Upload and check' }).click()
  await expect(page.getByText('2 rows: 1 valid, 1 invalid')).toBeVisible({ timeout: 15_000 })
  await page.getByRole('button', { name: 'Fix row 3' }).click()
  await page.getByRole('dialog').getByLabel('hsnCode').fill('3402')
  await page.getByRole('dialog').getByRole('button', { name: 'Save row' }).click()
  await expect(page.getByText('2 rows: 2 valid, 0 invalid')).toBeVisible()
  await page.getByRole('button', { name: 'Confirm import' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Import' }).click()
  await expect(page.getByText('Import completed.')).toBeVisible({ timeout: 15_000 })
  await page.getByRole('link', { name: 'Back to products' }).click()

  // One product gets its own rate; the default then changes to 9 % + 9 % and reaches only the products on the default.
  await follow(page, 'Products', SOAP)
  await page.getByRole('switch', { name: 'Use company default' }).click()
  await choose(page, 'Tax rate', /\b5%/)
  await page.getByRole('button', { name: /^Save/ }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Products' })).toBeVisible()
  await open(page, 'Tax', 'Tax settings')
  await choose(page, 'Default rate', 'GST 18%')
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Change rate' }).click()
  await expect(page.getByRole('alertdialog')).toHaveCount(0)
  await open(page, 'Products')
  await follow(page, 'Products', PRODUCT)
  await expect(page.getByLabel('IGST (%)')).toHaveValue('18')
  await open(page, 'Products')
  await follow(page, 'Products', SOAP)
  await expect(page.getByRole('switch', { name: 'Use company default' })).not.toBeChecked()
  await expect(page.getByLabel('IGST (%)')).toHaveValue('5')

  // Opening stock of two batches that expire 10 and 20 days ahead.
  await openStock(page)
  await page.getByRole('link', { name: 'Opening stock' }).click()
  for (const [line, number, quantity, days] of [
    [1, 'B-10', '60', 10],
    [2, 'B-20', '40', 20],
  ] as const) {
    if (line > 1) await page.getByRole('button', { name: 'Add line' }).click()
    const fields = page.getByRole('group', { name: `Line ${line}` })
    await fields.getByLabel('Batch number').fill(number)
    await fields.getByLabel('Quantity (pcs)').fill(quantity)
    await fields.getByLabel('Unit cost (₹)').fill('100')
    await fields.getByLabel('Expiry date').fill(inDays(days))
    await fields.getByLabel('Selling price (₹)').fill('95')
  }
  await page.getByRole('button', { name: 'Save opening stock' }).click()
  await expect(page.getByText('Opening stock saved. On hand: 100 pcs.')).toBeVisible()
  const batches = page.getByRole('table', { name: 'Batches, first to expire first' })
  await expect(batches.getByRole('row').nth(1)).toContainText('B-10')
  await expect(batches.getByRole('row').nth(2)).toContainText('B-20')
  await signOut(page)

  // A staff member who may only view products sees no create, edit or delete (REQ-001 AC 1 on Products, C-1).
  await signIn(page, RAVI.email, RAVI.password)
  await open(page, 'Products')
  await expect(page.getByRole('table', { name: 'Products' }).getByRole('link', { name: PRODUCT, exact: true })).toBeVisible()
  await expect(page.getByRole('link', { name: 'New product' })).toHaveCount(0)
  await expect(page.getByRole('link', { name: 'Import' })).toHaveCount(0)
  await expect(page.getByRole('link', { name: /^Edit/ })).toHaveCount(0)
  await follow(page, 'Products', PRODUCT)
  // Without view access to Categories and Units the product still opens read-only (UI-045); no control to change it.
  await expect(page.getByText('You can see this product but not change it.')).toBeVisible()
  await expect(page.getByLabel('Name', { exact: true })).toHaveValue(PRODUCT)
  await expect(page.getByLabel('Name', { exact: true })).toBeDisabled()
  await expect(page.getByRole('button', { name: 'Print labels' })).toBeVisible()
  await expect(page.getByRole('button', { name: /^(Create|Save|Delete)/ })).toHaveCount(0)
  await expect(page.getByLabel('Add images')).toHaveCount(0)
  await visit(page, '/products/new')
  await expect(page.getByText("You don't have access to this page.")).toBeVisible()

  // The same person reduces the stock by more than the approval value: it waits, and the stock does not change.
  await openStock(page)
  await page.getByRole('button', { name: 'Adjust' }).click()
  const adjust = page.getByRole('dialog', { name: 'Adjust stock' })
  await adjust.getByLabel('Quantity (pcs)').fill('55')
  await expect(adjust.getByRole('region', { name: 'Stock used' })).toContainText('B-10')
  await expect(adjust.getByRole('region', { name: 'Stock used' })).toContainText('Value: ₹5,500.00')
  await adjust.getByLabel('Reason').fill('Cartons damaged by water')
  await adjust.getByRole('button', { name: 'Save adjustment' }).click()
  await expect(page.getByText('Sent for approval; stock changes after the Company Admin approves.')).toBeVisible()
  await expect(onHand(page)).toHaveText('100 pcs')
  await signOut(page)

  // The Company Admin approves: the batch that expires first is used, and the ledger shows the adjustment.
  await signIn(page, USER.email, USER.password)
  await open(page, /^Approvals/, 'Approvals')
  await page.getByRole('button', { name: `Approve ${PRODUCT}` }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Approve' }).click()
  await expect(page.getByText(`Approved: ${PRODUCT}, reduce 55 pcs.`)).toBeVisible()
  await openStock(page)
  await expect(onHand(page)).toHaveText('45 pcs')
  await expect(batches.getByRole('row', { name: /^B-10/ }).getByRole('cell').nth(1)).toHaveText('5')
  await expect(batches.getByRole('row', { name: /^B-20/ }).getByRole('cell').nth(1)).toHaveText('40')
  await page.getByRole('tab', { name: 'Ledger' }).click()
  const newest = page.getByRole('table', { name: 'Movements, newest first' }).getByRole('row').nth(1)
  await expect(newest).toContainText('Adjustment')
  await expect(newest).toContainText('−55')

  // A minimum above the stock.
  await page.getByRole('button', { name: 'Minimum stock' }).click()
  await page.getByRole('dialog').getByLabel('Minimum (pcs)').fill('50')
  await page.getByRole('dialog').getByRole('button', { name: 'Save minimum' }).click()
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await expect(page.getByText('Below minimum')).toBeVisible()

  // A raw material bought at 50 and then at 60: the latest price, and the average by quantity.
  await open(page, 'Raw materials')
  await page.getByRole('button', { name: 'New raw material' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Code').fill('RM-COR')
  await dialog.getByLabel('Name').fill('Coriander seeds')
  await choose(page, 'Unit', /\(kg\)/)
  await dialog.getByRole('button', { name: 'Create raw material' }).click()
  await expect(dialog).toHaveCount(0)
  for (const [quantity, cost] of [
    ['10', '50'],
    ['30', '60'],
  ] as const) {
    await page.getByRole('button', { name: 'Stock in Coriander seeds' }).click()
    await dialog.getByLabel('Quantity (kg)').fill(quantity)
    await dialog.getByLabel('Unit cost (₹)').fill(cost)
    await dialog.getByRole('button', { name: 'Save stock in' }).click()
    await expect(dialog).toHaveCount(0)
  }
  await page.getByRole('button', { name: 'Price history of Coriander seeds' }).click()
  await expect(dialog.locator('dt:text-is("Latest price") + dd')).toContainText('₹60')
  await expect(dialog.locator('dt:text-is("Average price (by quantity)") + dd')).toContainText('₹57.5')
  await page.keyboard.press('Escape')
  await expect(dialog).toHaveCount(0)

  // Twenty misprinted labels.
  await open(page, 'Labels')
  await page.getByRole('link', { name: `Stock of ${LABEL}` }).click()
  await expect(page.getByRole('heading', { level: 1, name: LABEL })).toBeVisible()
  await page.getByRole('button', { name: 'Record wastage' }).click()
  await choose(page, 'Reason', 'Misprint')
  await dialog.getByLabel('Quantity (pcs)').fill('20')
  await dialog.getByRole('button', { name: 'Save wastage' }).click()
  await expect(page.getByText('Wastage recorded.')).toBeVisible()
  await expect(onHand(page)).toHaveText('980 pcs')

  // The daily alert job: one low-stock alert, expiry alerts for both batches, on the dashboard and the list.
  api.runAlertJob()
  await page.goto('/')
  const low = page.getByRole('region', { name: 'Low stock' }).getByRole('listitem').filter({ hasText: PRODUCT })
  await expect(low).toHaveCount(1)
  await expect(low).toContainText('45 on hand, minimum 50')
  const expiring = page.getByRole('region', { name: 'Expiring soon' }).getByRole('listitem').filter({ hasText: PRODUCT })
  await expect(expiring.filter({ hasText: '15-day alert' })).toHaveCount(1)
  await expect(expiring.filter({ hasText: '30-day alert' })).toHaveCount(1)
  await open(page, 'Alerts')
  await expect(page.getByRole('table', { name: 'Alerts, newest first' }).getByRole('row').filter({ hasText: PRODUCT })).toHaveCount(3)

  // The valuation at cost and at selling price.
  await open(page, 'Valuation')
  const value = page.getByRole('table', { name: 'Value by item' }).getByRole('row').filter({ hasText: PRODUCT })
  await expect(value).toContainText('₹4,500.00')
  await expect(value).toContainText('₹4,275.00')

  // Ten barcode labels.
  await open(page, 'Products')
  await page.getByRole('checkbox', { name: `Select ${PRODUCT}` }).click()
  await page.getByRole('button', { name: 'Print labels' }).click()
  await dialog.getByLabel(`Labels for ${PRODUCT}`).fill('10')
  const download = page.waitForEvent('download')
  await dialog.getByRole('button', { name: 'Print' }).click()
  expect((await download).suggestedFilename()).toMatch(/\.pdf$/)
  await expect(page.getByText('10 labels downloaded.')).toBeVisible()
  expect(api.labelPrints.map((print) => print.items.map((item) => item.count))).toEqual([[10]])
  await signOut(page)

  // The Super Admin's usage counts the active products (REQ-007 AC 2): the one made here and the two imported ones among them.
  await signIn(page, OWNER.email, OWNER.password)
  await open(page, 'Companies')
  await follow(page, 'Companies', 'Lakshmi Traders and Cold Storage with a long trading name')
  await page.getByRole('tab', { name: 'Usage' }).click()
  await expect(page.locator('dt:text-is("Products") + dd')).toHaveText('5')
})
