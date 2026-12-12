// Journey J-8 (UI-056, UI-T-057, TS-020 WB-1.4.4 step 1): products and stock against the real API, database and Mailpit,
// through the screens only, with the import file e2e/data/ph1-products.csv. It creates a plan, the global category "Food"
// when it is missing, a company and two users: THROWAWAY stack only.
// The daily alert job runs when the API starts, so the test starts and stops the API itself (as J-6 does).
// Needs: LIVE_SUPER_EMAIL, LIVE_PASSWORD (its seeded Super Admin), LIVE_MAILPIT, the admin app at LIVE_BASE proxying to
//   LIVE_API_URL, and LIVE_API_DLL (full path of the built Kalgee.Api.dll; it gets this shell's environment; no API may be
//   running yet).
// Run (from apps/admin, with the throwaway database, Mailpit and `npm run dev -- --port 5183` up):
//   npx playwright test -c playwright.live.config.ts products.live.spec.ts --project=chrome
import { spawn, type ChildProcess } from 'node:child_process'
import { randomBytes } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { dirname } from 'node:path'
import { fileURLToPath } from 'node:url'
import AxeBuilder from '@axe-core/playwright'
import { expect as baseExpect, test, type Browser, type Page } from '@playwright/test'

// A commit can take over a second on a slow Docker disk, and one save commits more than once: 5 s is too short here.
const expect = baseExpect.configure({ timeout: 20_000 })

const env = (name: string) => {
  const value = process.env[name]
  if (!value) throw new Error(`${name} is not set`)
  return value
}
test.skip(!process.env.LIVE_SUPER_EMAIL || !process.env.LIVE_API_DLL, 'needs a live throwaway stack (LIVE_* variables)')

const BASE = process.env.LIVE_BASE ?? 'http://localhost:5183'
const API = process.env.LIVE_API_URL ?? 'http://localhost:5000'
const RUN = randomBytes(3).toString('hex')
const COMPANY = `Products ${RUN}`
const PLAN = `Stock plan ${RUN}`
const ADMIN = 'Meera Demo'
const PRODUCT = 'Masala Mix 300 g'
const SOAP = 'Neem soap 100 g'
const LABEL = 'Masala Mix front label'
const PRODUCTS_CSV = fileURLToPath(new URL('../e2e/data/ph1-products.csv', import.meta.url))
const PIXEL_PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64')
const mail = (who: string) => `${who}-${RUN}@verify.example.test`
const phrase = () => `t-${randomBytes(18).toString('base64url')}`
const letters = (count: number) => Array.from(randomBytes(count), (byte) => String.fromCharCode(65 + (byte % 26))).join('')
const inDays = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10)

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

/** Appends the GSTIN check character to the first 14 characters. */
const completeGstin = (body: string) => {
  const chars = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ'
  const sum = [...body].reduce((total, c, i) => {
    const product = chars.indexOf(c) * (i % 2 ? 2 : 1)
    return total + Math.floor(product / 36) + (product % 36)
  }, 0)
  return body + chars[(36 - (sum % 36)) % 36]
}

let api: ChildProcess | undefined

async function stopApi() {
  const running = api
  api = undefined
  if (!running || running.exitCode !== null) return
  const exited = new Promise((resolve) => running.once('exit', resolve))
  running.kill()
  await exited
}

const healthy = () => fetch(`${API}/health`).then((r) => r.ok, () => false)

async function startApi() {
  expect(await healthy(), `another API already answers at ${API}; stop it first`).toBe(false)
  const dll = env('LIVE_API_DLL')
  api = spawn('dotnet', [dll], { cwd: dirname(dll), env: { ...process.env, ASPNETCORE_URLS: API, ASPNETCORE_ENVIRONMENT: 'Development' }, stdio: 'ignore' })
  await expect.poll(healthy, { timeout: 60_000, message: 'the API did not become healthy' }).toBe(true)
}

test.afterAll(stopApi)

// One client address per browser: the API trusts X-Forwarded-For from the loopback dev proxy (rate limits are per address).
let address = 0
const failures: string[] = []
async function device(browser: Browser) {
  const context = await browser.newContext({ baseURL: BASE, acceptDownloads: true, extraHTTPHeaders: { 'X-Forwarded-For': `10.80.${process.pid % 200}.${++address}` } })
  const page = await context.newPage()
  page.on('response', (r) => {
    const path = new URL(r.url()).pathname
    if (path.startsWith('/v1/') && r.status() >= 500) failures.push(`${r.status()} ${path}`)
  })
  return { context, page }
}

async function signIn(page: Page, identifier: string, password: string) {
  await page.getByLabel('Email or mobile number').fill(identifier)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
}

/** Opens the invite mail of the address and sets the first password. */
async function acceptInvite(page: Page, to: string, password: string) {
  const mailpit = env('LIVE_MAILPIT')
  let link = ''
  await expect
    .poll(
      async () => {
        const found = (await (await fetch(`${mailpit}/api/v1/search?query=${encodeURIComponent(`to:${to}`)}`)).json()) as { messages: { ID: string }[] }
        for (const { ID } of found.messages) {
          const message = (await (await fetch(`${mailpit}/api/v1/message/${ID}`)).json()) as { Text: string }
          link = /https?:\/\/\S+\/reset-password\?token=[A-Za-z0-9_%-]+/.exec(message.Text)?.[0] ?? ''
          if (link) return true
        }
        return false
      },
      { timeout: 20_000 },
    )
    .toBe(true)
  await page.goto(link)
  await page.getByLabel('New password', { exact: true }).fill(password)
  await page.getByLabel('Confirm new password').fill(password)
  await page.getByRole('button', { name: 'Set password' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
}

async function scan(page: Page, state: string) {
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  await page.waitForTimeout(400)
  const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze()
  expect(result.violations.map((v) => `${state}: ${v.id} (${v.impact})`)).toEqual([])
}

const menu = (page: Page) => page.getByRole('navigation', { name: 'Main' })

/** A menu entry, and then its page: until the heading changes, the buttons on screen are the ones of the page before. */
async function open(page: Page, link: string | RegExp, heading: string = String(link)) {
  await menu(page).getByRole('link', { name: link, exact: typeof link === 'string' }).click()
  await expect(page.getByRole('heading', { level: 1, name: heading, exact: true })).toBeVisible()
  await expect(page.getByRole('status', { name: /^Loading/ })).toHaveCount(0)
}

async function follow(page: Page, table: string, name: string) {
  await page.getByRole('table', { name: table }).getByRole('link', { name, exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name, exact: true })).toBeVisible()
}

async function choose(page: Page, combobox: string, option: string | RegExp) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: typeof option === 'string' }).click()
}

async function openStock(page: Page) {
  await open(page, 'Stock on hand')
  await follow(page, 'Stock: Finished goods', PRODUCT)
}

const onHand = (page: Page) => page.locator('dt:text-is("On hand") + dd')

test('@WB-1.4.4 J-8: products and stock, from the product to the alerts', async ({ browser }) => {
  test.setTimeout(8 * 60_000)
  const adminEmail = mail('meera')
  const staffEmail = mail('ravi')
  const adminPhrase = phrase()
  const staffPhrase = phrase()
  const gstin = completeGstin(`24${letters(5)}${String(randomBytes(2).readUInt16BE() % 10000).padStart(4, '0')}Z1Z`)
  await startApi()

  // The Super Admin: a plan with the stock modules, the company, its Company Admin, the global category and the assignment.
  const owner = await device(browser)
  await owner.page.goto('/login')
  await signIn(owner.page, env('LIVE_SUPER_EMAIL'), env('LIVE_PASSWORD'))
  await open(owner.page, 'Plans')
  await owner.page.getByRole('link', { name: 'New plan' }).click()
  await owner.page.getByLabel('Plan name', { exact: true }).fill(PLAN)
  const monthly = owner.page.getByRole('group', { name: 'Monthly' })
  await monthly.getByLabel('Price (INR)').fill('999')
  await monthly.getByLabel('Staff limit').fill('5')
  for (const module of ['Staff', 'Roles', 'Categories', 'Brands', 'Units', 'Suppliers', 'Tax', 'Products', 'Stock', 'Raw materials', 'Packing items', 'Labels', 'Alerts']) {
    await monthly.getByRole('checkbox', { name: module, exact: true }).click()
  }
  await owner.page.getByRole('button', { name: 'Create plan' }).click()
  await expect(owner.page.getByRole('link', { name: PLAN, exact: true })).toBeVisible()
  await open(owner.page, 'Companies')
  await owner.page.getByRole('link', { name: 'New company' }).click()
  await owner.page.getByLabel('Company name').fill(COMPANY)
  await owner.page.getByLabel('GSTIN').fill(gstin)
  await owner.page.getByLabel('Address line 1').fill('18 Sample Street')
  await owner.page.getByLabel('City').fill('Ahmedabad')
  await owner.page.getByLabel('Pincode').fill('380001')
  await owner.page.getByLabel('Contact email').fill('office@verify.example.test')
  await owner.page.getByLabel('Contact phone').fill('+91 79 4000 0000')
  await owner.page.getByRole('button', { name: 'Create company' }).click()
  await expect(owner.page.getByRole('heading', { name: COMPANY, level: 1 })).toBeVisible()
  await owner.page.getByRole('tab', { name: 'Company Admin' }).click()
  await owner.page.getByRole('button', { name: 'Create Admin' }).click()
  await owner.page.getByLabel('Full name').fill(ADMIN)
  await owner.page.getByLabel('Email').fill(adminEmail)
  await choose(owner.page, 'Admin role', 'Company Admin – full')
  await owner.page.getByRole('button', { name: 'Create Admin' }).click()
  await expect(owner.page.getByRole('button', { name: 'Reset credentials' })).toBeVisible()
  await open(owner.page, 'Global categories')
  await expect(owner.page.getByRole('button', { name: 'New category' })).toBeEnabled()
  if ((await owner.page.getByRole('button', { name: 'Edit Food', exact: true }).count()) === 0) {
    await owner.page.getByRole('button', { name: 'New category' }).click()
    await owner.page.getByRole('dialog').getByLabel('Name').fill('Food')
    await choose(owner.page, 'Compliance profile', 'Food (FSSAI)')
    await owner.page.getByRole('dialog').getByRole('button', { name: 'Create category' }).click()
    await expect(owner.page.getByRole('button', { name: 'Edit Food', exact: true })).toBeVisible()
  }
  await open(owner.page, 'Companies')
  await owner.page.getByRole('link', { name: COMPANY }).click()
  await owner.page.getByRole('tab', { name: 'Subscription' }).click()
  await owner.page.getByRole('button', { name: 'Assign plan' }).click()
  await choose(owner.page, 'Plan', PLAN)
  await owner.page.getByRole('dialog').getByLabel('Reason').fill('First plan')
  await owner.page.getByRole('dialog').getByRole('button', { name: 'Assign plan' }).click()
  await expect(owner.page.getByRole('dialog')).toHaveCount(0)

  // The Company Admin: units, categories and the default tax of 6 % + 6 %.
  const admin = await device(browser)
  const page = admin.page
  const dialog = page.getByRole('dialog')
  await acceptInvite(page, adminEmail, adminPhrase)
  await signIn(page, adminEmail, adminPhrase)
  await open(page, 'Units')
  for (const [code, name, decimals] of [
    ['pcs', 'Pieces', '0'],
    ['kg', 'Kilogram', '3'],
  ] as const) {
    await page.getByRole('button', { name: 'New unit' }).first().click()
    await dialog.getByLabel('Code').fill(code)
    await dialog.getByLabel('Name').fill(name)
    await choose(page, 'Decimals', decimals)
    await dialog.getByRole('button', { name: /^(Create|Save)/ }).click()
    await expect(dialog).toHaveCount(0)
  }
  await open(page, 'Categories')
  for (const [name, parent, profile] of [
    ['Spice mixes', 'Food (global)', undefined],
    ['Home care', undefined, /^Other/],
  ] as const) {
    await page.getByRole('button', { name: 'New category' }).first().click()
    await dialog.getByLabel('Name').fill(name)
    if (parent) await choose(page, 'Parent category', parent)
    if (profile) await choose(page, 'Compliance profile', profile)
    await dialog.getByRole('button', { name: 'Create category' }).click()
    await expect(dialog).toHaveCount(0)
  }
  await open(page, 'Tax', 'Tax settings')
  await choose(page, 'Default rate', 'GST 12%')
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  await expect(page.getByText('Tax defaults saved.')).toBeVisible()

  // A Food product with an image; the MRP and HSN rules refuse first.
  await open(page, 'Products')
  await page.getByRole('link', { name: 'New product' }).first().click()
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
  await page.getByLabel('Selling price').fill('95')
  await page.getByLabel('HSN code').fill('2106')
  await choose(page, 'Vegetarian or non-vegetarian', 'Vegetarian')
  for (const [label, value] of FOOD) await page.getByLabel(label).fill(value)
  await page.getByLabel('Add images').setInputFiles({ name: 'masala.png', mimeType: 'image/png', buffer: PIXEL_PNG })
  await expect(page.getByRole('img', { name: 'View 1 of the product' })).toBeVisible()
  await page.getByRole('button', { name: 'Create product' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Products' })).toBeVisible()

  // Two more from the file: the row without an HSN code is invalid until it is fixed.
  // The empty-list Import button can still be there while the new list loads.
  await page.getByRole('main').getByRole('link', { name: 'Import' }).first().click()
  await page.getByLabel('File', { exact: true }).setInputFiles(PRODUCTS_CSV)
  await page.getByRole('button', { name: 'Upload and check' }).click()
  await expect(page.getByText('2 rows: 1 valid, 1 invalid')).toBeVisible({ timeout: 30_000 })
  await page.getByRole('button', { name: 'Fix row 3' }).click()
  await dialog.getByLabel('hsnCode').fill('3402')
  await dialog.getByRole('button', { name: 'Save row' }).click()
  await expect(page.getByText('2 rows: 2 valid, 0 invalid')).toBeVisible()
  await page.getByRole('button', { name: 'Confirm import' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Import' }).click()
  await expect(page.getByText('Import completed.')).toBeVisible({ timeout: 30_000 })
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
  await expect(page.getByLabel('IGST (%)')).toHaveValue('5')
  await scan(page, 'product form')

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

  // A staff member with view on products and view and edit on stock.
  await open(page, 'Roles')
  await page.getByRole('link', { name: 'Add role' }).click()
  await page.getByLabel('Name').fill('Store keeper')
  for (const grant of ['Products: View', 'Stock: View', 'Stock: Edit']) await page.getByRole('checkbox', { name: grant }).click()
  await page.getByRole('button', { name: 'Save role' }).click()
  await expect(page.getByRole('link', { name: 'Store keeper', exact: true })).toBeVisible()
  await open(page, 'Staff')
  await page.getByRole('link', { name: 'Add staff' }).click()
  await page.getByLabel('Full name').fill('Ravi Demo')
  await page.getByLabel('Email').fill(staffEmail)
  await page.getByRole('checkbox', { name: 'Store keeper' }).click()
  await page.getByRole('button', { name: 'Add staff member' }).click()
  await expect(page.getByRole('row', { name: /Ravi Demo/ })).toContainText('Invitation sent')

  const staff = await device(browser)
  await acceptInvite(staff.page, staffEmail, staffPhrase)
  await signIn(staff.page, staffEmail, staffPhrase)
  await open(staff.page, 'Products')
  await expect(staff.page.getByRole('link', { name: 'New product' })).toHaveCount(0)
  await expect(staff.page.getByRole('link', { name: 'Import' })).toHaveCount(0)
  await expect(staff.page.getByRole('link', { name: /^Edit/ })).toHaveCount(0)
  await follow(staff.page, 'Products', PRODUCT)
  // Without view access to Categories and Units the product page only says so (UI-045).
  await expect(staff.page.getByText('Ask your admin to give you view access to Categories and Units.')).toBeVisible()
  await expect(staff.page.getByRole('button', { name: /^(Create|Save|Delete)/ })).toHaveCount(0)
  await openStock(staff.page)
  await staff.page.getByRole('button', { name: 'Adjust' }).click()
  const adjust = staff.page.getByRole('dialog', { name: 'Adjust stock' })
  await adjust.getByLabel('Quantity (pcs)').fill('55')
  await expect(adjust.getByRole('region', { name: 'Stock used' })).toContainText('B-10')
  await adjust.getByLabel('Reason').fill('Cartons damaged by water')
  await adjust.getByRole('button', { name: 'Save adjustment' }).click()
  await expect(staff.page.getByText('Sent for approval; stock changes after the Company Admin approves.')).toBeVisible()
  await expect(onHand(staff.page)).toHaveText('100 pcs')
  await staff.context.close()

  // The Company Admin approves it.
  await open(page, /^Approvals/, 'Approvals')
  await page.getByRole('button', { name: `Approve ${PRODUCT}` }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Approve' }).click()
  await expect(page.getByText(`Approved: ${PRODUCT}, reduce 55 pcs.`)).toBeVisible()
  await openStock(page)
  await expect(onHand(page)).toHaveText('45 pcs')
  const batches = page.getByRole('table', { name: 'Batches, first to expire first' })
  await expect(batches.getByRole('row', { name: /^B-10/ }).getByRole('cell').nth(1)).toHaveText('5')
  await expect(batches.getByRole('row', { name: /^B-20/ }).getByRole('cell').nth(1)).toHaveText('40')
  await page.getByRole('tab', { name: 'Ledger' }).click()
  await expect(page.getByRole('table', { name: 'Movements, newest first' }).getByRole('row').nth(1)).toContainText('−55')
  await page.getByRole('button', { name: 'Minimum stock' }).click()
  await dialog.getByLabel('Minimum (pcs)').fill('50')
  await dialog.getByRole('button', { name: 'Save minimum' }).click()
  await expect(dialog).toHaveCount(0)

  // A raw material bought at 50 and then at 60.
  await open(page, 'Raw materials')
  await page.getByRole('button', { name: 'New raw material' }).click()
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
  await scan(page, 'price history')
  await page.keyboard.press('Escape')

  // A label of the product, 1,000 in stock, 20 of them misprinted.
  await open(page, 'Labels')
  await page.getByRole('button', { name: /^(New label|Add the first label)$/ }).first().click()
  await dialog.getByLabel('Name').fill(LABEL)
  await choose(page, 'Product', new RegExp(PRODUCT))
  await dialog.getByLabel('Size').fill('50 x 25 mm')
  await dialog.getByLabel('Language').fill('English')
  await choose(page, 'Unit', /\(pcs\)/)
  await dialog.getByRole('button', { name: 'Create label' }).click()
  await expect(dialog).toHaveCount(0)
  await page.getByRole('button', { name: `Stock in ${LABEL}` }).click()
  await dialog.getByLabel('Quantity (pcs)').fill('1000')
  await dialog.getByLabel('Unit cost (₹)').fill('0.4')
  await dialog.getByRole('button', { name: 'Save stock in' }).click()
  await expect(dialog).toHaveCount(0)
  await page.getByRole('link', { name: `Stock of ${LABEL}` }).click()
  await page.getByRole('button', { name: 'Record wastage' }).click()
  await choose(page, 'Reason', 'Misprint')
  await dialog.getByLabel('Quantity (pcs)').fill('20')
  await dialog.getByRole('button', { name: 'Save wastage' }).click()
  await expect(onHand(page)).toHaveText('980 pcs')

  // The daily alert job runs as the API starts again.
  await stopApi()
  await startApi()
  await expect
    .poll(
      async () => {
        await page.goto('/')
        const found = page.getByRole('region', { name: 'Low stock' }).getByRole('listitem').filter({ hasText: PRODUCT })
        // count() does not wait: give the dashboard time to load before counting.
        return found.first().waitFor({ timeout: 5_000 }).then(() => found.count(), () => 0)
      },
      { timeout: 60_000, intervals: [3_000] },
    )
    .toBe(1)
  const expiring = page.getByRole('region', { name: 'Expiring soon' }).getByRole('listitem').filter({ hasText: PRODUCT })
  await expect(expiring.filter({ hasText: '15-day alert' })).toHaveCount(1)
  await expect(page.getByRole('button', { name: /^Notifications, \d+ unread$/ })).toBeVisible()
  await scan(page, 'dashboard with alerts')

  await open(page, 'Valuation')
  const value = page.getByRole('table', { name: 'Value by item' }).getByRole('row').filter({ hasText: PRODUCT }).filter({ hasText: 'Finished' })
  await expect(value).toContainText('₹4,500.00')
  await expect(value).toContainText('₹4,275.00')
  await scan(page, 'valuation')

  // Ten barcode labels: the PDF comes from the server.
  await open(page, 'Products')
  await page.getByRole('checkbox', { name: `Select ${PRODUCT}` }).click()
  await page.getByRole('button', { name: 'Print labels' }).click()
  await expect(dialog.getByRole('img', { name: `Code on the label of ${PRODUCT}` })).toBeVisible()
  await dialog.getByLabel(`Labels for ${PRODUCT}`).fill('10')
  await scan(page, 'print labels')
  // Chrome hands over the body of this request only when it is intercepted; it goes on to the server unchanged.
  let sent: unknown
  await page.route('**/v1/barcode-labels/pdf', (route) => {
    sent = route.request().postDataJSON()
    return route.continue()
  })
  const download = page.waitForEvent('download')
  await dialog.getByRole('button', { name: 'Print' }).click()
  const file = await download
  expect(sent).toMatchObject({ items: [{ count: 10 }] })
  expect(file.suggestedFilename()).toMatch(/^labels-\d{8}\.pdf$/)
  expect(readFileSync(await file.path()).subarray(0, 5).toString()).toBe('%PDF-')
  await admin.context.close()

  // The Super Admin sees the real product count (REQ-007 AC 2).
  await open(owner.page, 'Companies')
  await owner.page.getByRole('link', { name: COMPANY }).click()
  await owner.page.getByRole('tab', { name: 'Usage' }).click()
  await expect(owner.page.locator('dt:text-is("Products") + dd')).toHaveText('3')
  await owner.context.close()
  expect(failures).toEqual([])
})
