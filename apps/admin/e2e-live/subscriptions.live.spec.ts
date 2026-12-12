// Journey J-6 (UI-032, WB-1.2.4): the MS-1.2 subscription lifecycle against the real API, database and Mailpit, through
// the screens. It creates a plan and a company and saves the billing settings: THROWAWAY stack only.
// The server clock cannot be moved, so the test moves the dates of its own company's subscription and invoices in the
// database and restarts the API, which runs the daily jobs when it starts. It therefore starts and stops the API itself.
// Needs: LIVE_SUPER_EMAIL, LIVE_PASSWORD, LIVE_MAILPIT (as J-5), the admin app at LIVE_BASE proxying to LIVE_API_URL,
//   LIVE_API_DLL  full path of the built Kalgee.Api.dll; the API gets this shell's environment (no API may be running),
//   LIVE_PSQL     a command that runs the SQL on its standard input against the throwaway database, as its owner, and
//                 prints bare values (psql with -qtA -v ON_ERROR_STOP=1).
import { execSync, spawn, type ChildProcess } from 'node:child_process'
import { randomBytes } from 'node:crypto'
import { dirname } from 'node:path'
import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Browser, type Page } from '@playwright/test'

const env = (name: string) => {
  const value = process.env[name]
  if (!value) throw new Error(`${name} is not set`)
  return value
}
test.skip(!process.env.LIVE_API_DLL || !process.env.LIVE_PSQL, 'needs a live throwaway stack (LIVE_API_DLL, LIVE_PSQL)')

const BASE = process.env.LIVE_BASE ?? 'http://localhost:5183'
const API = process.env.LIVE_API_URL ?? 'http://localhost:5000'
const RUN = randomBytes(3).toString('hex')
const COMPANY = `Lifecycle ${RUN}`
const PLAN = `Five staff ${RUN}`
const mail = (who: string) => `${who}-${RUN}@verify.example.test`
const phrase = () => `t-${randomBytes(18).toString('base64url')}`
const letters = (count: number) => Array.from(randomBytes(count), (byte) => String.fromCharCode(65 + (byte % 26))).join('')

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

/** The output of the statements: bare values. */
const sql = (statement: string) => execSync(env('LIVE_PSQL'), { input: statement, encoding: 'utf8' }).trim()

// The only values put into SQL are this run's own company name (hex suffix) and whole numbers.
const ownCompany = `(select id from companies where name = '${COMPANY}')`

/**
 * Moves this company's subscription (and its invoices with it) so that it ends in `days` days, restarts the API and
 * waits for the expiry job.
 */
async function setDaysToEnd(days: number, status: string) {
  await stopApi()
  const today = `(now() at time zone 'Asia/Kolkata')::date`
  const shift = `(select end_date - (${today} + ${days}) from subscriptions where company_id = ${ownCompany})`
  sql(`begin;
update subscription_invoices set period_start = period_start - ${shift}, period_end = period_end - ${shift} where company_id = ${ownCompany};
update subscriptions set start_date = start_date - ${shift}, end_date = end_date - ${shift} where company_id = ${ownCompany};
commit;`)
  await startApi()
  await expect
    .poll(() => sql(`select 'status=' || status from subscriptions where company_id = ${ownCompany};`), { timeout: 30_000 })
    .toContain(`status=${status}`)
}

// One client address per browser: the API trusts X-Forwarded-For from the loopback dev proxy (rate limits are per address).
let address = 0
const failures: string[] = []
async function device(browser: Browser) {
  const context = await browser.newContext({ baseURL: BASE, extraHTTPHeaders: { 'X-Forwarded-For': `10.60.${process.pid % 200}.${++address}` } })
  const page = await context.newPage()
  page.on('response', (r) => {
    const path = new URL(r.url()).pathname
    // While the API is down the dev proxy answers 5xx itself: count only what the running API said.
    if (api && path.startsWith('/v1/') && r.status() >= 500) failures.push(`${r.status()} ${path}`)
  })
  return { context, page }
}

async function signIn(page: Page, identifier: string, password: string) {
  await page.getByLabel('Email or mobile number').fill(identifier)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
}

const dashboard = (page: Page) => expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()

async function scan(page: Page, state: string) {
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  await page.waitForTimeout(400)
  const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze()
  expect(result.violations.map((v) => `${state}: ${v.id} (${v.impact})`)).toEqual([])
}

async function open(page: Page, link: string) {
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: link, exact: true }).click()
}

async function choose(page: Page, combobox: string, option: string) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: true }).click()
}

async function recordPayment(page: Page, number: string) {
  const dialog = page.getByRole('dialog')
  await page.getByRole('button', { name: `Record payment for ${number}` }).click()
  await choose(page, 'Payment method', 'Bank transfer')
  await dialog.getByLabel('Reference').fill(`NEFT ${RUN}`)
  await scan(page, 'record payment')
  await dialog.getByRole('button', { name: 'Record payment' }).click()
  await expect(dialog).toHaveCount(0)
  await expect(page.getByRole('button', { name: `Record payment for ${number}` })).toHaveCount(0)
}

const dueInvoice = () => sql(`select number from subscription_invoices where company_id = ${ownCompany} and status = 'issued';`)

async function acceptInvite(page: Page, to: string, password: string) {
  const mailpit = env('LIVE_MAILPIT')
  let link = ''
  await expect
    .poll(
      async () => {
        const found = (await (await fetch(`${mailpit}/api/v1/search?query=${encodeURIComponent(`to:${to}`)}`)).json()) as { messages: { ID: string }[] }
        // Newest first, and a later mail (for example "Payment received") may be newer than the invite.
        for (const { ID } of found.messages) {
          const message = (await (await fetch(`${mailpit}/api/v1/message/${ID}`)).json()) as { Text: string }
          link = /https?:\/\/\S+\/reset-password\?token=[A-Za-z0-9_%-]+/.exec(message.Text)?.[0] ?? ''
          if (link) break
        }
        return link !== ''
      },
      { timeout: 20_000 },
    )
    .toBe(true)
  expect(new URL(link).origin).toBe(BASE)
  await page.goto(link)
  await page.getByLabel('New password', { exact: true }).fill(password)
  await page.getByLabel('Confirm new password').fill(password)
  await page.getByRole('button', { name: 'Set password' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
}

test.afterAll(stopApi)

test('@WB-1.2.4 J-6: plan, invoice, staff limit, reminder, grace, suspension and reactivation', async ({ browser }) => {
  test.setTimeout(8 * 60_000)
  await startApi()
  const adminEmail = mail('kiran')
  const adminPhrase = phrase()
  const gstin = completeGstin(`24${letters(5)}${String(randomBytes(2).readUInt16BE() % 10000).padStart(4, '0')}Z1Z`)

  const owner = await device(browser)
  await owner.page.goto('/login')
  await signIn(owner.page, env('LIVE_SUPER_EMAIL'), env('LIVE_PASSWORD'))
  await dashboard(owner.page)

  // A plan with 5 staff.
  await open(owner.page, 'Plans')
  await owner.page.getByRole('link', { name: 'New plan' }).click()
  await owner.page.getByLabel('Plan name', { exact: true }).fill(PLAN)
  const monthly = owner.page.getByRole('group', { name: 'Monthly' })
  await monthly.getByLabel('Price (INR)').fill('999')
  await monthly.getByLabel('Grace days').fill('3')
  await monthly.getByLabel('Staff limit').fill('5')
  await monthly.getByRole('checkbox', { name: 'Staff', exact: true }).click()
  await monthly.getByRole('checkbox', { name: /^Roles/ }).click()
  await owner.page.getByRole('button', { name: 'Create plan' }).click()
  await expect(owner.page.getByRole('link', { name: PLAN, exact: true })).toBeVisible()

  // Company, Admin and plan.
  await open(owner.page, 'Companies')
  await owner.page.getByRole('link', { name: 'New company' }).click()
  await owner.page.getByLabel('Company name').fill(COMPANY)
  await owner.page.getByLabel('GSTIN').fill(gstin)
  await owner.page.getByLabel('Address line 1').fill('12 Market Road')
  await owner.page.getByLabel('City').fill('Ahmedabad')
  await owner.page.getByLabel('Pincode').fill('380001')
  await owner.page.getByLabel('Contact email').fill('office@verify.example.test')
  await owner.page.getByLabel('Contact phone').fill('+91 79 4000 0000')
  await owner.page.getByRole('button', { name: 'Create company' }).click()
  await expect(owner.page.getByRole('heading', { name: COMPANY, level: 1 })).toBeVisible()
  await owner.page.getByRole('tab', { name: 'Company Admin' }).click()
  await owner.page.getByRole('button', { name: 'Create Admin' }).click()
  await owner.page.getByLabel('Full name').fill('Kiran Patel')
  await owner.page.getByLabel('Email').fill(adminEmail)
  await choose(owner.page, 'Admin role', 'Company Admin – full')
  await owner.page.getByRole('button', { name: 'Create Admin' }).click()
  await expect(owner.page.getByRole('button', { name: 'Reset credentials' })).toBeVisible()
  await owner.page.getByRole('tab', { name: 'Subscription' }).click()
  await owner.page.getByRole('button', { name: 'Assign plan' }).click()
  await choose(owner.page, 'Plan', PLAN)
  await owner.page.getByRole('dialog').getByLabel('Reason').fill('First plan')
  await owner.page.getByRole('dialog').getByRole('button', { name: 'Assign plan' }).click()
  await expect(owner.page.getByRole('table', { name: 'Subscription history' })).toContainText('Assigned')

  // Invoice issued and paid.
  await open(owner.page, 'Billing')
  await owner.page.getByRole('tab', { name: 'Billing settings' }).click()
  await owner.page.getByLabel('Legal name').fill('Example Platform Services')
  await owner.page.getByLabel('GSTIN').fill('24AAAAA0000A1Z8')
  await owner.page.getByLabel('Address').fill('1 Sample Street, Ahmedabad 380001')
  await owner.page.getByLabel('SAC code').fill('998314')
  await owner.page.getByLabel('GST rate (%)').fill('18')
  await owner.page.getByLabel('Invoice number prefix').fill('KLG')
  await owner.page.getByRole('button', { name: 'Save billing settings' }).click()
  await expect(owner.page.getByText('Billing settings saved.')).toBeVisible()
  await owner.page.getByRole('tab', { name: 'Invoices' }).click()
  await owner.page.getByRole('button', { name: 'Issue invoice' }).click()
  await choose(owner.page, 'Company', COMPANY)
  await owner.page.getByRole('dialog').getByLabel('Period start date').fill(sql(`select start_date from subscriptions where company_id = ${ownCompany};`))
  await owner.page.getByRole('dialog').getByRole('button', { name: 'Issue invoice' }).click()
  await expect(owner.page.getByRole('dialog')).toHaveCount(0)
  await recordPayment(owner.page, dueInvoice())
  await owner.context.close()

  // The 6th staff user is refused.
  const admin = await device(browser)
  await acceptInvite(admin.page, adminEmail, adminPhrase)
  await signIn(admin.page, adminEmail, adminPhrase)
  await dashboard(admin.page)
  await open(admin.page, 'Roles')
  await admin.page.getByRole('link', { name: 'Add role' }).click()
  await admin.page.getByLabel('Name').fill('Store assistant')
  await admin.page.getByRole('checkbox', { name: 'Staff: View' }).click()
  await admin.page.getByRole('button', { name: 'Save role' }).click()
  await expect(admin.page.getByRole('link', { name: 'Store assistant', exact: true })).toBeVisible()
  await open(admin.page, 'Staff')
  for (let n = 1; n <= 6; n++) {
    await admin.page.getByRole('link', { name: 'Add staff' }).click()
    await admin.page.getByLabel('Full name').fill(`Staff ${n}`)
    await admin.page.getByLabel('Email').fill(mail(`staff${n}`))
    await admin.page.getByRole('checkbox', { name: 'Store assistant' }).click()
    await admin.page.getByRole('button', { name: 'Add staff member' }).click()
    if (n <= 5) await expect(admin.page.getByRole('link', { name: `Staff ${n}`, exact: true })).toBeVisible()
  }
  await expect(admin.page.getByRole('alert')).toContainText('5 in use, the plan allows 5. Upgrade the plan')
  await scan(admin.page, 'staff limit')

  // Reminder, then grace with the banner. The session is kept by the refresh cookie over the API restart.
  await setDaysToEnd(3, 'active')
  await expect.poll(() => dueInvoice(), { timeout: 30_000, message: 'no renewal invoice' }).not.toBe('')
  await admin.page.goto('/')
  await admin.page.getByRole('button', { name: /^Notifications, \d+ unread$/ }).click()
  await expect(admin.page.getByRole('dialog').getByRole('button', { name: /Your subscription ends in 3 days/ })).toBeVisible()
  await scan(admin.page, 'reminder')
  await setDaysToEnd(-1, 'grace')
  await admin.page.goto('/')
  await expect(admin.page.getByText(/subscription has expired\. Renew it now/)).toBeVisible()
  await scan(admin.page, 'grace banner')

  // Suspended: the session ends and sign-in is refused.
  await setDaysToEnd(-4, 'expired')
  await admin.page.goto('/')
  await expect(admin.page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  await signIn(admin.page, adminEmail, adminPhrase)
  await expect(admin.page.getByRole('alert')).toContainText("Your company's access is suspended.")
  await scan(admin.page, 'sign-in refused')

  // A recorded payment reactivates the company.
  const back = await device(browser)
  await back.page.goto('/login')
  await signIn(back.page, env('LIVE_SUPER_EMAIL'), env('LIVE_PASSWORD'))
  await dashboard(back.page)
  await open(back.page, 'Billing')
  await back.page.getByRole('tab', { name: 'Invoices' }).click()
  await recordPayment(back.page, dueInvoice())
  await open(back.page, 'Companies')
  await back.page.getByRole('link', { name: COMPANY }).click()
  await back.page.getByRole('tab', { name: 'Subscription' }).click()
  await expect(back.page.locator('dt:text-is("Status") + dd')).toHaveText('Active')
  await scan(back.page, 'reactivated subscription')
  await signIn(admin.page, adminEmail, adminPhrase)
  await dashboard(admin.page)
  await expect(admin.page.getByText(/subscription has expired/)).toHaveCount(0)

  expect(failures).toEqual([])
  await back.context.close()
  await admin.context.close()
})
