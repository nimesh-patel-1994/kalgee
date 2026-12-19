// Journey of WB-2.2.4 (UI-081 to UI-083, TS-033): credit notes, delivery challans and the B2B/B2C sales tax summary against the
// real API, database and Mailpit. Every amount is a hand calculation written below as a literal. THROWAWAY stack only: it creates a plan,
// two companies and their admins.
// Needs: LIVE_SUPER_EMAIL, LIVE_PASSWORD (its seeded Super Admin), LIVE_MAILPIT, the admin app at LIVE_BASE proxying to
//   LIVE_API_URL, and LIVE_API_DLL (full path of the built Kalgee.Api.dll; it gets this shell's environment; no API may be running yet).
// Run (from apps/admin): npx playwright test -c playwright.live.config.ts sales-returns.live.spec.ts --project=chrome
import { spawn, type ChildProcess } from 'node:child_process'
import { randomBytes, randomUUID } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { dirname } from 'node:path'
import AxeBuilder from '@axe-core/playwright'
import { expect as baseExpect, test, type Browser, type Page } from '@playwright/test'

const expect = baseExpect.configure({ timeout: 20_000 })

const env = (name: string) => {
  const value = process.env[name]
  if (!value) throw new Error(`${name} is not set`)
  return value
}
test.skip(!process.env.LIVE_SUPER_EMAIL || !process.env.LIVE_API_DLL, 'needs a live throwaway stack (LIVE_* variables)')

const API = process.env.LIVE_API_URL ?? 'http://localhost:5000'
const BASE = process.env.LIVE_BASE ?? 'http://localhost:5183'
const RUN = randomBytes(3).toString('hex')
const PLAN = `Returns plan ${RUN}`
const COMPANY = `Returns Co ${RUN}`
const OTHER_COMPANY = `Other Co ${RUN}`
const P1 = 'Masala Mix 300 g'
const P1_BARCODE = '8901234567890'
const P2 = 'Detergent 1 kg'
const P2_BARCODE = '8901234567883'
const CUSTOMER = 'Sahyadri Traders'
const mail = (who: string) => `${who}-${RUN}@verify.example.test`
const phrase = () => `t-${randomBytes(18).toString('base64url')}`
const letters = (count: number) => Array.from(randomBytes(count), (byte) => String.fromCharCode(65 + (byte % 26))).join('')
const inDays = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10)
const today = new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Kolkata' }).format(new Date())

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

const axeFindings: string[] = []
async function scan(page: Page, state: string) {
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  await page.waitForTimeout(400)
  const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze()
  for (const v of result.violations) axeFindings.push(`${state}: ${v.id} (${v.impact})`)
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

/** A company with its Company Admin on the plan, created by the Super Admin. */
async function createCompany(page: Page, name: string, adminEmail: string) {
  await open(page, 'Companies')
  await page.getByRole('link', { name: 'New company' }).click()
  await page.getByLabel('Company name').fill(name)
  await page.getByLabel('GSTIN').fill(gstin('24'))
  await page.getByLabel('Address line 1').fill('18 Sample Street')
  await page.getByLabel('City').fill('Ahmedabad')
  await page.getByLabel('Pincode').fill('380001')
  await page.getByLabel('Contact email').fill('office@verify.example.test')
  await page.getByLabel('Contact phone').fill('+91 79 4000 0000')
  await page.getByRole('button', { name: 'Create company' }).click()
  await expect(page.getByRole('heading', { name, level: 1 })).toBeVisible()
  await page.getByRole('tab', { name: 'Company Admin' }).click()
  await page.getByRole('button', { name: 'Create Admin' }).click()
  await page.getByLabel('Full name').fill('Meera Demo')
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

type Reply = { status: number; body: any } // eslint-disable-line @typescript-eslint/no-explicit-any
const callApi = async (bearer: string, method: string, path: string, body?: unknown, key?: string): Promise<Reply> => {
  const response = await fetch(`${API}${path}`, {
    method,
    headers: {
      authorization: `Bearer ${bearer}`,
      'content-type': 'application/json',
      'x-forwarded-for': `10.81.${process.pid % 200}.${++address}`,
      ...(method === 'GET' ? {} : { 'idempotency-key': key ?? randomUUID() }),
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  const text = await response.text()
  return { status: response.status, body: text && response.headers.get('content-type')?.includes('json') ? JSON.parse(text) : text }
}

async function bearerOf(page: Page) {
  const seen = page.waitForRequest((r) => new URL(r.url()).pathname.startsWith('/v1/') && Boolean(r.headers().authorization))
  await page.reload()
  return (await seen).headers().authorization!.replace(/^Bearer /, '')
}

async function download(page: Page, button: string, then?: () => Promise<void>) {
  const started = page.waitForEvent('download')
  await page.getByRole('button', { name: button }).click()
  const file = await started
  const path = await file.path()
  expect(readFileSync(path).subarray(0, 5).toString()).toBe('%PDF-')
  await then?.()
  return { name: file.suggestedFilename(), size: readFileSync(path).length }
}

/** The lines of a document in the order P1, P2 (the API lists them in its own order). */
const named = <T extends { itemName: string }>(lines: T[]) => [P1, P2].map((name) => lines.find((l) => l.itemName === name)!)

/** Money as the screens print it. */
const rs = (value: number) => `₹${value.toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`

test('@WB-2.2.4 credit notes, challans and the sales tax summary, with every amount checked (live)', async ({ browser }) => {
  test.setTimeout(45 * 60_000)
  const adminEmail = mail('meera')
  const adminPhrase = phrase()
  const otherEmail = mail('other')
  const otherPhrase = phrase()
  await startApi()

  // ---- The Super Admin: a plan with the modules of this batch, two companies. ----
  const owner = await device(browser)
  await owner.page.goto('/login')
  await signIn(owner.page, env('LIVE_SUPER_EMAIL'), env('LIVE_PASSWORD'))
  await open(owner.page, 'Plans')
  await owner.page.getByRole('link', { name: 'New plan' }).click()
  await owner.page.getByLabel('Plan name', { exact: true }).fill(PLAN)
  const monthly = owner.page.getByRole('group', { name: 'Monthly' })
  await monthly.getByLabel('Price (INR)').fill('999')
  await monthly.getByLabel('Staff limit').fill('5')
  for (const module of ['Categories', 'Units', 'Tax', 'Products', 'Stock', 'Customers', 'Sales invoices', 'Customer receipts', 'Sales returns', 'Delivery challans']) {
    await monthly.getByRole('checkbox', { name: module, exact: true }).click()
  }
  await owner.page.getByRole('button', { name: 'Create plan' }).click()
  await expect(owner.page.getByRole('link', { name: PLAN, exact: true })).toBeVisible()
  await createCompany(owner.page, COMPANY, adminEmail)
  await createCompany(owner.page, OTHER_COMPANY, otherEmail)
  await owner.context.close()

  // ---- The Company Admin: unit, 12 % default tax, category, two products (12 % and 18 %), two batches each. ----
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

  const product = async (name: string, sku: string, barcode: string, price: string, rate?: RegExp) => {
    await open(page, 'Products')
    await page.getByRole('link', { name: 'New product' }).first().click()
    await page.getByLabel('Name', { exact: true }).fill(name)
    await page.getByLabel('SKU').fill(sku)
    await page.getByLabel('Barcode').fill(barcode)
    await choose(page, 'Category', 'Home care')
    await choose(page, 'Unit', 'pcs (Pieces)')
    if (rate) {
      await page.getByRole('switch', { name: 'Use company default' }).click()
      await choose(page, 'Tax rate', rate)
    }
    await page.getByLabel('MRP').fill('400')
    await page.getByLabel('Selling price').fill(price)
    await page.getByLabel('HSN code').fill('3402')
    await page.getByRole('button', { name: 'Create product' }).click()
    await expect(page.getByRole('heading', { level: 1, name: 'Products' })).toBeVisible()
  }
  await product(P1, 'MM-300', P1_BARCODE, '33.33')
  await product(P2, 'DT-1K', P2_BARCODE, '125.50', /\b18%/)

  const stockIds: Record<string, string> = {}
  const openingStock = async (name: string, batches: [string, string, number][], price: string) => {
    const total = batches.reduce((sum, [, quantity]) => sum + Number(quantity), 0)
    await open(page, 'Stock on hand')
    await page.getByRole('table', { name: 'Stock: Finished goods' }).getByRole('link', { name, exact: true }).click()
    await heading(page, name)
    stockIds[name] = new URL(page.url()).pathname.split('/').pop()!
    await page.getByRole('link', { name: 'Opening stock' }).click()
    for (const [index, [batch, quantity, days]] of batches.entries()) {
      if (index > 0) await page.getByRole('button', { name: 'Add line' }).click()
      const fields = page.getByRole('group', { name: `Line ${index + 1}` })
      await fields.getByLabel('Batch number').fill(batch)
      await fields.getByLabel('Quantity (pcs)').fill(quantity)
      await fields.getByLabel('Unit cost (₹)').fill('20')
      await fields.getByLabel('Expiry date').fill(inDays(days))
      await fields.getByLabel('Selling price (₹)').fill(price)
    }
    await page.getByRole('button', { name: 'Save opening stock' }).click()
    await expect(page.getByText(`Opening stock saved. On hand: ${total} pcs.`)).toBeVisible()
  }
  await openingStock(P1, [['MM-E', '6', 30], ['MM-L', '6', 40]], '33.33')
  await openingStock(P2, [['DT-E', '8', 30], ['DT-L', '8', 40]], '125.50')

  // The customer, in Maharashtra (state 27), so the sales are inter-state (IGST); payment terms 30 days.
  const buyerGstin = gstin('27')
  await page.goto('/sales/customers/new')
  await page.getByLabel('Name', { exact: true }).fill(CUSTOMER)
  await page.getByLabel('GSTIN').fill(buyerGstin)
  await page.getByLabel('Mobile').fill('9876500000')
  await page.getByLabel('Payment terms (days)').fill('30')
  await page.getByRole('button', { name: 'Save customer' }).click()
  await heading(page, 'Customers')
  await page.getByRole('link', { name: CUSTOMER }).click()
  await heading(page, CUSTOMER)
  const customerId = new URL(page.url()).pathname.split('/').pop()!

  const bearer = await bearerOf(page)
  const p1 = (await callApi(bearer, 'GET', '/v1/products?q=' + encodeURIComponent(P1))).body.items.find((p: { name: string }) => p.name === P1).id as string
  const p2 = (await callApi(bearer, 'GET', '/v1/products?q=' + encodeURIComponent(P2))).body.items.find((p: { name: string }) => p.name === P2).id as string
  const batches = async (name: string) => {
    const r = await callApi(bearer, 'GET', `/v1/stock/items/${stockIds[name]}`)
    expect(r.status, JSON.stringify(r.body)).toBe(200)
    return Object.fromEntries((r.body.holdings as { number: string; quantity: number }[]).map((h) => [h.number, h.quantity])) as Record<string, number>
  }
  // A batch with nothing left is not listed: it counts as 0.
  const stock = async () => ({ 'MM-E': 0, 'MM-L': 0, 'DT-E': 0, 'DT-L': 0, ...(await batches(P1)), ...(await batches(P2)) })
  expect(await stock()).toEqual({ 'MM-E': 6, 'MM-L': 6, 'DT-E': 8, 'DT-L': 8 })

  type Tax = { igstRate: number; igstAmount: number; cgstRate: number; cgstAmount: number; sgstRate: number; sgstAmount: number }
  type InvLine = { id: string; itemName: string; batchNumber: string; quantity: number; rate: number; taxable: number; tax: Tax; lineTotal: number; returnedQty: number }

  // ================= 1. Credit invoice, 2 items in 2 batches =================
  // L1: 3 x 33.33 = 99.99, IGST 12 % = 11.9988 -> 12.00, line 111.99.  L2: 4 x 125.50 = 502.00 less 2.50 = 499.50, IGST 18 % = 89.91, line 589.41.
  // Taxable 599.49, IGST 101.91, sum 701.40, round-off -0.40, grand total 701.00.
  const made = await callApi(bearer, 'POST', '/v1/sales-invoices', {
    billType: 'credit',
    customerId,
    lines: [
      { productId: p1, quantity: 3 },
      { productId: p2, quantity: 4, discount: 2.5 },
    ],
  })
  expect(made.status, JSON.stringify(made.body)).toBe(201)
  const inv1 = made.body
  const [l1, l2] = named(inv1.lines as InvLine[])
  expect([l1!.itemName, l1!.batchNumber, l1!.quantity, l1!.rate, l1!.taxable, l1!.tax.igstRate, l1!.tax.igstAmount, l1!.lineTotal]).toEqual([P1, 'MM-E', 3, 33.33, 99.99, 12, 12, 111.99])
  expect([l2!.itemName, l2!.batchNumber, l2!.quantity, l2!.rate, l2!.taxable, l2!.tax.igstRate, l2!.tax.igstAmount, l2!.lineTotal]).toEqual([P2, 'DT-E', 4, 125.5, 499.5, 18, 89.91, 589.41])
  expect([inv1.invoiceType, inv1.supplyType, inv1.taxableTotal, inv1.igstTotal, inv1.cgstTotal, inv1.roundOff, inv1.grandTotal]).toEqual(['b2b', 'inter-state', 599.49, 101.91, 0, -0.4, 701])
  expect(await stock()).toEqual({ 'MM-E': 3, 'MM-L': 6, 'DT-E': 4, 'DT-L': 8 })
  const invoiceUrl = `/sales/invoices/${inv1.id}`

  // ================= 2. Partial credit note through the screen =================
  // 1 of L1: taxable round(99.99/3) = 33.33, IGST 33.33 x 12 % = 3.9996 -> 4.00.  1 of L2: taxable round(499.50/4 = 124.875) = 124.88, IGST 124.88 x 18 % = 22.4784 -> 22.48.
  // Taxable 158.21, IGST 26.48, sum 184.69, round-off +0.31, total 185.00.
  await page.goto(invoiceUrl)
  await heading(page, inv1.number)
  await expect(page.getByRole('button', { name: 'Cancel invoice' })).toBeVisible() // before any note it can be cancelled today
  await page.getByRole('button', { name: 'Return goods' }).click()
  const form = page.getByRole('form', { name: 'Credit note' })
  await expect(form).toContainText('The credit note is B2B as the invoice.')
  await form.getByRole('group', { name: P1 }).getByLabel(/^Quantity to return/).fill('1')
  await form.getByRole('group', { name: P2 }).getByLabel(/^Quantity to return/).fill('1')
  await form.getByLabel('Reason').fill('One of each came back')
  await expect(form.getByRole('status', { name: 'Tax reversal estimate' })).toContainText(`taxable ${rs(158.21)}`)
  await expect(form.getByRole('status', { name: 'Tax reversal estimate' })).toContainText(`tax ${rs(26.48)}`)
  await scan(page, 'return goods form')
  await form.getByRole('button', { name: 'Save credit note' }).click()
  await expect(page.getByText(/^Credit note saved: CN\//)).toBeVisible()
  const notes1 = await callApi(bearer, 'GET', `/v1/credit-notes?salesInvoiceId=${inv1.id}`)
  expect(notes1.body.items).toHaveLength(1)
  const cn1 = (await callApi(bearer, 'GET', `/v1/credit-notes/${notes1.body.items[0].id}`)).body
  expect([cn1.invoiceType, cn1.supplyType, cn1.taxableTotal, cn1.igstTotal, cn1.cgstTotal, cn1.roundOff, cn1.grandTotal]).toEqual(['b2b', 'inter-state', 158.21, 26.48, 0, 0.31, 185])
  expect(named(cn1.lines).map((l: { itemName: string; batchNumber: string; quantity: number; restocked: boolean; taxable: number; tax: Tax }) => [l.itemName, l.batchNumber, l.quantity, l.restocked, l.taxable, l.tax.igstRate, l.tax.igstAmount])).toEqual([
    [P1, 'MM-E', 1, true, 33.33, 12, 4],
    [P2, 'DT-E', 1, true, 124.88, 18, 22.48],
  ])
  expect(await stock()).toEqual({ 'MM-E': 4, 'MM-L': 6, 'DT-E': 5, 'DT-L': 8 }) // back to the same batches, not the later ones
  const reread = (await callApi(bearer, 'GET', `/v1/sales-invoices/${inv1.id}`)).body
  expect((reread.lines as InvLine[]).map((l) => l.returnedQty)).toEqual([1, 1])
  expect(reread.invoiceType).toBe('b2b')

  // More than sold less returned (2 left of L1): refused, nothing changes.
  const tooMany = await callApi(bearer, 'POST', '/v1/credit-notes', { salesInvoiceId: inv1.id, reason: 'Too many', lines: [{ salesInvoiceLineId: l1!.id, quantity: 3 }] })
  expect(tooMany.status).toBe(422)
  expect(tooMany.body.code).toBe('return-exceeds-sold')
  expect((await callApi(bearer, 'GET', `/v1/credit-notes?salesInvoiceId=${inv1.id}`)).body.items).toHaveLength(1)
  expect(await stock()).toEqual({ 'MM-E': 4, 'MM-L': 6, 'DT-E': 5, 'DT-L': 8 })
  expect(((await callApi(bearer, 'GET', `/v1/sales-invoices/${inv1.id}`)).body.lines as InvLine[]).map((l) => l.returnedQty)).toEqual([1, 1])

  // An invoice with a credit note cannot be cancelled: the server says why, and the screen offers no Cancel button.
  const cancelRefused = await callApi(bearer, 'POST', `/v1/sales-invoices/${inv1.id}/cancel`, { reason: 'Should be refused', version: reread.version })
  expect([cancelRefused.status, cancelRefused.body.code, cancelRefused.body.detail]).toEqual([422, 'invoice-not-cancellable', 'A credit note has been raised against the invoice, so it cannot be cancelled.'])
  await page.goto(invoiceUrl)
  await heading(page, inv1.number)
  await expect(page.getByRole('region', { name: 'Credit notes' })).toContainText(cn1.number)
  await expect(page.getByRole('button', { name: 'Cancel invoice' })).toHaveCount(0)
  await scan(page, 'invoice with a credit note')
  const explained = await page.getByText(/cannot be cancelled|credit note/i).count()
  // The explanation for the credit note case: the heading "Credit notes" alone is not an explanation.
  const uiExplainsCreditNote = (await page.getByText(/(cannot|can't|not) .*cancel/i).count()) > 0
  console.log(`UI explanation of the missing Cancel button on an invoice with a credit note: ${uiExplainsCreditNote} (text nodes mentioning credit note or cancellation: ${explained})`)

  // ================= 3. Full return in several parts: the second note has a damaged unit, the last takes the remainder =================
  // CN2: 1 of L1 (restock) and 1 of L2 (damaged): the same figures as CN1: 158.21 + 26.48, total 185.00.
  const cn2 = await callApi(bearer, 'POST', '/v1/credit-notes', {
    salesInvoiceId: inv1.id,
    reason: 'One damaged',
    lines: [
      { salesInvoiceLineId: l1!.id, quantity: 1 },
      { salesInvoiceLineId: l2!.id, quantity: 1, restock: false },
    ],
  })
  expect(cn2.status, JSON.stringify(cn2.body)).toBe(201)
  expect([cn2.body.taxableTotal, cn2.body.igstTotal, cn2.body.roundOff, cn2.body.grandTotal]).toEqual([158.21, 26.48, 0.31, 185])
  expect(named(cn2.body.lines).map((l: { restocked: boolean }) => l.restocked)).toEqual([true, false])
  expect(await stock()).toEqual({ 'MM-E': 5, 'MM-L': 6, 'DT-E': 5, 'DT-L': 8 }) // the damaged one is not put back
  // CN3 through the screen takes what is left: L1 1 unit: taxable 99.99 - 33.33 - 33.33 = 33.33, IGST 12.00 - 4.00 - 4.00 = 4.00;
  // L2 2 units: taxable 499.50 - 124.88 - 124.88 = 249.74, IGST 89.91 - 22.48 - 22.48 = 44.95. Taxable 283.07, IGST 48.95, sum 332.02, round-off -0.02, total 332.00.
  await page.goto(invoiceUrl)
  await heading(page, inv1.number)
  await page.getByRole('button', { name: 'Return goods' }).click()
  const form3 = page.getByRole('form', { name: 'Credit note' })
  await expect(form3.getByRole('group', { name: P1 })).toContainText('Sold 3 pcs, returned 2')
  await expect(form3.getByRole('group', { name: P2 })).toContainText('Sold 4 pcs, returned 2')
  await form3.getByRole('group', { name: P1 }).getByLabel(/^Quantity to return/).fill('1')
  await form3.getByRole('group', { name: P2 }).getByLabel(/^Quantity to return/).fill('2')
  await form3.getByLabel('Reason').fill('The rest came back')
  await expect(form3.getByRole('status', { name: 'Tax reversal estimate' })).toContainText(`taxable ${rs(283.08)}`) // the screen only estimates (no remainder rule): one paisa above the final 283.07
  await expect(form3.getByRole('status', { name: 'Tax reversal estimate' })).toContainText(`tax ${rs(48.96)}`) // final 48.95
  await form3.getByRole('button', { name: 'Save credit note' }).click()
  await expect(page.getByText(/^Credit note saved: CN\//)).toBeVisible()
  const allNotes = (await callApi(bearer, 'GET', `/v1/credit-notes?salesInvoiceId=${inv1.id}`)).body.items as { id: string; number: string }[]
  expect(allNotes).toHaveLength(3)
  const byNumber = [...allNotes].sort((a, b) => a.number.localeCompare(b.number))
  const cn3 = (await callApi(bearer, 'GET', `/v1/credit-notes/${byNumber[2]!.id}`)).body
  expect([cn3.taxableTotal, cn3.igstTotal, cn3.roundOff, cn3.grandTotal]).toEqual([283.07, 48.95, -0.02, 332])
  expect(named(cn3.lines).map((l: { quantity: number; taxable: number; tax: Tax }) => [l.quantity, l.taxable, l.tax.igstAmount])).toEqual([
    [1, 33.33, 4],
    [2, 249.74, 44.95],
  ])
  expect(await stock()).toEqual({ 'MM-E': 6, 'MM-L': 6, 'DT-E': 7, 'DT-L': 8 }) // 3 of 4 detergent back; the damaged one is not
  // The notes add up to the invoice line by line, the grand totals to 702.00 against 701.00 (OQ-100: per-note rounding).
  const notes = [cn1, cn2.body, cn3]
  expect(Math.round(notes.reduce((s, n) => s + n.taxableTotal * 100, 0))).toBe(59949)
  expect(Math.round(notes.reduce((s, n) => s + n.igstTotal * 100, 0))).toBe(10191)
  expect(notes.reduce((s, n) => s + n.grandTotal, 0)).toBe(702)
  const done = (await callApi(bearer, 'GET', `/v1/sales-invoices/${inv1.id}`)).body
  expect(named(done.lines as InvLine[]).map((l) => l.returnedQty)).toEqual([3, 4])
  const beyond = await callApi(bearer, 'POST', '/v1/credit-notes', { salesInvoiceId: inv1.id, reason: 'Nothing left', lines: [{ salesInvoiceLineId: l1!.id, quantity: 1 }] })
  expect([beyond.status, beyond.body.code]).toEqual([422, 'return-exceeds-sold'])
  await page.goto(invoiceUrl)
  await heading(page, inv1.number)
  await expect(page.getByRole('button', { name: 'Return goods' })).toHaveCount(0)
  await scan(page, 'invoice, all returned')

  // ================= 4. Credit note screens and PDF =================
  await open(page, 'Credit notes')
  const list = page.getByRole('table', { name: /Credit notes/ })
  for (const n of allNotes) await expect(list).toContainText(n.number)
  await expect(list).toContainText('B2B')
  await scan(page, 'credit note list')
  await page.getByRole('link', { name: byNumber[2]!.number }).click()
  await heading(page, byNumber[2]!.number)
  await expect(page.getByText(rs(283.07), { exact: true }).first()).toBeVisible()
  await expect(page.getByText(rs(48.95), { exact: true }).first()).toBeVisible()
  await scan(page, 'credit note')
  const cnPdf = await download(page, 'Download PDF')
  expect(cnPdf.name).toBe(`${byNumber[2]!.number.replaceAll('/', '-')}.pdf`)
  const cnPdfApi = await fetch(`${API}/v1/credit-notes/${cn3.id}/pdf`, { headers: { authorization: `Bearer ${bearer}`, 'x-forwarded-for': `10.82.${process.pid % 200}.1` } })
  expect([cnPdfApi.status, cnPdfApi.headers.get('content-type'), cnPdfApi.headers.get('cache-control')]).toEqual([200, 'application/pdf', 'no-store'])
  const cnBytes = Buffer.from(await cnPdfApi.arrayBuffer())
  expect(cnBytes.subarray(0, 5).toString()).toBe('%PDF-')
  console.log(`credit note PDF: ${cnPdf.name}, ${cnBytes.length} bytes`)

  // ================= 5. Ledger, ageing and turnover after the notes =================
  // 701.00 billed, notes 185 + 185 + 332 = 702: balance 701 - 185 = 516, 331, then -1.00 (a rupee of credit).
  const ledger = (await callApi(bearer, 'GET', `/v1/customers/${customerId}/ledger`)).body
  const rows = ledger.items as { documentType: string; number: string; debit: number; credit: number; balance: number }[]
  expect(rows.map((r) => [r.number, r.debit, r.credit, r.balance])).toEqual([
    [inv1.number, 701, 0, 701],
    [byNumber[0]!.number, 0, 185, 516],
    [byNumber[1]!.number, 0, 185, 331],
    [byNumber[2]!.number, 0, 332, -1],
  ])
  expect(rows.slice(1).every((r) => /credit/i.test(r.documentType))).toBe(true)
  expect([ledger.openingBalance, ledger.closingBalance]).toEqual([0, -1])
  await page.goto(`/sales/customers/${customerId}?tab=ledger`)
  const ledgerTable = page.getByRole('table', { name: 'Customer ledger' })
  for (const n of allNotes) await expect(ledgerTable).toContainText(n.number)
  await scan(page, 'customer ledger with credit notes')
  const ageing = async () => {
    const r = await callApi(bearer, 'GET', '/v1/receivables/ageing')
    expect(r.status).toBe(200)
    const row = (r.body.items as { customerId: string }[]).find((i) => i.customerId === customerId) as Record<string, number> | undefined
    const pick = (x: Record<string, number> | undefined) => [x?.notDue, x?.days1To30, x?.days31To60, x?.days61To90, x?.over90, x?.unallocatedCredit, x?.net]
    return { row: pick(row), totals: pick(r.body.totals) }
  }
  const afterNotes = await ageing()
  console.log(`ageing after the notes: ${JSON.stringify(afterNotes)}`)
  expect(afterNotes.row).toEqual([0, 0, 0, 0, 0, 1, -1]) // the invoice is fully offset; the rupee over is customer credit
  const turnover1 = (await callApi(bearer, 'GET', '/v1/sales/turnover')).body
  expect([turnover1.invoices.b2b, turnover1.creditNotes.b2b, turnover1.net.b2b, turnover1.net.total]).toEqual([599.49, 599.49, 0, 0])
  await open(page, 'Receivable ageing')
  await scan(page, 'receivable ageing after notes')

  // ================= 6. A B2C cash bill with a credit note, and a cancelled cash bill =================
  // INV-B2C: 2 x 33.33 = 66.66, CGST 3.9996 -> 4.00 and SGST 4.00 (intra-state), sum 74.66, round-off +0.34, total 75.00.
  const cash = await callApi(bearer, 'POST', '/v1/sales-invoices', { billType: 'cash', walkIn: { name: 'Walk-in buyer' }, lines: [{ productId: p1, quantity: 2 }], payment: { mode: 'cash' } })
  expect(cash.status, JSON.stringify(cash.body)).toBe(201)
  expect([cash.body.invoiceType, cash.body.supplyType, cash.body.taxableTotal, cash.body.cgstTotal, cash.body.sgstTotal, cash.body.roundOff, cash.body.grandTotal]).toEqual(['b2c', 'intra-state', 66.66, 4, 4, 0.34, 75])
  expect(await stock()).toEqual({ 'MM-E': 4, 'MM-L': 6, 'DT-E': 7, 'DT-L': 8 })
  // Credit note of 1: taxable 33.33, CGST 33.33 x 6 % = 1.9998 -> 2.00, SGST 2.00, sum 37.33, round-off -0.33, total 37.00. Sent twice with one key: one note.
  const key = randomUUID()
  const body = { salesInvoiceId: cash.body.id, reason: 'Walk-in changed mind', lines: [{ salesInvoiceLineId: cash.body.lines[0].id, quantity: 1 }] }
  const cnB2c = await callApi(bearer, 'POST', '/v1/credit-notes', body, key)
  const cnB2cAgain = await callApi(bearer, 'POST', '/v1/credit-notes', body, key)
  expect([cnB2c.status, cnB2c.body.invoiceType, cnB2c.body.supplyType, cnB2c.body.taxableTotal, cnB2c.body.cgstTotal, cnB2c.body.sgstTotal, cnB2c.body.roundOff, cnB2c.body.grandTotal]).toEqual([201, 'b2c', 'intra-state', 33.33, 2, 2, -0.33, 37])
  expect(cnB2cAgain.body.id).toBe(cnB2c.body.id)
  expect((await callApi(bearer, 'GET', `/v1/credit-notes?salesInvoiceId=${cash.body.id}`)).body.items).toHaveLength(1)
  expect(await stock()).toEqual({ 'MM-E': 5, 'MM-L': 6, 'DT-E': 7, 'DT-L': 8 })
  // A second cash bill, cancelled the same day: not in the summary, counted as cancelled; stock comes back.
  const second = await callApi(bearer, 'POST', '/v1/sales-invoices', { billType: 'cash', walkIn: { name: 'Cancelled buyer' }, lines: [{ productId: p1, quantity: 1 }], payment: { mode: 'cash' } })
  expect(second.status).toBe(201)
  const cancelled = await callApi(bearer, 'POST', `/v1/sales-invoices/${second.body.id}/cancel`, { reason: 'Wrong bill', version: second.body.version })
  expect(cancelled.status, JSON.stringify(cancelled.body)).toBe(200)
  expect(await stock()).toEqual({ 'MM-E': 5, 'MM-L': 6, 'DT-E': 7, 'DT-L': 8 })

  // ================= 7. Delivery challan =================
  await open(page, 'Delivery challans')
  await page.getByRole('link', { name: 'New challan' }).first().click()
  const challanForm = page.getByRole('form', { name: 'Delivery challan' })
  await page.getByRole('combobox', { name: 'Purpose' }).click()
  const approval = page.getByRole('option', { name: 'On approval' })
  await approval.click({ timeout: 8000 }).catch(async () => {
    console.log('Purpose option click retried through the keyboard (the list re-rendered under the pointer)')
    await page.keyboard.press('ArrowDown')
    await page.keyboard.press('Enter')
  })
  await expect(page.getByRole('combobox', { name: 'Purpose' })).toContainText('On approval')
  await page.getByLabel('Customer', { exact: true }).fill('Sahyadri')
  await page.getByRole('list', { name: 'Matching customers' }).getByRole('button', { name: /Sahyadri Traders/ }).click()
  const searchFor = async (barcode: string) => {
    await page.getByLabel('Scan or search product').fill(barcode)
    await page.getByLabel('Scan or search product').press('Enter')
  }
  await searchFor(P1_BARCODE)
  await expect(challanForm.getByLabel('Quantity (pcs)')).toHaveCount(1)
  await challanForm.getByLabel('Quantity (pcs)').first().fill('5')
  await searchFor(P2_BARCODE)
  await expect(challanForm.getByLabel('Quantity (pcs)')).toHaveCount(2)
  await challanForm.getByLabel('Quantity (pcs)').last().fill('2')
  await challanForm.getByLabel('Notes').fill('For approval at the buyer')
  await scan(page, 'challan form')
  await page.getByRole('button', { name: 'Save challan' }).click()
  await expect(page.getByRole('note')).toContainText('Not a tax invoice')
  const challanUrl = new URL(page.url()).pathname
  const challanId = challanUrl.split('/').pop()!
  const dc = (await callApi(bearer, 'GET', `/v1/delivery-challans/${challanId}`)).body
  expect([dc.status, dc.purpose, dc.customerId, dc.invoices.length]).toEqual(['open', 'on-approval', customerId, 0])
  expect(named(dc.lines).map((l: { itemName: string; batchNumber: string; quantity: number; invoicedQty: number; returnedQty: number; openQty: number }) => [l.itemName, l.batchNumber, l.quantity, l.invoicedQty, l.returnedQty, l.openQty])).toEqual([
    [P1, 'MM-E', 5, 0, 0, 5],
    [P2, 'DT-E', 2, 0, 0, 2],
  ])
  expect(await stock()).toEqual({ 'MM-E': 0, 'MM-L': 6, 'DT-E': 5, 'DT-L': 8 }) // stock left, no invoice exists for it
  expect(((await callApi(bearer, 'GET', '/v1/sales-invoices?pageSize=100')).body.items as { number: string }[]).length).toBe(3) // INV-1, B2C, cancelled: none for the challan
  await scan(page, 'challan, open')

  // Invoice the sold units: 3 of P1 and 1 of P2. P1: 99.99 + IGST 12.00 = 111.99. P2: 125.50 + IGST 22.59 (22.59 exact) = 148.09.
  // Taxable 225.49, IGST 34.59, sum 260.08, round-off -0.08, total 260.00. Stock does not move again.
  await page.getByRole('link', { name: 'Invoice sold units' }).click()
  const invForm = page.getByRole('form', { name: 'Invoice from challan' })
  await choose(page, 'Bill type', 'Credit')
  await invForm.getByRole('group', { name: P1 }).getByLabel(/^Quantity sold/).fill('3')
  await invForm.getByRole('group', { name: P2 }).getByLabel(/^Quantity sold/).fill('1')
  await expect(invForm.getByRole('region', { name: 'Preview' })).toContainText(rs(260))
  await scan(page, 'invoice from challan')
  await invForm.getByRole('button', { name: 'Save invoice' }).click()
  await expect(page.getByRole('heading', { level: 1, name: /^INV\// })).toBeVisible()
  const dcInvoiceUrl = new URL(page.url()).pathname
  const dcInvoice = (await callApi(bearer, 'GET', `/v1${dcInvoiceUrl.replace('/sales/invoices', '/sales-invoices')}`)).body
  expect([dcInvoice.invoiceType, dcInvoice.deliveryChallanId, dcInvoice.taxableTotal, dcInvoice.igstTotal, dcInvoice.roundOff, dcInvoice.grandTotal]).toEqual(['b2b', challanId, 225.49, 34.59, -0.08, 260])
  expect(named(dcInvoice.lines as InvLine[]).map((l) => [l.itemName, l.batchNumber, l.quantity, l.rate, l.taxable, l.tax.igstAmount, l.lineTotal])).toEqual([
    [P1, 'MM-E', 3, 33.33, 99.99, 12, 111.99],
    [P2, 'DT-E', 1, 125.5, 125.5, 22.59, 148.09],
  ])
  expect(await stock()).toEqual({ 'MM-E': 0, 'MM-L': 6, 'DT-E': 5, 'DT-L': 8 }) // no second stock movement
  const dcAfterInvoice = (await callApi(bearer, 'GET', `/v1/delivery-challans/${challanId}`)).body
  expect([dcAfterInvoice.status, dcAfterInvoice.invoices.length]).toEqual(['open', 1])
  expect(named(dcAfterInvoice.lines).map((l: { invoicedQty: number; returnedQty: number; openQty: number }) => [l.invoicedQty, l.returnedQty, l.openQty])).toEqual([[3, 0, 2], [1, 0, 1]])

  // More than is open is refused and nothing changes (2 of P1 are open).
  const overInvoice = await callApi(bearer, 'POST', '/v1/sales-invoices', {
    billType: 'credit',
    customerId,
    deliveryChallanId: challanId,
    lines: [{ deliveryChallanLineId: named(dc.lines)[0]!.id, quantity: 3 }],
  })
  expect([overInvoice.status, overInvoice.body.code]).toEqual([422, 'challan-quantity-exceeded'])
  const overReturn = await callApi(bearer, 'POST', `/v1/delivery-challans/${challanId}/returns`, { lines: [{ deliveryChallanLineId: named(dc.lines)[0]!.id, quantity: 3 }] })
  expect([overReturn.status, overReturn.body.code]).toEqual([422, 'challan-quantity-exceeded'])
  expect(await stock()).toEqual({ 'MM-E': 0, 'MM-L': 6, 'DT-E': 5, 'DT-L': 8 })

  // The invoice from a challan cannot be cancelled: server refusal and the screen's explanation.
  const dcCancel = await callApi(bearer, 'POST', `/v1/sales-invoices/${dcInvoice.id}/cancel`, { reason: 'Should be refused', version: dcInvoice.version })
  expect([dcCancel.status, dcCancel.body.code, dcCancel.body.detail]).toEqual([422, 'invoice-not-cancellable', 'An invoice made from a delivery challan cannot be cancelled. Raise a credit note instead.'])
  await page.goto(dcInvoiceUrl)
  await expect(page.getByRole('button', { name: 'Cancel invoice' })).toHaveCount(0)
  await expect(page.getByText('This invoice is from a delivery challan and cannot be cancelled. Raise a credit note instead.')).toBeVisible()
  await scan(page, 'invoice from a challan')

  // Return the unsold units in two steps: P1 1 through the API (still open), then the rest through the screen (P1 1, P2 1): closed.
  const part = await callApi(bearer, 'POST', `/v1/delivery-challans/${challanId}/returns`, { lines: [{ deliveryChallanLineId: named(dc.lines)[0]!.id, quantity: 1 }] })
  expect([part.status, part.body.status]).toEqual([200, 'open'])
  expect(await stock()).toEqual({ 'MM-E': 1, 'MM-L': 6, 'DT-E': 5, 'DT-L': 8 })
  await page.goto(challanUrl)
  await expect(page.getByRole('link', { name: 'Invoice sold units' })).toBeVisible()
  await page.getByRole('button', { name: 'Return unsold' }).click()
  const returnDialog = page.getByRole('dialog')
  await expect(returnDialog).toBeVisible()
  await scan(page, 'return unsold dialog')
  const boxes = returnDialog.getByRole('textbox')
  await expect(boxes).toHaveCount(2)
  await boxes.nth(0).fill('1')
  await boxes.nth(1).fill('1')
  await returnDialog.getByRole('button', { name: /^Return/ }).click()
  await expect(page.getByText('Unsold stock returned.')).toBeVisible()
  expect(await stock()).toEqual({ 'MM-E': 2, 'MM-L': 6, 'DT-E': 6, 'DT-L': 8 }) // the same batches the stock left from
  const closed = (await callApi(bearer, 'GET', `/v1/delivery-challans/${challanId}`)).body
  expect(closed.status).toBe('closed')
  expect(named(closed.lines).map((l: { invoicedQty: number; returnedQty: number; openQty: number }) => [l.invoicedQty, l.returnedQty, l.openQty])).toEqual([[3, 2, 0], [1, 1, 0]])
  await expect(page.getByRole('button', { name: 'Return unsold' })).toHaveCount(0)
  await expect(page.getByRole('link', { name: 'Invoice sold units' })).toHaveCount(0)
  await expect(page.getByText('Closed', { exact: true }).first()).toBeVisible()
  await scan(page, 'challan, closed')
  const dcPdf = await download(page, 'Download PDF')
  expect(dcPdf.name).toBe(`${closed.number.replaceAll('/', '-')}.pdf`)
  const afterClose = await callApi(bearer, 'POST', `/v1/delivery-challans/${challanId}/returns`, { lines: [{ deliveryChallanLineId: named(dc.lines)[1]!.id, quantity: 1 }] })
  expect([afterClose.status, afterClose.body.code]).toEqual([422, 'challan-closed'])
  const afterCloseInvoice = await callApi(bearer, 'POST', '/v1/sales-invoices', { billType: 'credit', customerId, deliveryChallanId: challanId, lines: [{ deliveryChallanLineId: named(dc.lines)[1]!.id, quantity: 1 }] })
  expect([afterCloseInvoice.status, afterCloseInvoice.body.code]).toEqual([422, 'challan-closed'])
  console.log(`closed challan, another invoice: ${afterCloseInvoice.body.code}`)
  await open(page, 'Delivery challans')
  await expect(page.getByRole('table', { name: /challans/i })).toContainText(closed.number)
  await scan(page, 'challan list')

  // ================= 8. Sales tax summary against hand totals =================
  // B2B invoices: INV-1 + the challan invoice: 2 documents, taxable 599.49 + 225.49 = 824.98, IGST 101.91 + 34.59 = 136.50, total 701 + 260 = 961.
  // B2B credit notes: 3, taxable 599.49, IGST 101.91, total 702.   Net: 225.49, 34.59, 259.
  // B2C invoices: 1, taxable 66.66, CGST 4.00, SGST 4.00, total 75.   Credit notes: 1, 33.33, 2.00, 2.00, 37.   Net: 33.33, 2.00, 2.00, 38.
  // Together: taxable 258.82, CGST 2.00, SGST 2.00, IGST 34.59, total 297.   Cancelled invoices left out: 1.
  const summary = (await callApi(bearer, 'GET', `/v1/sales/tax-summary?fromDate=${today}&toDate=${today}`)).body
  const row = (type: string) => summary.rows.find((r: { invoiceType: string }) => r.invoiceType === type)
  const amounts = (a: { count: number; taxable: number; cgst: number; sgst: number; igst: number; total: number }) => [a.count, a.taxable, a.cgst, a.sgst, a.igst, a.total]
  expect(amounts(row('b2b').invoices)).toEqual([2, 824.98, 0, 0, 136.5, 961])
  expect(amounts(row('b2b').creditNotes)).toEqual([3, 599.49, 0, 0, 101.91, 702])
  expect([row('b2b').net.taxable, row('b2b').net.cgst, row('b2b').net.sgst, row('b2b').net.igst, row('b2b').net.total]).toEqual([225.49, 0, 0, 34.59, 259])
  expect(amounts(row('b2c').invoices)).toEqual([1, 66.66, 4, 4, 0, 75])
  expect(amounts(row('b2c').creditNotes)).toEqual([1, 33.33, 2, 2, 0, 37])
  expect([row('b2c').net.taxable, row('b2c').net.cgst, row('b2c').net.sgst, row('b2c').net.igst, row('b2c').net.total]).toEqual([33.33, 2, 2, 0, 38])
  expect([summary.total.taxable, summary.total.cgst, summary.total.sgst, summary.total.igst, summary.total.total, summary.cancelledCount]).toEqual([258.82, 2, 2, 34.59, 297, 1])
  await open(page, 'Sales tax summary')
  await page.getByLabel('From date').fill(today)
  await page.getByLabel('To date').fill(today)
  const taxTable = page.getByRole('table', { name: 'Sales tax summary' })
  await expect(taxTable.getByRole('row', { name: /^B2B/ })).toContainText(rs(824.98))
  await expect(taxTable.getByRole('row', { name: /^B2B/ })).toContainText(rs(961))
  await expect(taxTable.getByRole('row', { name: /^B2B/ })).toContainText(rs(702))
  await expect(taxTable.getByRole('row', { name: /^B2B/ })).toContainText(rs(259))
  await expect(taxTable.getByRole('row', { name: /^B2C/ })).toContainText(rs(66.66))
  await expect(taxTable.getByRole('row', { name: /^B2C/ })).toContainText(rs(37))
  await expect(taxTable.getByRole('row', { name: /^B2C/ })).toContainText(rs(38))
  await expect(taxTable.getByRole('row', { name: /^Total/ })).toContainText(rs(297))
  await expect(taxTable.getByRole('row', { name: /^Total/ })).toContainText(rs(258.82))
  await expect(page.getByText('Cancelled invoices (left out): 1')).toBeVisible()
  await scan(page, 'sales tax summary')

  // Turnover (no GST): B2B 824.98 - 599.49 = 225.49; B2C 66.66 - 33.33 = 33.33; total 258.82.
  const turnover2 = (await callApi(bearer, 'GET', '/v1/sales/turnover')).body
  expect([turnover2.net.b2b, turnover2.net.b2c, turnover2.net.total, turnover2.creditNotes.b2b, turnover2.creditNotes.b2c, turnover2.creditNotes.total]).toEqual([225.49, 33.33, 258.82, 599.49, 33.33, 632.82])
  await open(page, 'Sales invoices')
  const turnoverCard = page.getByRole('region', { name: 'Turnover' })
  await expect(turnoverCard).toContainText(rs(225.49))
  await expect(turnoverCard).toContainText(rs(33.33))
  await expect(turnoverCard).toContainText(rs(258.82))
  await scan(page, 'invoice list with turnover')

  // Ledger and ageing at the end: 701 - 702 + 260 = 259.00; the challan invoice is not due for 30 days.
  const ledgerEnd = (await callApi(bearer, 'GET', `/v1/customers/${customerId}/ledger`)).body
  expect(ledgerEnd.closingBalance).toBe(259)
  expect((await ageing()).row).toEqual([260, 0, 0, 0, 0, 1, 259])
  await page.goto(`/sales/customers/${customerId}?tab=ledger`)
  await expect(page.getByRole('table', { name: 'Customer ledger' })).toContainText(rs(259))
  await scan(page, 'customer ledger, end')

  // ================= 9. A second company sees none of it =================
  const idsOfFirst = { creditNote: cn3.id as string, challan: challanId, invoice: inv1.id as string, customer: customerId, stockItem: stockIds[P1]! }
  const other = await device(browser)
  await other.page.goto('/login')
  await acceptInvite(other.page, otherEmail, otherPhrase)
  await signIn(other.page, otherEmail, otherPhrase)
  const otherBearer = await bearerOf(other.page)
  const empty = async (path: string) => {
    const r = await callApi(otherBearer, 'GET', path)
    expect(r.status, path).toBe(200)
    return r.body
  }
  expect((await empty('/v1/credit-notes')).items).toEqual([])
  expect((await empty('/v1/delivery-challans')).items).toEqual([])
  expect((await empty('/v1/sales-invoices')).items).toEqual([])
  const otherSummary = await empty(`/v1/sales/tax-summary?fromDate=${today}&toDate=${today}`)
  expect([otherSummary.total.total, otherSummary.cancelledCount, amounts(otherSummary.rows[0].invoices)[0], amounts(otherSummary.rows[1].creditNotes)[0]]).toEqual([0, 0, 0, 0])
  const notFound = async (method: string, path: string, body?: unknown) => {
    const r = await callApi(otherBearer, method, path, body)
    expect([path, r.status]).toEqual([path, 404])
  }
  await notFound('GET', `/v1/credit-notes/${idsOfFirst.creditNote}`)
  await notFound('GET', `/v1/credit-notes/${idsOfFirst.creditNote}/pdf`)
  await notFound('GET', `/v1/delivery-challans/${idsOfFirst.challan}`)
  await notFound('GET', `/v1/delivery-challans/${idsOfFirst.challan}/pdf`)
  await notFound('GET', `/v1/sales-invoices/${idsOfFirst.invoice}`)
  await notFound('GET', `/v1/customers/${idsOfFirst.customer}/ledger`)
  await notFound('POST', '/v1/credit-notes', { salesInvoiceId: idsOfFirst.invoice, reason: 'Not mine', lines: [{ salesInvoiceLineId: l1!.id, quantity: 1 }] })
  await notFound('POST', `/v1/delivery-challans/${idsOfFirst.challan}/returns`, { lines: [{ deliveryChallanLineId: named(dc.lines)[0]!.id, quantity: 1 }] })
  const foreignInvoice = await callApi(otherBearer, 'POST', '/v1/sales-invoices', { billType: 'credit', customerId: idsOfFirst.customer, deliveryChallanId: idsOfFirst.challan, lines: [{ deliveryChallanLineId: named(dc.lines)[0]!.id, quantity: 1 }] })
  expect([404, 422]).toContain(foreignInvoice.status)
  console.log(`other company invoicing the first company's challan: ${foreignInvoice.status} ${foreignInvoice.body.code}`)
  expect((await callApi(bearer, 'GET', '/v1/credit-notes')).body.items).toHaveLength(4)
  expect(await stock()).toEqual({ 'MM-E': 2, 'MM-L': 6, 'DT-E': 6, 'DT-L': 8 }) // untouched by the other company's attempts
  // On screen: the lists are empty and a pasted address of the first company's credit note shows nothing of it.
  await other.page.goto('/sales/credit-notes')
  await expect(other.page.getByRole('heading', { level: 1, name: 'Credit notes' })).toBeVisible()
  await expect(other.page.locator('main')).not.toContainText('CN/')
  await scan(other.page, 'other company, credit notes')
  await other.page.goto(`/sales/credit-notes/${idsOfFirst.creditNote}`)
  await expect(other.page.getByText(/not found|could not be loaded|doesn't exist|no longer/i).first()).toBeVisible()
  await expect(other.page.locator('main')).not.toContainText(byNumber[2]!.number)
  await other.page.goto('/sales/challans')
  await expect(other.page.locator('main')).not.toContainText('DC/')
  await other.context.close()

  await admin.context.close()
  console.log(`axe findings: ${JSON.stringify(axeFindings)}`)
  expect(axeFindings).toEqual([])
  expect(failures).toEqual([])
})
