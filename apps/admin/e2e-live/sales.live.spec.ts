// Journey of WB-2.2.1 (UI-074 to UI-077, TS-030): a walk-in cash bill and a B2B credit invoice against the real API,
// database and Mailpit, through the screens only. WB-2.2.2 (UI-078, TS-031): the credit invoice is printed, downloaded on A4
// and thermal, shared by link, WhatsApp, SMS and email, opened signed out and revoked. It creates a plan, a company and its admin: THROWAWAY stack only.
// Needs: LIVE_SUPER_EMAIL, LIVE_PASSWORD (its seeded Super Admin), LIVE_MAILPIT, the admin app at LIVE_BASE proxying to
//   LIVE_API_URL, and LIVE_API_DLL (full path of the built Kalgee.Api.dll; it gets this shell's environment; no API may be
//   running yet). The API also needs Secrets__MasterKey (bank account number) and Share__PublicBaseUrl = LIVE_API_URL.
// Optional: LIVE_SAMPLES_DIR keeps the A4 and thermal PDF (dummy data) for review; LIVE_SHOTS_DIR opens a shared link in a
//   visible Chrome and Edge and saves what they show (needs a desktop session).
// Run (from apps/admin, with the throwaway database, Mailpit and `npm run dev -- --port 5183` up):
//   npx playwright test -c playwright.live.config.ts sales.live.spec.ts --project=chrome
import { spawn, type ChildProcess } from 'node:child_process'
import { randomBytes, randomUUID } from 'node:crypto'
import { mkdirSync, readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import AxeBuilder from '@axe-core/playwright'
import { chromium, expect as baseExpect, test, type Browser, type Page } from '@playwright/test'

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
const COMPANY = `Sellers ${RUN}`
const PLAN = `Sales plan ${RUN}`
const PRODUCT = 'Masala Mix 300 g'
const BARCODE = '8901234567890'
const CUSTOMER = 'Sahyadri Traders'
const mail = (who: string) => `${who}-${RUN}@verify.example.test`
const phrase = () => `t-${randomBytes(18).toString('base64url')}`
const letters = (count: number) => Array.from(randomBytes(count), (byte) => String.fromCharCode(65 + (byte % 26))).join('')
const inDays = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10)
const year = (() => {
  const now = new Date()
  const start = (now.getMonth() >= 3 ? now.getFullYear() : now.getFullYear() - 1) % 100
  return `${String(start).padStart(2, '0')}${String(start + 1).padStart(2, '0')}`
})()
const number = (n: number) => `INV/${year}/${String(n).padStart(5, '0')}`

/** Appends the GSTIN check character to the first 14 characters. */
const completeGstin = (body: string) => {
  const chars = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ'
  const sum = [...body].reduce((total, c, i) => {
    const product = chars.indexOf(c) * (i % 2 ? 2 : 1)
    return total + Math.floor(product / 36) + (product % 36)
  }, 0)
  return body + chars[(36 - (sum % 36)) % 36]
}
const gstin = (state: string) => completeGstin(`${state}${letters(5)}${String(randomBytes(2).readUInt16BE() % 10000).padStart(4, '0')}Z1Z`)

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

let address = 0
const failures: string[] = []
async function device(browser: Browser) {
  const context = await browser.newContext({ baseURL: BASE, extraHTTPHeaders: { 'X-Forwarded-For': `10.70.${process.pid % 200}.${++address}` } })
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
  expect.soft(result.violations.map((v) => `${state}: ${v.id} (${v.impact})`)).toEqual([])
}

const menu = (page: Page) => page.getByRole('navigation', { name: 'Main' })

async function open(page: Page, link: string, title: string = link) {
  await menu(page).getByRole('link', { name: link, exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name: title, exact: true })).toBeVisible()
  await expect(page.getByRole('status', { name: /^Loading/ })).toHaveCount(0)
}

const heading = (page: Page, name: string) => expect(page.getByRole('heading', { level: 1, name, exact: true })).toBeVisible()

async function choose(page: Page, combobox: string, option: string | RegExp) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: typeof option === 'string' }).click()
}

async function scanBarcode(page: Page) {
  await page.getByLabel('Scan or search product').fill(BARCODE)
  await page.getByLabel('Scan or search product').press('Enter')
}

/** Opens the address with no session at all and returns what came back. */
async function signedOut(browser: Browser, url: string) {
  const context = await browser.newContext({ extraHTTPHeaders: { 'X-Forwarded-For': `10.71.${process.pid % 200}.${++address}` } })
  expect(await context.cookies()).toEqual([])
  const response = await context.request.get(url)
  const result = { status: response.status(), headers: response.headers(), body: await response.body() }
  await context.close()
  return result
}

async function opensThePdf(browser: Browser, url: string) {
  expect(url.startsWith(`${API}/v1/shared/invoices/`)).toBe(true)
  const { status, headers, body } = await signedOut(browser, url)
  expect(status).toBe(200)
  expect(headers['content-type']).toBe('application/pdf')
  expect(headers['content-disposition']).toMatch(/^inline; filename="INV-\d{4}-\d{5}\.pdf"$/)
  expect(headers['cache-control']).toContain('no-store')
  expect(headers['x-robots-tag']).toBe('noindex')
  expect(headers['referrer-policy']).toBe('no-referrer')
  expect(headers['content-security-policy']).toBe("default-src 'none'; frame-ancestors 'none'")
  expect(body.subarray(0, 5).toString()).toBe('%PDF-')
}

async function isNoLongerValid(browser: Browser, url: string, secrets: string[]) {
  const { status, headers, body } = await signedOut(browser, url)
  expect(status).toBe(404)
  expect(headers['cache-control']).toContain('no-store')
  const text = body.toString()
  expect(text).toContain('This link is no longer valid')
  for (const secret of secrets) expect(text).not.toContain(secret)
}

/** What a person with the link sees: a visible Chrome and Edge, under the headers the API really sends. */
async function show(url: string, name: string) {
  const folder = process.env.LIVE_SHOTS_DIR
  if (!folder) return
  for (const channel of ['chrome', 'msedge'] as const) {
    const browser = await chromium.launch({ channel, headless: false })
    const page = await browser.newPage({ viewport: { width: 1000, height: 1100 } })
    const seen: string[] = []
    page.on('console', (message) => seen.push(`${message.type()}: ${message.text().replace(/invoices\/[A-Za-z0-9_-]{43}/g, 'invoices/<token>')}`))
    page.on('download', () => seen.push('download'))
    const response = await page.goto(url).catch((error: Error) => void seen.push(`goto: ${error.message.split('\n')[0]}`))
    await page.waitForTimeout(4000)
    await page.screenshot({ path: join(folder, `${name}-${channel}.png`) }).catch((error: Error) => void seen.push(`shot: ${error.message}`))
    console.log(`SHOWN ${name} ${channel}: status ${response ? response.status() : 'none'}; ${JSON.stringify(seen)}`)
    await browser.close()
  }
}

/** A picture to upload as the logo: made here, so it is our own dummy artwork. */
async function logoPicture(page: Page) {
  const canvas = await page.context().newPage()
  await canvas.setContent('<div style="width:240px;height:96px;background:#0f5132;color:#fff;font:700 30px sans-serif;display:flex;align-items:center;justify-content:center">SAMPLE CO</div>')
  const png = await canvas.locator('div').screenshot()
  await canvas.close()
  return png
}

async function download(page: Page, item: string, to: string) {
  const started = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Print / PDF' }).click()
  await page.getByRole('menuitem', { name: item }).click()
  const file = await started
  await file.saveAs(to)
  expect(readFileSync(to).subarray(0, 5).toString()).toBe('%PDF-')
  return file.suggestedFilename()
}

const BUYER_EMAIL = `buyer-${RUN}@verify.example.test`
const BUYER_MOBILE = '9876500000'
const OFFICE = 'office@verify.example.test'

test('@WB-2.2.1 @WB-2.2.2 @WB-2.2.3 walk-in cash bill, a B2B credit invoice, payments and receivables (live)', async ({ browser }) => {
  test.setTimeout(25 * 60_000)
  const adminEmail = mail('meera')
  const adminPhrase = phrase()
  await startApi()

  // The Super Admin: a plan with the sales modules, the company and its Company Admin.
  const owner = await device(browser)
  await owner.page.goto('/login')
  await signIn(owner.page, env('LIVE_SUPER_EMAIL'), env('LIVE_PASSWORD'))
  await open(owner.page, 'Plans')
  await owner.page.getByRole('link', { name: 'New plan' }).click()
  await owner.page.getByLabel('Plan name', { exact: true }).fill(PLAN)
  const monthly = owner.page.getByRole('group', { name: 'Monthly' })
  await monthly.getByLabel('Price (INR)').fill('999')
  await monthly.getByLabel('Staff limit').fill('5')
  for (const module of ['Categories', 'Units', 'Tax', 'Products', 'Stock', 'Customers', 'Sales invoices', 'Customer receipts']) {
    await monthly.getByRole('checkbox', { name: module, exact: true }).click()
  }
  await owner.page.getByRole('button', { name: 'Create plan' }).click()
  await expect(owner.page.getByRole('link', { name: PLAN, exact: true })).toBeVisible()
  await open(owner.page, 'Companies')
  await owner.page.getByRole('link', { name: 'New company' }).click()
  await owner.page.getByLabel('Company name').fill(COMPANY)
  await owner.page.getByLabel('GSTIN').fill(gstin('24'))
  await owner.page.getByLabel('Address line 1').fill('18 Sample Street')
  await owner.page.getByLabel('City').fill('Ahmedabad')
  await owner.page.getByLabel('Pincode').fill('380001')
  await owner.page.getByLabel('Contact email').fill(OFFICE)
  await owner.page.getByLabel('Contact phone').fill('+91 79 4000 0000')
  await owner.page.getByRole('button', { name: 'Create company' }).click()
  await expect(owner.page.getByRole('heading', { name: COMPANY, level: 1 })).toBeVisible()
  await owner.page.getByRole('tab', { name: 'Company Admin' }).click()
  await owner.page.getByRole('button', { name: 'Create Admin' }).click()
  await owner.page.getByLabel('Full name').fill('Meera Demo')
  await owner.page.getByLabel('Email').fill(adminEmail)
  await choose(owner.page, 'Admin role', 'Company Admin – full')
  await owner.page.getByRole('button', { name: 'Create Admin' }).click()
  await expect(owner.page.getByRole('button', { name: 'Reset credentials' })).toBeVisible()
  await owner.page.getByRole('tab', { name: 'Subscription' }).click()
  await owner.page.getByRole('button', { name: 'Assign plan' }).click()
  await choose(owner.page, 'Plan', PLAN)
  await owner.page.getByRole('dialog').getByLabel('Reason').fill('First plan')
  await owner.page.getByRole('dialog').getByRole('button', { name: 'Assign plan' }).click()
  await expect(owner.page.getByRole('dialog')).toHaveCount(0)
  await owner.context.close()

  // The Company Admin: unit, default tax of 12 %, category, product and two batches.
  const admin = await device(browser)
  const page = admin.page
  const dialog = page.getByRole('dialog')
  await acceptInvite(page, adminEmail, adminPhrase)
  await signIn(page, adminEmail, adminPhrase)
  await open(page, 'Units')
  await page.getByRole('button', { name: 'New unit' }).first().click()
  await dialog.getByLabel('Code').fill('pcs')
  await dialog.getByLabel('Name').fill('Pieces')
  await choose(page, 'Decimals', '0')
  await dialog.getByRole('button', { name: /^(Create|Save)/ }).click()
  await expect(dialog).toHaveCount(0)
  await open(page, 'Tax', 'Tax settings')
  await choose(page, 'Default rate', 'GST 12%')
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  await expect(page.getByText('Tax defaults saved.')).toBeVisible()
  await open(page, 'Categories')
  await page.getByRole('button', { name: 'New category' }).first().click()
  await dialog.getByLabel('Name').fill('Home care')
  await choose(page, 'Compliance profile', /^Other/)
  await dialog.getByRole('button', { name: 'Create category' }).click()
  await expect(dialog).toHaveCount(0)
  await open(page, 'Products')
  await page.getByRole('link', { name: 'New product' }).first().click()
  await page.getByLabel('Name', { exact: true }).fill(PRODUCT)
  await page.getByLabel('SKU').fill('MM-300')
  await page.getByLabel('Barcode').fill(BARCODE)
  await choose(page, 'Category', 'Home care')
  await choose(page, 'Unit', 'pcs (Pieces)')
  await page.getByLabel('MRP').fill('200')
  await page.getByLabel('Selling price').fill('100')
  await page.getByLabel('HSN code').fill('2106')
  await page.getByRole('button', { name: 'Create product' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Products' })).toBeVisible()
  await open(page, 'Stock on hand')
  await page.getByRole('table', { name: 'Stock: Finished goods' }).getByRole('link', { name: PRODUCT, exact: true }).click()
  await heading(page, PRODUCT)
  const stockUrl = new URL(page.url()).pathname
  await page.getByRole('link', { name: 'Opening stock' }).click()
  for (const [line, batch, quantity, days] of [
    [1, 'LATE', '10', 40],
    [2, 'EARLY', '5', 30],
  ] as const) {
    if (line > 1) await page.getByRole('button', { name: 'Add line' }).click()
    const fields = page.getByRole('group', { name: `Line ${line}` })
    await fields.getByLabel('Batch number').fill(batch)
    await fields.getByLabel('Quantity (pcs)').fill(quantity)
    await fields.getByLabel('Unit cost (₹)').fill('50')
    await fields.getByLabel('Expiry date').fill(inDays(days))
    await fields.getByLabel('Selling price (₹)').fill('100')
  }
  await page.getByRole('button', { name: 'Save opening stock' }).click()
  await expect(page.getByText('Opening stock saved. On hand: 15 pcs.')).toBeVisible()

  // WB-2.2.2: the company's logo, bank details, terms and UPI ID, all dummy.
  const logo = await logoPicture(page)
  await open(page, 'Company', 'Company settings')
  const profile = page.getByRole('form', { name: 'Profile' })
  await profile.locator('input[type=file]').setInputFiles({ name: 'logo.png', mimeType: 'image/png', buffer: logo })
  await expect(page.getByRole('img', { name: 'Logo preview' })).toBeVisible()
  const profileSaved = page.waitForResponse((r) => r.request().method() === 'PATCH' && new URL(r.url()).pathname === '/v1/company/profile')
  await profile.getByRole('button', { name: 'Save profile' }).click()
  expect((await profileSaved).status()).toBe(200)
  await page.getByRole('tab', { name: 'Bank' }).click()
  await page.getByLabel('Bank name').fill('Sample Bank')
  await page.getByLabel('Branch').fill('Test Branch')
  await page.getByLabel('IFSC').fill('ABCD0123456')
  await page.getByLabel('Account holder').fill(COMPANY)
  await page.getByLabel('Account number', { exact: true }).fill('000123456789')
  await page.getByRole('button', { name: 'Save bank details' }).click()
  await expect(page.getByText('Bank details saved.')).toBeVisible()
  await page.getByRole('tab', { name: 'Invoices' }).click()
  await page.getByLabel('UPI ID for payment QR').fill('sample@examplebank')
  await page.getByLabel('Invoice terms').fill('Goods once sold are not taken back.\nSubject to Ahmedabad jurisdiction.')
  await scan(page, 'invoice settings')
  await page.getByRole('button', { name: 'Save invoice settings' }).click()
  await expect(page.getByText('Invoice settings saved.')).toBeVisible()

  const onHand = async (expected: RegExp) => {
    await page.goto(stockUrl)
    await expect(page.locator('dt:text-is("On hand") + dd')).toHaveText(expected)
  }
  const preview = page.getByRole('region', { name: 'Preview' })
  const newInvoice = async () => {
    await open(page, 'Sales invoices')
    await page.getByRole('link', { name: 'New invoice' }).first().click()
    await heading(page, 'New invoice')
  }

  // The walk-in cash bill: two scans make one line of 2 from the earlier batch (entered second).
  await open(page, 'Sales invoices')
  await expect(page.getByText('No invoices yet.')).toBeVisible()
  await scan(page, 'invoice list, empty')
  await newInvoice()
  await scanBarcode(page)
  await expect(page.getByLabel('Quantity (pcs)')).toHaveValue('1')
  await scanBarcode(page)
  await expect(page.getByLabel('Quantity (pcs)')).toHaveValue('2')
  await expect(page.getByText(/^Batch EARLY, expires /)).toBeVisible()
  await expect(preview.getByText('CGST')).toBeVisible()
  await expect(preview.getByText('₹224.00')).toBeVisible()
  await scan(page, 'cash bill form')
  await page.getByRole('button', { name: 'Save invoice' }).click()
  await heading(page, number(1))
  await expect(page.getByRole('region', { name: 'Buyer' })).toContainText('Cash customer')
  await expect(page.getByText('Rupees Two Hundred Twenty Four Only', { exact: false })).toBeVisible()
  await scan(page, 'cash bill')
  await onHand(/^13\b/)

  // The B2B credit invoice: a customer of Maharashtra added from the form; 5 units span both batches.
  const buyerGstin = gstin('27')
  await newInvoice()
  await choose(page, 'Bill type', 'Credit')
  await page.getByRole('button', { name: 'New customer' }).click()
  const quick = page.getByRole('dialog', { name: 'New customer' })
  await quick.getByLabel('Name').fill(CUSTOMER)
  await quick.getByLabel('GSTIN').fill(buyerGstin)
  await expect(quick.getByRole('combobox', { name: 'State' })).toBeDisabled()
  await quick.getByLabel('Mobile').fill(BUYER_MOBILE)
  await quick.getByLabel('Email').fill(BUYER_EMAIL)
  await scan(page, 'quick add dialog')
  await quick.getByRole('button', { name: 'Save customer' }).click()
  await expect(quick).toHaveCount(0)
  await scanBarcode(page)
  await expect(page.getByText('B2B (suggested from GSTIN)')).toBeVisible()
  await expect(preview.getByText('IGST')).toBeVisible()

  // More than is in stock: the screen says so, and saving is refused with the server's message.
  await page.getByLabel('Quantity (pcs)').fill('20')
  await expect(preview.getByText('The totals are not shown while a line is short')).toBeVisible()
  await scan(page, 'short line')
  const refusal = page.waitForResponse((r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/v1/sales-invoices')
  await page.getByRole('button', { name: 'Save invoice' }).click()
  const refused = await refusal
  expect(refused.status()).toBe(422)
  expect(((await refused.json()) as { detail: string }).detail).toBe(`Not enough stock of ${PRODUCT}: 13 available, 20 requested.`)
  await heading(page, 'New invoice')

  await page.getByLabel('Quantity (pcs)').fill('5')
  const parts = page.getByRole('list', { name: 'Batches of line 1' })
  await expect(parts.getByRole('listitem')).toHaveCount(2)
  await expect(parts.getByRole('listitem').first()).toContainText('EARLY')
  await expect(parts.getByRole('listitem').last()).toContainText('LATE')
  await expect(preview.getByText('₹560.00')).toBeVisible()
  await page.getByText('Transport details').click()
  await page.getByLabel('Transporter name').fill('Sample Roadlines')
  await page.getByLabel('Vehicle number').fill('GJ01AB1234')
  await page.getByLabel('E-way bill number').fill('123456789012')
  await scan(page, 'credit invoice form')
  await page.getByRole('button', { name: 'Save invoice' }).click()
  // The refused attempt used no number.
  await heading(page, number(2))
  const creditUrl = new URL(page.url()).pathname
  await expect(page.getByRole('region', { name: 'Buyer' })).toContainText(buyerGstin)
  await expect(page.getByRole('table', { name: 'Lines' })).toContainText('IGST')
  await expect(page.getByText('B2B', { exact: true })).toBeVisible()
  await scan(page, 'credit invoice')
  await onHand(/^8\b/)

  // WB-2.2.2: print and download. Print saves the file and opens it in a new tab for the browser's print dialog.
  await page.goto(creditUrl)
  await heading(page, number(2))
  const fileName = `${number(2).replaceAll('/', '-')}.pdf`
  const samples = process.env.LIVE_SAMPLES_DIR ?? test.info().outputPath('samples')
  mkdirSync(samples, { recursive: true })
  const tab = page.waitForEvent('popup')
  expect(await download(page, 'Print', test.info().outputPath('print.pdf'))).toBe(fileName)
  const printed = await tab
  await printed.close()
  expect(await download(page, 'Download A4', join(samples, 'invoice-a4.pdf'))).toBe(fileName)
  expect(await download(page, 'Download thermal (80 mm)', join(samples, 'invoice-thermal.pdf'))).toBe(fileName)

  // Share: a link, WhatsApp, SMS and email; every one opens without signing in.
  const share = page.getByRole('dialog', { name: `Share invoice ${number(2)}` })
  const openShare = () => page.getByRole('button', { name: 'Share' }).click()
  await openShare()
  await expect(share.getByText('No links yet.')).toBeVisible()
  await share.getByRole('button', { name: 'Create link' }).click()
  const linkUrl = await share.getByLabel('Share link').inputValue()
  await scan(page, 'share, link made')
  await opensThePdf(browser, linkUrl)
  await show(linkUrl, 'shared')

  const inMessage = async () => {
    const text = await share.getByLabel('Message').inputValue()
    const url = /https?:\/\/\S+\/v1\/shared\/invoices\/[A-Za-z0-9_-]{43}/.exec(text)?.[0]
    expect(url, 'the message holds no link').toBeTruthy()
    return url!
  }
  await share.getByRole('tab', { name: 'WhatsApp' }).click()
  await expect(share.getByLabel('Mobile number')).toHaveValue(BUYER_MOBILE)
  await share.getByRole('button', { name: 'Prepare message' }).click()
  const whatsappUrl = await inMessage()
  // The address handed to the browser is recorded, not opened: nothing leaves this computer.
  await page.evaluate(() => {
    window.open = (url) => {
      document.body.dataset.opened = String(url)
      return null
    }
  })
  await share.getByRole('button', { name: 'Open WhatsApp' }).click()
  const opened = (await page.locator('body').getAttribute('data-opened'))!
  expect(opened.startsWith(`https://wa.me/91${BUYER_MOBILE}?text=`)).toBe(true)
  expect(decodeURIComponent(opened)).toContain(whatsappUrl)
  await opensThePdf(browser, whatsappUrl)

  await share.getByRole('tab', { name: 'SMS' }).click()
  await share.getByRole('button', { name: 'Prepare message' }).click()
  await expect(share.getByText('Open this on a phone or copy the message.')).toBeVisible()
  const smsUrl = await inMessage()
  await scan(page, 'share, SMS')
  await opensThePdf(browser, smsUrl)

  await share.getByRole('tab', { name: 'Email' }).click()
  await expect(share.getByLabel('To')).toHaveValue(BUYER_EMAIL)
  await share.getByRole('button', { name: 'Send email' }).click()
  await expect(share.getByText('Email sent.')).toBeVisible()
  await scan(page, 'share, email sent')
  type Mail = { Subject: string; Text: string; From: { Name: string }; ReplyTo: { Address: string }[]; Attachments: unknown[] }
  let mailed: Mail | undefined
  await expect
    .poll(
      async () => {
        const mailpit = env('LIVE_MAILPIT')
        const found = (await (await fetch(`${mailpit}/api/v1/search?query=${encodeURIComponent(`to:${BUYER_EMAIL}`)}`)).json()) as { messages: { ID: string }[] }
        if (found.messages.length) mailed = (await (await fetch(`${mailpit}/api/v1/message/${found.messages[0]!.ID}`)).json()) as Mail
        return found.messages.length
      },
      { timeout: 20_000 },
    )
    .toBe(1)
  expect(mailed!.Subject).toBe(`Invoice ${number(2)} from ${COMPANY}`)
  expect(mailed!.From.Name).toBe(COMPANY)
  expect(mailed!.ReplyTo.map((r) => r.Address)).toEqual([OFFICE])
  expect(mailed!.Attachments).toEqual([])
  const mailUrl = /https?:\/\/\S+\/v1\/shared\/invoices\/[A-Za-z0-9_-]{43}/.exec(mailed!.Text)?.[0] ?? ''
  await opensThePdf(browser, mailUrl)
  await expect(share.getByRole('listitem')).toHaveCount(4)

  // Revoke the copied link and the mailed one; the others stay open.
  for (const channel of ['Link', 'Email']) {
    await share.getByRole('button', { name: new RegExp(`^Revoke the ${channel} link`) }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Revoke link' }).click()
    await expect(share.getByRole('listitem', { name: new RegExp(`^${channel} link`) })).toContainText('Revoked')
  }
  await page.keyboard.press('Escape')
  await expect(share).toHaveCount(0)
  const secrets = [number(2), CUSTOMER, COMPANY, buyerGstin]
  await isNoLongerValid(browser, linkUrl, secrets)
  await isNoLongerValid(browser, mailUrl, secrets)
  await show(linkUrl, 'revoked')
  await opensThePdf(browser, whatsappUrl)
  // The opens were counted, and no token is left in the list.
  await openShare()
  await expect(share.getByRole('listitem', { name: /^WhatsApp link/ })).toContainText('Opened 2 times')
  await expect(share).not.toContainText('/v1/shared/')
  await scan(page, 'share, revoked links')
  await page.keyboard.press('Escape')
  await expect(share).toHaveCount(0)

  // Cancelled on its own day: the stock returns.
  await page.goto(creditUrl)
  await page.getByRole('button', { name: 'Cancel invoice' }).click()
  const confirm = page.getByRole('dialog', { name: 'Cancel this invoice?' })
  await scan(page, 'cancel dialog')
  await confirm.getByLabel('Reason').fill('Wrong buyer chosen')
  await confirm.getByRole('button', { name: 'Cancel invoice' }).click()
  await expect(page.getByText('Reason: Wrong buyer chosen')).toBeVisible()
  await scan(page, 'cancelled invoice')
  await download(page, 'Download A4', test.info().outputPath('cancelled-a4.pdf'))
  if (process.env.LIVE_SHOTS_DIR) await download(page, 'Download A4', join(process.env.LIVE_SHOTS_DIR, 'cancelled-a4.pdf'))
  await opensThePdf(browser, whatsappUrl)
  await onHand(/^13\b/)

  await open(page, 'Sales invoices')
  const table = page.getByRole('table', { name: 'Sales invoices' })
  await expect(table).toContainText(number(1))
  await expect(table).toContainText(number(2))
  await expect(table).toContainText('Cancelled')
  await scan(page, 'invoice list')
  await open(page, 'Customers')
  await expect(page.getByRole('table', { name: 'Customers' })).toContainText(CUSTOMER)
  await scan(page, 'customer list')
  await page.getByRole('link', { name: CUSTOMER }).click()
  await heading(page, CUSTOMER)
  await scan(page, 'customer form')
  const customerId = new URL(page.url()).pathname.split('/').pop()!
  expect(customerId).toMatch(/^[0-9a-f-]{36}$/)

  // ---- WB-2.2.3: payments and receivables. Stock now: 13 (EARLY 3, LATE 10). Prices: 100 each, 12 % GST. ----
  const figure = (term: string) => page.getByText(term, { exact: true }).locator('xpath=following-sibling::dd[1]')
  const rct = (n: number) => `RCT/${year}/${String(n).padStart(5, '0')}`
  const creditInvoice = async (units: number, expectedNumber: string, expectedTotal: string) => {
    await newInvoice()
    await choose(page, 'Bill type', 'Credit')
    await page.getByLabel('Customer', { exact: true }).fill('Sahyadri')
    await page.getByRole('list', { name: 'Matching customers' }).getByRole('button', { name: /Sahyadri Traders/ }).click()
    await scanBarcode(page)
    await page.getByLabel('Quantity (pcs)').fill(String(units))
    await expect(preview.getByText(expectedTotal).first()).toBeVisible()
    await page.getByRole('button', { name: 'Save invoice' }).click()
    await heading(page, expectedNumber)
    await expect(figure('Outstanding')).toHaveText(expectedTotal)
    return new URL(page.url()).pathname
  }
  const token = async () => {
    const seen = page.waitForRequest((r) => new URL(r.url()).pathname.startsWith('/v1/') && Boolean(r.headers().authorization))
    await page.reload()
    return (await seen).headers().authorization!.replace(/^Bearer /, '')
  }
  type Reply = { status: number; body: any } // eslint-disable-line @typescript-eslint/no-explicit-any
  const callApi = async (bearer: string, method: string, path: string, body?: unknown): Promise<Reply> => {
    const response = await fetch(`${API}${path}`, {
      method,
      headers: { authorization: `Bearer ${bearer}`, 'content-type': 'application/json', 'x-forwarded-for': `10.72.${process.pid % 200}.${++address}` },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
    const text = await response.text()
    return { status: response.status, body: text ? JSON.parse(text) : undefined }
  }

  // Payment terms of 30 days, so an invoice is due 30 days after its date.
  await page.getByRole('tab', { name: 'Details' }).click()
  await page.getByLabel('Payment terms (days)').fill('30')
  await page.getByRole('button', { name: 'Save customer' }).click()
  await heading(page, 'Customers')
  await page.goto(`/sales/customers/${customerId}`)
  await expect(page.getByLabel('Payment terms (days)')).toHaveValue('30')

  // Invoice A: 5 units = 500.00 + 12 % IGST 60.00 = 560.00 on credit.
  const invoiceA = await creditInvoice(5, number(3), '₹560.00')
  await expect(page.getByText('Record payment')).toBeVisible()
  await scan(page, 'credit invoice, nothing paid')

  // A part payment of 200.00 by UPI, set against it from the invoice view: 360.00 is left.
  await page.getByRole('link', { name: 'Record payment' }).click()
  await expect(page.getByRole('combobox', { name: 'Customer' })).toContainText(CUSTOMER)
  await page.getByLabel(/^Amount \(₹\)/).fill('200')
  await choose(page, 'Mode', 'UPI')
  await page.getByLabel('Reference', { exact: true }).fill('UPI-REF-200')
  await page.getByLabel(`Amount for ${number(3)}`).fill('200')
  await expect(page.getByText('Nothing left over')).toBeVisible()
  await scan(page, 'payment form with an allocation')
  await page.getByRole('button', { name: 'Save payment' }).click()
  const receiptUpi = new URL(page.url()).pathname
  await heading(page, rct(2))
  await scan(page, 'payment with an allocation')
  await page.goto(invoiceA)
  await expect(figure('Outstanding')).toHaveText('₹360.00')
  await expect(page.getByRole('table', { name: 'Receipts' })).toContainText('UPI')
  await expect(page.getByRole('table', { name: 'Receipts' })).toContainText('₹200.00')
  await scan(page, 'invoice with a part payment')
  // A payment has been set against it: it cannot be cancelled.
  await page.getByRole('button', { name: 'Cancel invoice' }).click()
  const refuseDialog = page.getByRole('dialog', { name: 'Cancel this invoice?' })
  await refuseDialog.getByLabel('Reason').fill('Should be refused')
  await refuseDialog.getByRole('button', { name: 'Cancel invoice' }).click()
  await expect(refuseDialog.getByText('A receipt has been set against the invoice, so it cannot be cancelled.')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(refuseDialog).toHaveCount(0)
  await expect(figure('Outstanding')).toHaveText('₹360.00')

  // Invoice B: 2 units = 200.00 + 24.00 = 224.00. An advance of 500.00 by bank transfer, then B is settled from it.
  const invoiceB = await creditInvoice(2, number(4), '₹224.00')
  await page.goto('/sales/receipts?record=1&customerId=' + customerId)
  await page.getByLabel(/^Amount \(₹\)/).fill('500')
  await choose(page, 'Mode', 'Bank')
  await page.getByLabel('Reference', { exact: true }).fill('NEFT-500')
  await expect(page.getByText('Advance after saving: ₹500.00 (estimate)')).toBeVisible()
  await page.getByRole('button', { name: 'Save payment' }).click()
  await heading(page, rct(3))
  await expect(figure('Advance')).toHaveText('₹500.00')
  await page.getByLabel(`Amount for ${number(4)}`).fill('224')
  await page.getByRole('button', { name: 'Settle invoices from advance' }).click()
  await expect(page.getByText('Advance available: ₹276.00.')).toBeVisible()
  await expect(figure('Advance')).toHaveText('₹276.00')
  await expect(figure('Set against invoices')).toHaveText('₹224.00')
  await scan(page, 'advance after settling')
  await page.goto(invoiceB)
  await expect(figure('Outstanding')).toHaveText('₹0.00')
  await page.goto(invoiceA)
  await expect(figure('Outstanding')).toHaveText('₹360.00')

  // A cash bill paid in cash records its own receipt (nothing outstanding) and is cancelled from its screen on the same day.
  await newInvoice()
  await scanBarcode(page)
  await expect(preview.getByText('₹112.00').first()).toBeVisible()
  await page.getByRole('button', { name: 'Save invoice' }).click()
  await heading(page, number(5))
  await expect(figure('Outstanding')).toHaveText('₹0.00')
  await expect(page.getByRole('table', { name: 'Receipts' })).toContainText('Cash')
  await expect(page.getByRole('table', { name: 'Receipts' })).toContainText('₹112.00')
  const cashBill = new URL(page.url()).pathname
  await onHand(/^5\b/) // 13 - 5 - 2 - 1
  await page.goto(cashBill)
  await page.getByRole('button', { name: 'Cancel invoice' }).click()
  const cancelDialog = page.getByRole('dialog', { name: 'Cancel this invoice?' })
  await cancelDialog.getByLabel('Reason').fill('Customer changed mind')
  await cancelDialog.getByRole('button', { name: 'Cancel invoice' }).click()
  await expect(page.getByText('Reason: Customer changed mind')).toBeVisible()
  await onHand(/^6\b/)

  await open(page, 'Customer payments')
  const cashReceipt = page.getByRole('row', { name: new RegExp(rct(4).replaceAll('/', '\\/')) })
  await expect(cashReceipt).toContainText('Void')
  await scan(page, 'payment list with a void receipt')

  // The ledger of Sahyadri Traders: A 560.00 and B 224.00 billed (the cancelled INV 2 shows 0), UPI 200.00 and bank 500.00 received.
  await page.goto(`/sales/customers/${customerId}?tab=ledger`)
  const ledger = page.getByRole('table', { name: 'Customer ledger' })
  await expect(ledger).toContainText('UPI')
  await expect(ledger).toContainText('Bank')
  await expect(ledger).toContainText('Cancelled')
  await expect(figure('Closing balance')).toHaveText('₹84.00')
  await scan(page, 'customer ledger')
  await open(page, 'Receivable ageing')
  await expect(page.getByRole('table', { name: 'Totals of all customers' }).getByRole('row', { name: /^Totals/ })).toContainText('₹84.00')
  await scan(page, 'receivable ageing')

  // Turnover without GST: INV 1 200.00 (B2C), A 500.00 and B 200.00 (B2B); the two cancelled bills do not count.
  await open(page, 'Sales invoices')
  const turnover = page.getByRole('region', { name: 'Turnover' })
  const turn = (term: string) => turnover.getByText(term, { exact: true }).locator('xpath=following-sibling::dd[1]')
  await expect(turn('B2B')).toHaveText('₹700.00')
  await expect(turn('B2C')).toHaveText('₹200.00')
  await expect(turn('Total')).toHaveText('₹900.00')
  await turnover.getByRole('button', { name: 'Show months' }).click()
  await scan(page, 'invoice list with the turnover')
  await expect(page.getByRole('table', { name: 'Sales invoices' }).getByRole('row', { name: new RegExp(`${number(3).replaceAll('/', '\\/')}`) })).toContainText('₹360.00')

  // ---- The API: balances, ageing by days past due, and the offline sync upload. ----
  const bearer = await token()
  const found = await callApi(bearer, 'GET', '/v1/products?q=' + encodeURIComponent(PRODUCT))
  const productId = (found.body.items as { id: string; name: string }[]).find((p) => p.name === PRODUCT)!.id
  const ledgerApi = await callApi(bearer, 'GET', `/v1/customers/${customerId}/ledger`)
  expect(ledgerApi.status).toBe(200)
  expect([ledgerApi.body.openingBalance, ledgerApi.body.closingBalance]).toEqual([0, 84])
  const rows = ledgerApi.body.items as { documentType: string; number: string; mode: string | null; debit: number; credit: number; balance: number }[]
  expect(rows.map((r) => [r.documentType, r.number, r.mode, r.debit, r.credit, r.balance])).toEqual([
    ['invoice', number(2), null, 0, 0, 0],
    ['invoice', number(3), null, 560, 0, 560],
    ['receipt', rct(2), 'upi', 0, 200, 360],
    ['invoice', number(4), null, 224, 0, 584],
    ['receipt', rct(3), 'bank', 0, 500, 84],
  ])

  const ageing = async (asOf?: string) => {
    const reply = await callApi(bearer, 'GET', `/v1/receivables/ageing${asOf ? `?asOf=${asOf}` : ''}`)
    expect(reply.status, JSON.stringify(reply.body)).toBe(200)
    const row = (reply.body.items as { customerId: string }[]).find((i) => i.customerId === customerId)
    return { row, totals: reply.body.totals as Record<string, unknown> }
  }
  const bucket = (row: Record<string, unknown> | undefined) => [row?.notDue, row?.days1To30, row?.days31To60, row?.days61To90, row?.over90, row?.unallocatedCredit, row?.net]
  // A is due 30 days after today. Seen from later dates the same 360.00 moves from "not due" to the age buckets.
  expect(bucket((await ageing()).row)).toEqual([360, 0, 0, 0, 0, 276, 84])
  expect(bucket((await ageing(inDays(30))).row)).toEqual([360, 0, 0, 0, 0, 276, 84]) // due today: not overdue yet
  expect(bucket((await ageing(inDays(40))).row)).toEqual([0, 360, 0, 0, 0, 276, 84]) // 10 days overdue
  expect(bucket((await ageing(inDays(75))).row)).toEqual([0, 0, 360, 0, 0, 276, 84]) // 45 days overdue
  expect(bucket((await ageing(inDays(100))).row)).toEqual([0, 0, 0, 360, 0, 276, 84]) // 70 days
  expect(bucket((await ageing(inDays(130))).row)).toEqual([0, 0, 0, 0, 360, 276, 84]) // 100 days
  expect(bucket((await ageing()).totals)).toEqual([360, 0, 0, 0, 0, 276, 84])

  // The sync upload: four invoices in one request (stock: 6 left). The device time of the first is 3 days old.
  const sold = (units: number) => ({ billType: 'cash', walkIn: { name: 'Sync walk-in' }, lines: [{ productId, quantity: units }], payment: { mode: 'cash' } })
  const id = () => randomUUID()
  const [c1, c2, c3, c6] = [id(), id(), id(), id()]
  const ago = (ms: number) => new Date(Date.now() - ms).toISOString()
  const item = (clientId: string, deviceCreatedAt: string, units: number) => ({ kind: 'sales-invoice', clientId, provisionalNumber: `DEV-${clientId.slice(0, 4)}`, deviceCreatedAt, invoice: sold(units) })
  const device1 = ago(3 * 86_400_000)
  const first = await callApi(bearer, 'POST', '/v1/sync/sales-invoices', {
    deviceLabel: 'Verify phone',
    items: [item(c1, device1, 2), item(c2, ago(3_600_000), 3), item(c3, ago(60_000), 5), item(c1, device1, 2)],
  })
  expect(first.status, JSON.stringify(first.body)).toBe(200)
  const r = first.body.results as { clientId: string; result: string; salesInvoiceId: string | null; number: string | null; code: string | null; deviceCreatedAt: string | null; createdAt: string | null }[]
  expect(r.map((x) => [x.clientId, x.result]), JSON.stringify(first.body)).toEqual([[c1, 'accepted'], [c2, 'accepted'], [c3, 'conflict'], [c1, 'accepted']])
  expect(r[0]!.number).toBe(number(6))
  expect(r[1]!.number).toBe(number(7))
  expect(r[2]!.code).toBe('insufficient-stock')
  expect(r[2]!.number).toBeNull()
  // The same queued invoice twice in one upload is one invoice: both answers name it.
  expect(r[3]).toMatchObject({ salesInvoiceId: r[0]!.salesInvoiceId, number: r[0]!.number })
  expect(new Date(r[0]!.deviceCreatedAt!).getTime()).toBe(new Date(device1).getTime())
  expect(new Date(r[0]!.createdAt!).getTime()).toBeGreaterThan(Date.now() - 120_000)

  // A later upload: the first again (replay), a device time 10 days old and one 10 minutes ahead are refused.
  const second = await callApi(bearer, 'POST', '/v1/sync/sales-invoices', {
    items: [item(c1, device1, 2), item(id(), ago(10 * 86_400_000), 1), item(id(), new Date(Date.now() + 600_000).toISOString(), 1)],
  })
  expect(second.status, JSON.stringify(second.body)).toBe(200)
  const r2 = second.body.results as { result: string; salesInvoiceId: string | null; number: string | null; code: string | null }[]
  expect(r2.map((x) => x.result)).toEqual(['accepted', 'rejected', 'rejected'])
  expect(r2[0]).toMatchObject({ salesInvoiceId: r[0]!.salesInvoiceId, number: number(6) })
  expect(r2[1]!.code).toBe('device-time-out-of-range')
  expect(r2[2]!.code).toBe('device-time-out-of-range')
  // The refused attempts used no numbers; two requests for the last unit at once leave one invoice.
  const [x, y] = await Promise.all([0, 1].map(() => callApi(bearer, 'POST', '/v1/sync/sales-invoices', { items: [item(c6, ago(1000), 1)] })))
  const outcomes = [x!, y!].map((o) => (o.body.results as { result: string; code: string | null; number: string | null }[])[0]!)
  expect(outcomes.filter((o) => o.result === 'accepted').map((o) => o.number)).not.toHaveLength(0)
  const settled = await callApi(bearer, 'POST', '/v1/sync/sales-invoices', { items: [item(c6, ago(1000), 1)] })
  expect((settled.body.results as { result: string; number: string }[])[0]).toMatchObject({ result: 'accepted', number: number(8) })

  // Exactly the accepted invoices exist: INV 1 to 8, and the listing holds each number once.
  const listed = await callApi(bearer, 'GET', '/v1/sales-invoices?pageSize=100')
  const numbers = (listed.body.items as { number: string; source: string }[]).map((i) => i.number).sort()
  expect(numbers).toEqual([1, 2, 3, 4, 5, 6, 7, 8].map(number))
  expect((listed.body.items as { number: string; source: string }[]).filter((i) => i.source === 'sync').map((i) => i.number).sort()).toEqual([number(6), number(7), number(8)])
  const view = await callApi(bearer, 'GET', `/v1/sales-invoices/${r[0]!.salesInvoiceId}`)
  expect(new Date(view.body.deviceCreatedAt).getTime()).toBe(new Date(device1).getTime())
  expect(view.body.createdAt).not.toBe(view.body.deviceCreatedAt)
  expect(view.body.provisionalNumber).toBe(`DEV-${c1.slice(0, 4)}`)
  expect([view.body.grandTotal, view.body.outstanding]).toEqual([224, 0])

  // The accepted offline invoice on screen: both times. Stock is spent (6 - 2 - 3 - 1 = 0), the turnover has the three.
  await page.goto(`/sales/invoices/${r[0]!.salesInvoiceId}`)
  await heading(page, number(6))
  await expect(page.getByText('Created on device')).toBeVisible()
  await expect(page.getByText(`device reference DEV-${c1.slice(0, 4)}`)).toBeVisible()
  await scan(page, 'invoice created on a device')
  await onHand(/^0\b/)
  await open(page, 'Sales invoices')
  // B2C: 200 (INV 1) + 200 + 300 + 100 (the synced); B2B: 700.
  await expect(turn('B2B')).toHaveText('₹700.00')
  await expect(turn('B2C')).toHaveText('₹800.00')
  await expect(turn('Total')).toHaveText('₹1,500.00')
  const turnoverApi = await callApi(bearer, 'GET', '/v1/sales/turnover')
  expect([turnoverApi.body.financialYear, turnoverApi.body.net.b2b, turnoverApi.body.net.b2c, turnoverApi.body.net.total]).toEqual([year, 700, 800, 1500])
  expect(turnoverApi.body.creditNotes.total).toBe(0)
  const monthTotal = (turnoverApi.body.months as { net: { total: number } }[]).reduce((sum, m) => sum + m.net.total, 0)
  expect(monthTotal).toBe(1500)
  // The ledger and the ageing of the customer did not move.
  expect((await callApi(bearer, 'GET', `/v1/customers/${customerId}/ledger`)).body.closingBalance).toBe(84)
  void receiptUpi

  await admin.context.close()
  expect(failures).toEqual([])
})
