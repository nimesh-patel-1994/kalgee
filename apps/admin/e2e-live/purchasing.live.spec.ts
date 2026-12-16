// Journey J-9 (UI-073, UI-T-098, TS-029 WB-2.1.5): purchasing against the real API, database and Mailpit, through the screens only:
// low-stock alert -> Create PO -> submit above the approval value -> Company Admin approves -> receive 60 then 40 -> bill on the first
// receipt at a higher rate -> direct bill -> partial payment -> advance settled -> return of 5 -> ledger, ageing and bill PDF;
// a second company sees none of it. It creates a plan, two companies and their users: THROWAWAY stack only.
// The daily alert job runs when the API starts, so the test starts and stops the API itself (as J-8 does).
// Needs: LIVE_SUPER_EMAIL, LIVE_PASSWORD (its seeded Super Admin), LIVE_MAILPIT, the admin app at LIVE_BASE proxying to
//   LIVE_API_URL, and LIVE_API_DLL (full path of the built Kalgee.Api.dll; it gets this shell's environment; no API may be
//   running yet).
// Run (from apps/admin, with the throwaway database, Mailpit and `npm run dev -- --port 5183` up):
//   npx playwright test -c playwright.live.config.ts purchasing.live.spec.ts --project=chrome
import { spawn, type ChildProcess } from 'node:child_process'
import { randomBytes } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { dirname } from 'node:path'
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
const PLAN = `Purchasing plan ${RUN}`
const COMPANY = `Buyers ${RUN}`
const OTHER = `Others ${RUN}`
const SUPPLIER = 'Banyan Packaging Works'
const MATERIAL = 'Turmeric powder'
const PIXEL_PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64')
const mail = (who: string) => `${who}-${RUN}@verify.example.test`
const phrase = () => `t-${randomBytes(18).toString('base64url')}`
const letters = (count: number) => Array.from(randomBytes(count), (byte) => String.fromCharCode(65 + (byte % 26))).join('')
const money = (value: number) => `₹${value.toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`

// Document numbers carry the financial year (April to March): 2026-12 is 2627.
const year = (() => {
  const now = new Date()
  const start = (now.getMonth() >= 3 ? now.getFullYear() : now.getFullYear() - 1) % 100
  return `${String(start).padStart(2, '0')}${String(start + 1).padStart(2, '0')}`
})()
const doc = (prefix: string, n: number) => `${prefix}/${year}/${String(n).padStart(5, '0')}`

/** Appends the GSTIN check character to the first 14 characters. */
const completeGstin = (body: string) => {
  const chars = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ'
  const sum = [...body].reduce((total, c, i) => {
    const product = chars.indexOf(c) * (i % 2 ? 2 : 1)
    return total + Math.floor(product / 36) + (product % 36)
  }, 0)
  return body + chars[(36 - (sum % 36)) % 36]
}
const gstin = () => completeGstin(`24${letters(5)}${String(randomBytes(2).readUInt16BE() % 10000).padStart(4, '0')}Z1Z`)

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
test.use({ actionTimeout: 30_000 })

// A failed journey leaves a picture of every open window, because the page of the failing step is not the test's own.
const open_: Page[] = []
test.afterEach(async (_fixtures, info) => {
  if (info.status === info.expectedStatus) return
  for (const [i, p] of open_.entries()) await p.screenshot({ path: info.outputPath(`window-${i}.png`), fullPage: true }).catch(() => undefined)
})

// One client address per browser: the API trusts X-Forwarded-For from the loopback dev proxy (rate limits are per address).
let address = 0
const failures: string[] = []
async function device(browser: Browser) {
  const context = await browser.newContext({ baseURL: BASE, acceptDownloads: true, extraHTTPHeaders: { 'X-Forwarded-For': `10.90.${process.pid % 200}.${++address}` } })
  const page = await context.newPage()
  open_.push(page)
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
  expect(result.violations.map((v) => `${state}: ${v.id} (${v.impact}) ${JSON.stringify(v.nodes.map((n) => [n.target, n.any[0]?.message]))}`)).toEqual([])
}

const menu = (page: Page) => page.getByRole('navigation', { name: 'Main' })

/** A menu entry, and then its page: until the heading changes, the buttons on screen are the ones of the page before. */
async function open(page: Page, link: string | RegExp, heading: string = String(link)) {
  await menu(page).getByRole('link', { name: link, exact: typeof link === 'string' }).click()
  await expect(page.getByRole('heading', { level: 1, name: heading, exact: true })).toBeVisible()
  await expect(page.getByRole('status', { name: /^Loading/ })).toHaveCount(0)
}

const heading = (page: Page, name: string) => expect(page.getByRole('heading', { level: 1, name, exact: true })).toBeVisible()

async function choose(page: Page, combobox: string | RegExp, option: string | RegExp) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: typeof option === 'string' }).click()
}

const outstanding = (page: Page, amount: string) => expect(page.getByText('Outstanding', { exact: true }).locator('xpath=following-sibling::dd[1]')).toHaveText(amount)

/** The Super Admin creates a company with its Company Admin and assigns the plan. */
async function createCompany(page: Page, name: string, adminName: string, adminEmail: string) {
  await open(page, 'Companies')
  await page.getByRole('link', { name: 'New company' }).click()
  await page.getByLabel('Company name').fill(name)
  await page.getByLabel('GSTIN').fill(gstin())
  await page.getByLabel('Address line 1').fill('18 Sample Street')
  await page.getByLabel('City').fill('Ahmedabad')
  await page.getByLabel('Pincode').fill('380001')
  await page.getByLabel('Contact email').fill('office@verify.example.test')
  await page.getByLabel('Contact phone').fill('+91 79 4000 0000')
  await page.getByRole('button', { name: 'Create company' }).click()
  await expect(page.getByRole('heading', { name, level: 1 })).toBeVisible()
  await page.getByRole('tab', { name: 'Company Admin' }).click()
  await page.getByRole('button', { name: 'Create Admin' }).click()
  await page.getByLabel('Full name').fill(adminName)
  await page.getByLabel('Email').fill(adminEmail)
  await choose(page, 'Admin role', 'Company Admin – full')
  await page.getByRole('button', { name: 'Create Admin' }).click()
  await expect(page.getByRole('button', { name: 'Reset credentials' })).toBeVisible()
  await page.getByRole('tab', { name: 'Subscription' }).click()
  await page.getByRole('button', { name: 'Assign plan' }).click()
  await choose(page, 'Plan', PLAN)
  await page.getByRole('dialog').getByLabel('Reason').fill('First plan')
  await page.getByRole('dialog').getByRole('button', { name: 'Assign plan' }).click()
  await expect(page.getByRole('dialog')).toHaveCount(0)
}

test('@WB-2.1.5 J-9: purchasing, from the low-stock alert to the supplier ledger', async ({ browser }) => {
  test.setTimeout(10 * 60_000)
  const adminEmail = mail('meera')
  const buyerEmail = mail('ravi')
  const otherEmail = mail('omar')
  const adminPhrase = phrase()
  const buyerPhrase = phrase()
  const otherPhrase = phrase()
  const PO = doc('PO', 1)
  await startApi()

  // The Super Admin: a plan with the purchasing modules and two companies.
  const owner = await device(browser)
  await owner.page.goto('/login')
  await signIn(owner.page, env('LIVE_SUPER_EMAIL'), env('LIVE_PASSWORD'))
  await open(owner.page, 'Plans')
  await owner.page.getByRole('link', { name: 'New plan' }).click()
  await owner.page.getByLabel('Plan name', { exact: true }).fill(PLAN)
  const monthly = owner.page.getByRole('group', { name: 'Monthly' })
  await monthly.getByLabel('Price (INR)').fill('999')
  await monthly.getByLabel('Staff limit').fill('5')
  for (const module of ['Staff', 'Roles', 'Units', 'Suppliers', 'Tax', 'Stock', 'Raw materials', 'Alerts', 'Purchase orders', 'Goods receipts', 'Purchase bills', 'Purchase returns', 'Supplier payments']) {
    await monthly.getByRole('checkbox', { name: module, exact: true }).click()
  }
  await owner.page.getByRole('button', { name: 'Create plan' }).click()
  await expect(owner.page.getByRole('link', { name: PLAN, exact: true })).toBeVisible()
  await createCompany(owner.page, COMPANY, 'Meera Demo', adminEmail)
  await createCompany(owner.page, OTHER, 'Omar Demo', otherEmail)
  await owner.context.close()

  // The Company Admin: unit, supplier, raw material with a default supplier, a buyer role and staff user.
  const admin = await device(browser)
  const page = admin.page
  const dialog = page.getByRole('dialog')
  await acceptInvite(page, adminEmail, adminPhrase)
  await signIn(page, adminEmail, adminPhrase)
  await open(page, 'Units')
  await page.getByRole('button', { name: 'New unit' }).first().click()
  await dialog.getByLabel('Code').fill('kg')
  await dialog.getByLabel('Name').fill('Kilogram')
  await choose(page, 'Decimals', '3')
  await dialog.getByRole('button', { name: /^(Create|Save)/ }).click()
  await expect(dialog).toHaveCount(0)
  await open(page, 'Suppliers')
  await page.getByRole('link', { name: 'Add supplier' }).first().click()
  await page.getByLabel('Name', { exact: true }).fill(SUPPLIER)
  await choose(page, 'State', 'Gujarat')
  await page.getByRole('button', { name: 'Create supplier' }).click()
  await expect(page.getByRole('link', { name: SUPPLIER, exact: true })).toBeVisible()
  await open(page, 'Raw materials')
  await page.getByRole('button', { name: 'New raw material' }).click()
  await dialog.getByLabel('Code').fill('RM-TUR')
  await dialog.getByLabel('Name').fill(MATERIAL)
  await choose(page, 'Unit', /\(kg\)/)
  await choose(page, 'Default supplier', SUPPLIER)
  await dialog.getByRole('button', { name: 'Create raw material' }).click()
  await expect(dialog).toHaveCount(0)
  // 10 kg in stock against a minimum of 50: the alert job finds it as the API starts again.
  await page.getByRole('button', { name: `Stock in ${MATERIAL}` }).click()
  await dialog.getByLabel('Quantity (kg)').fill('10')
  await dialog.getByLabel('Unit cost (₹)').fill('200')
  await dialog.getByRole('button', { name: 'Save stock in' }).click()
  await expect(dialog).toHaveCount(0)
  await page.getByRole('link', { name: `Stock of ${MATERIAL}` }).click()
  await page.getByRole('button', { name: 'Minimum stock' }).click()
  await dialog.getByLabel('Minimum (kg)').fill('50')
  await dialog.getByLabel('Reorder quantity (kg)').fill('100')
  await dialog.getByRole('button', { name: 'Save minimum' }).click()
  await expect(dialog).toHaveCount(0)
  await open(page, 'Roles')
  await page.getByRole('link', { name: 'Add role' }).click()
  await page.getByLabel('Name').fill('Buyer')
  for (const grant of ['Alerts: View', 'Purchase orders: View', 'Purchase orders: Create', 'Purchase orders: Edit', 'Suppliers: View', 'Raw materials: View', 'Tax: View', 'Stock: View']) {
    await page.getByRole('checkbox', { name: grant }).click()
  }
  await page.getByRole('button', { name: 'Save role' }).click()
  await expect(page.getByRole('link', { name: 'Buyer', exact: true })).toBeVisible()
  await open(page, 'Staff')
  await page.getByRole('link', { name: 'Add staff' }).click()
  await page.getByLabel('Full name').fill('Ravi Demo')
  await page.getByLabel('Email').fill(buyerEmail)
  await page.getByRole('checkbox', { name: 'Buyer' }).click()
  await page.getByRole('button', { name: 'Add staff member' }).click()
  await expect(page.getByRole('row', { name: /Ravi Demo/ })).toContainText('Invitation sent')

  // The order form lists items through the stock API, so the buyer role needs Stock: View (the mocked role in e2e/mock-access.ts lacks it).
  // The invite mail waits in the API's memory until it is sent, so the buyer accepts it before the API stops.
  const buyer = await device(browser)
  const staff = buyer.page
  await acceptInvite(staff, buyerEmail, buyerPhrase)

  // The alert job runs as the API starts again.
  await stopApi()
  await startApi()

  // The buyer: the low-stock alert becomes a draft order; above the approval value it waits.
  await staff.goto('/login')
  await signIn(staff, buyerEmail, buyerPhrase)
  await menu(staff).getByRole('link', { name: 'Alerts' }).click()
  const create = staff.getByRole('button', { name: `Create PO for ${MATERIAL}` })
  await expect
    .poll(async () => {
      await staff.reload()
      return create.waitFor({ timeout: 5_000 }).then(() => true, () => false)
    }, { timeout: 60_000, intervals: [3_000] })
    .toBe(true)
  await create.click()
  await heading(staff, PO)
  await staff.getByRole('button', { name: 'Edit' }).click()
  await staff.getByLabel(/^Quantity/).fill('100')
  await staff.getByLabel(/^Rate/).fill('220')
  await staff.getByRole('button', { name: 'Save draft' }).click()
  await staff.getByRole('button', { name: 'Submit' }).click()
  await expect(staff.getByText('Waiting for approval')).toBeVisible()
  await scan(staff, 'order waiting for approval')
  await buyer.context.close()

  // The Company Admin approves it.
  await open(page, /^Approvals/, 'Approvals')
  await page.getByRole('tab', { name: 'Purchase orders' }).click()
  await scan(page, 'purchase order approvals')
  await page.getByRole('button', { name: `Approve ${PO}` }).click()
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
  await open(page, 'Purchase orders')
  await page.getByRole('link', { name: PO }).click()
  await heading(page, PO)
  const orderUrl = page.url()
  await receive('60', true)
  await heading(page, doc('GRN', 1))
  await expect(page.getByRole('list', { name: 'Delivery photos' }).getByRole('listitem')).toHaveCount(1)
  await page.getByRole('link', { name: PO }).click()
  await expect(page.getByText('Partly received')).toBeVisible()
  await scan(page, 'partly received order')
  await receive('40', false)
  await heading(page, doc('GRN', 2))
  await page.getByRole('link', { name: PO }).click()
  await expect(page.getByText('Closed', { exact: true })).toBeVisible()
  await scan(page, 'closed order')

  // The bill on the first receipt, at a higher rate than the order; then a direct bill of 30 units at 100.
  await open(page, 'Goods receipts')
  await page.getByRole('link', { name: doc('GRN', 1) }).click()
  await page.getByRole('link', { name: 'Create bill' }).click()
  await heading(page, 'New purchase bill')
  await expect(page.getByLabel(/^Quantity/)).toHaveValue('60')
  await scan(page, 'bill on a receipt')
  await page.getByLabel(/^Rate/).fill('240')
  await choose(page, /^GST rate$/, '0 %')
  await page.getByLabel('Supplier bill number').fill('BPW/301')
  await page.getByRole('button', { name: 'Save bill' }).click()
  await heading(page, doc('PB', 1))
  await outstanding(page, money(14_400))
  await open(page, 'Purchase bills')
  await page.getByRole('link', { name: 'New bill' }).click()
  await heading(page, 'New purchase bill')
  await choose(page, /^Supplier/, SUPPLIER)
  await page.getByLabel('Supplier bill number').fill('BPW/302')
  await choose(page, /^Item/, new RegExp(`^${MATERIAL}`))
  await page.getByLabel(/^Quantity/).fill('30')
  await page.getByLabel(/^Rate/).fill('100')
  await choose(page, /^GST rate$/, '0 %')
  await page.getByRole('button', { name: 'Save bill' }).click()
  await heading(page, doc('PB', 2))
  await outstanding(page, money(3_000))

  // A partial payment of 6,000 against the first bill; an advance of 5,000, of which 3,000 settles the second bill.
  const pay = async (amount: string, mode: string) => {
    await open(page, 'Supplier payments')
    await page.getByRole('button', { name: 'Record payment' }).click()
    await choose(page, /^Supplier/, SUPPLIER)
    await page.getByLabel(/^Amount \(₹\)/).fill(amount)
    await choose(page, /^Mode/, mode)
  }
  await pay('6000', 'UPI')
  await page.getByLabel(`Amount for ${doc('PB', 1)}`).fill('6000')
  await expect(page.getByText('Nothing left over')).toBeVisible()
  await scan(page, 'payment form with an allocation')
  await page.getByRole('button', { name: 'Save payment' }).click()
  await heading(page, doc('PAY', 1))
  await pay('5000', 'Bank')
  await expect(page.getByText('Advance after saving: ₹5,000.00 (estimate)')).toBeVisible()
  await page.getByRole('button', { name: 'Save payment' }).click()
  await heading(page, doc('PAY', 2))
  await page.getByLabel(`Amount for ${doc('PB', 2)}`).fill('3000')
  await page.getByRole('button', { name: 'Settle bills from advance' }).click()
  await expect(page.getByText('Advance available: ₹2,000.00.')).toBeVisible()
  await scan(page, 'payment after settling')

  // A return of 5 units against the first bill: 1,200 less owed.
  await open(page, 'Purchase bills')
  await page.getByRole('link', { name: doc('PB', 1) }).click()
  await outstanding(page, money(8_400))
  await page.getByRole('button', { name: 'Return goods' }).click()
  await page.getByLabel(/^Quantity to return/).fill('5')
  await page.getByLabel('Reason').fill('Damaged in transit')
  await page.getByRole('button', { name: 'Save debit note' }).click()
  await expect(page.getByRole('link', { name: doc('DN', 1) })).toBeVisible()
  await outstanding(page, money(7_200))
  const download = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Download PDF' }).click()
  const file = await download
  expect(file.suggestedFilename()).toBe(`PB-${year}-00001.pdf`)
  expect(readFileSync(await file.path()).subarray(0, 5).toString()).toBe('%PDF-')

  // The ledger: 17,400 billed, 11,000 paid, 1,200 returned = 5,200; the ageing nets the 2,000 of advance off the 7,200 owed.
  await open(page, 'Suppliers')
  await page.getByRole('link', { name: SUPPLIER, exact: true }).click()
  await page.getByRole('tab', { name: 'Ledger' }).click()
  await expect(page.getByText('Closing balance', { exact: true }).locator('xpath=following-sibling::dd[1]')).toHaveText(money(5_200))
  await scan(page, 'supplier ledger')
  await menu(page).getByRole('link', { name: 'Payable ageing' }).click()
  await expect(page.getByRole('table', { name: 'Totals of all suppliers' }).getByRole('row', { name: /^Totals/ })).toContainText(money(5_200))
  await scan(page, 'payable ageing')
  await admin.context.close()

  // The second company sees none of it, not even the address of the first company's order.
  const other = await device(browser)
  await acceptInvite(other.page, otherEmail, otherPhrase)
  await signIn(other.page, otherEmail, otherPhrase)
  await open(other.page, 'Purchase orders')
  await expect(other.page.getByText('No purchase orders yet')).toBeVisible()
  await open(other.page, 'Purchase bills')
  await expect(other.page.getByRole('link', { name: doc('PB', 1) })).toHaveCount(0)
  await open(other.page, 'Suppliers')
  await expect(other.page.getByText(SUPPLIER)).toHaveCount(0)
  await menu(other.page).getByRole('link', { name: 'Payable ageing' }).click()
  await expect(other.page.getByText(SUPPLIER)).toHaveCount(0)
  await other.page.goto(new URL(orderUrl).pathname)
  await expect(other.page.getByRole('status', { name: /^Loading/ })).toHaveCount(0)
  await expect(other.page.getByText(PO)).toHaveCount(0)
  await other.context.close()
  expect(failures).toEqual([])
})
