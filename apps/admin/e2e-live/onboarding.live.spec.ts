// Journey J-7 (UI-043, UI-T-044, WB-1.3.4, TS-020 step 1): a company set up from zero against the real API, database and
// Mailpit, through the screens only, with the import files of docs/demo/data/MS-1.3 (the steps of docs/demo/MS-1.3.md).
// It creates a plan, the global category "Food" when it is missing, a company and two users: THROWAWAY stack only.
// Needs: LIVE_SUPER_EMAIL, LIVE_PASSWORD (its seeded Super Admin), LIVE_MAILPIT, the admin app at LIVE_BASE, and an API
// with `Secrets:MasterKey` set (the bank account number and the WhatsApp key are stored encrypted).
import { randomBytes, randomInt } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Browser, type Page } from '@playwright/test'

const env = (name: string) => {
  const value = process.env[name]
  if (!value) throw new Error(`${name} is not set`)
  return value
}
test.skip(!process.env.LIVE_SUPER_EMAIL, 'needs a live throwaway stack (LIVE_* variables)')

const BASE = process.env.LIVE_BASE ?? 'http://localhost:5183'
const RUN = randomBytes(3).toString('hex')
const COMPANY = `Onboarding ${RUN}`
const PLAN = `Setup five ${RUN}`
const ADMIN = 'Meera Demo'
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

const demoPath = (entity: string) => fileURLToPath(new URL(`../../../docs/demo/data/MS-1.3/${entity}.csv`, import.meta.url))
/** The data lines of a demo file; they hold no quoted value. */
const demoLines = (entity: string) => readFileSync(demoPath(entity), 'utf8').trim().split(/\r?\n/).slice(1)

// One client address per browser: the API trusts X-Forwarded-For from the loopback dev proxy (rate limits are per address).
let address = 0
async function device(browser: Browser) {
  const context = await browser.newContext({ baseURL: BASE, acceptDownloads: true, extraHTTPHeaders: { 'X-Forwarded-For': `10.70.${process.pid % 200}.${++address}` } })
  const page = await context.newPage()
  const failures: string[] = []
  const confirms: string[] = []
  page.on('response', (r) => {
    const path = new URL(r.url()).pathname
    if (path.startsWith('/v1/') && r.status() >= 500) failures.push(`${r.status()} ${path}`)
  })
  page.on('request', (r) => {
    if (r.method() === 'POST' && r.url().endsWith('/confirm')) confirms.push(r.url())
  })
  return { context, page, failures, confirms }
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
        if (!found.messages.length) return false
        const message = (await (await fetch(`${mailpit}/api/v1/message/${found.messages[0].ID}`)).json()) as { Text: string }
        link = /https?:\/\/\S+\/reset-password\?token=[A-Za-z0-9_%-]+/.exec(message.Text)?.[0] ?? ''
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

async function scan(page: Page, state: string) {
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  await page.waitForTimeout(400)
  const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze()
  expect(result.violations.map((v) => `${state}: ${v.id} (${v.impact})`)).toEqual([])
}

const menu = (page: Page) => page.getByRole('navigation', { name: 'Main' })
const open = (page: Page, link: string) => menu(page).getByRole('link', { name: link, exact: true }).click()
const loaded = async (page: Page) => {
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await expect(page.getByRole('status', { name: /^Loading/ })).toHaveCount(0)
}

async function choose(page: Page, combobox: string, option: string | RegExp) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: typeof option === 'string' }).click()
}

/** From a master list: opens the wizard and uploads the demo file of that master. */
async function upload(page: Page, entity: string) {
  // The new list first: until then the "Import" link on screen is still the one of the page before.
  await expect(page.getByRole('heading', { level: 1, name: entity[0]!.toUpperCase() + entity.slice(1), exact: true })).toBeVisible()
  await page.getByRole('main').getByRole('link', { name: 'Import' }).first().click()
  await page.getByLabel('File', { exact: true }).setInputFiles(demoPath(entity))
  await page.getByRole('button', { name: 'Upload and check' }).click()
  await expect(page.getByRole('table', { name: 'Rows of the file' })).toBeVisible({ timeout: 30_000 })
}

async function confirmImport(page: Page, count: number) {
  await page.getByRole('button', { name: 'Confirm import' }).click()
  const dialog = page.getByRole('alertdialog')
  await expect(dialog).toContainText(`Import ${count} valid rows; 0 invalid rows are skipped.`)
  // A double click: the second confirmation must not be sent.
  await dialog.getByRole('button', { name: 'Import' }).dblclick()
  await expect(page.getByText('Import completed.')).toBeVisible({ timeout: 30_000 })
  await expect(page.getByText(`${count} created, 0 updated, 0 unchanged, 0 skipped.`)).toBeVisible()
  await expect(page.getByRole('button', { name: 'Confirm import' })).toBeDisabled()
}

async function importDemoFile(page: Page, entity: string) {
  const count = demoLines(entity).length
  await upload(page, entity)
  await expect(page.getByText(`${count} rows: ${count} valid, 0 invalid`)).toBeVisible()
  await confirmImport(page, count)
  await page.getByRole('link', { name: `Back to ${entity}` }).click()
  return count
}

test('@WB-1.3.4 J-7: a company set up from zero', async ({ browser }) => {
  test.setTimeout(6 * 60_000)
  const adminEmail = mail('meera')
  const staffEmail = mail('ravi')
  const adminPhrase = phrase()
  const staffPhrase = phrase()
  const key = `k-${randomBytes(18).toString('base64url')}`
  const accountNumber = `00${randomInt(1_000_000_000, 9_999_999_999)}`
  const gstin = completeGstin(`24${letters(5)}${String(randomInt(10_000)).padStart(4, '0')}Z1Z`)

  // The Super Admin: a plan with five staff, the company, its Company Admin, the global category and the assignment.
  const owner = await device(browser)
  await owner.page.goto('/login')
  await signIn(owner.page, env('LIVE_SUPER_EMAIL'), env('LIVE_PASSWORD'))
  await open(owner.page, 'Plans')
  await owner.page.getByRole('link', { name: 'New plan' }).click()
  await owner.page.getByLabel('Plan name', { exact: true }).fill(PLAN)
  const monthly = owner.page.getByRole('group', { name: 'Monthly' })
  await monthly.getByLabel('Price (INR)').fill('999')
  await monthly.getByLabel('Staff limit').fill('5')
  for (const module of ['Staff', 'Roles', 'Categories', 'Brands', 'Units', 'Suppliers', 'Tax']) {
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
  await loaded(owner.page)
  // Enabled once the list is there, so the count below is not taken from an empty page.
  await expect(owner.page.getByRole('button', { name: 'New category' })).toBeEnabled()
  if ((await owner.page.getByRole('button', { name: 'Edit Food', exact: true }).count()) === 0) {
    await owner.page.getByRole('button', { name: 'New category' }).click()
    await owner.page.getByRole('dialog').getByLabel('Name').fill('Food')
    await choose(owner.page, 'Compliance profile', 'Food (FSSAI)')
    await owner.page.getByRole('dialog').getByRole('button', { name: 'Create category' }).click()
    await expect(owner.page.getByRole('button', { name: 'Edit Food', exact: true })).toBeVisible()
  }
  await scan(owner.page, 'global categories')
  await open(owner.page, 'Companies')
  await owner.page.getByRole('link', { name: COMPANY }).click()
  await owner.page.getByRole('tab', { name: 'Subscription' }).click()
  await owner.page.getByRole('button', { name: 'Assign plan' }).click()
  await choose(owner.page, 'Plan', PLAN)
  await owner.page.getByRole('dialog').getByLabel('Reason').fill('First plan')
  await owner.page.getByRole('dialog').getByRole('button', { name: 'Assign plan' }).click()
  await expect(owner.page.getByRole('dialog')).toHaveCount(0)
  await expect(owner.page.getByRole('table', { name: 'Subscription history' })).toContainText('Assigned')
  expect(owner.failures).toEqual([])
  await owner.context.close()

  // The Company Admin: password, profile and settings.
  const admin = await device(browser)
  const page = admin.page
  const sheet = page.getByRole('dialog')
  await acceptInvite(page, adminEmail, adminPhrase)
  await signIn(page, adminEmail, adminPhrase)
  await expect(page.getByTestId('company-name')).toHaveText(COMPANY)
  await open(page, 'Company')
  await page.getByLabel('Address line 2').fill('Near Test Tower')
  await page.getByRole('button', { name: 'Save profile' }).click()
  await expect(page.getByText('Profile saved.')).toBeVisible()
  await scan(page, 'company profile')
  await page.getByRole('tab', { name: 'Bank' }).click()
  await page.getByLabel('Bank name').fill('Sample Bank')
  await page.getByLabel('Branch').fill('Test Branch')
  await page.getByLabel('IFSC').fill('ABCD0123456')
  await page.getByLabel('Account holder').fill(COMPANY)
  await page.getByLabel('Account number', { exact: true }).fill(accountNumber)
  await page.getByRole('button', { name: 'Save bank details' }).click()
  await expect(page.getByText('Bank details saved.')).toBeVisible()
  await page.reload()
  await expect(page.getByText(`Saved, ends in ${accountNumber.slice(-4)}`)).toBeVisible()
  // A boolean, so a failure does not print the page or the number.
  expect((await page.content()).includes(accountNumber), 'the full account number is on the page').toBe(false)
  await page.getByRole('tab', { name: 'Invoices' }).click()
  await page.getByLabel('Invoice prefix').fill('LKS')
  await page.getByRole('button', { name: 'Save invoice settings' }).click()
  await expect(page.getByLabel('Next number preview')).toHaveValue(/^LKS\/.+\/00001$/)
  await page.getByRole('tab', { name: 'Alerts' }).click()
  await page.getByLabel('Alert 1 (days before)').fill('60')
  await page.getByLabel('Alert 2 (days before)').fill('30')
  await page.getByLabel('Alert 3 (days before)').fill('7')
  await page.getByLabel('Approval value (₹)').fill('7500')
  await page.getByRole('button', { name: 'Save alert settings' }).click()
  await expect(page.getByText('Alert settings saved.')).toBeVisible()
  await page.getByRole('tab', { name: 'Stock rules' }).click()
  for (const rule of ['First expiry, first out (FEFO)', 'No negative stock']) await expect(page.getByText(rule, { exact: true })).toBeVisible()
  await expect(page.getByText('Always on', { exact: true })).toHaveCount(2)
  await choose(page, 'Raw material cost basis', 'Latest price')
  await page.getByRole('button', { name: 'Save price basis' }).click()
  await expect(page.getByText('Price basis saved.')).toBeVisible()
  await page.reload()
  await expect(page.getByRole('combobox', { name: 'Raw material cost basis' })).toHaveText('Latest price')

  // WhatsApp: on without a key it is inactive; with a key it is active and only the end of the key comes back.
  await open(page, 'Master Configuration')
  const whatsapp = page.getByRole('row').filter({ has: page.getByRole('switch', { name: 'WhatsApp' }) })
  await whatsapp.getByRole('button', { name: 'Configure WhatsApp' }).click()
  await sheet.getByLabel('Provider').fill('Sample Provider')
  await sheet.getByLabel('Phone number ID').fill('100200')
  await sheet.getByRole('button', { name: 'Save' }).click()
  await expect(sheet).toHaveCount(0)
  await expect(whatsapp.getByText('Switched off', { exact: true })).toBeVisible()
  await whatsapp.getByRole('switch').click()
  await expect(whatsapp.getByText('Keys needed', { exact: true })).toBeVisible()
  await expect(whatsapp.getByText('Inactive', { exact: true })).toBeVisible()
  await whatsapp.getByRole('button', { name: 'Configure WhatsApp' }).click()
  await sheet.getByLabel('API key', { exact: true }).fill(key)
  await sheet.getByRole('button', { name: 'Save' }).click()
  await expect(sheet).toHaveCount(0)
  await expect(whatsapp.getByText('Active', { exact: true })).toBeVisible()
  await whatsapp.getByRole('button', { name: 'Configure WhatsApp' }).click()
  await expect(sheet.getByText(`Saved, ends in ${key.slice(-4)}`)).toBeVisible()
  expect((await page.content()).includes(key), 'the full key is on the page').toBe(false)
  await page.keyboard.press('Escape')
  await scan(page, 'master configuration')

  await open(page, 'Subscription')
  const plan = page.getByRole('region', { name: 'Your plan' })
  await expect(plan).toContainText(PLAN)
  await expect(plan.getByText('Staff 0 of 5')).toBeVisible()
  await expect(plan.locator('dt:text-is("Renewal date") + dd')).toHaveText(/^\d{1,2} \w+ \d{4}$/)
  await scan(page, 'subscription')

  // Units from the demo file: one row names an unknown unit; it is fixed, checked again and confirmed once.
  await open(page, 'Units')
  const total = demoLines('units').length
  await upload(page, 'units')
  await expect(page.getByText(`${total} rows: ${total - 1} valid, 1 invalid`)).toBeVisible()
  const bad = page.getByRole('row').filter({ hasText: 'No saved unit and no valid row of the file has this code.' })
  await expect(bad).toHaveCount(1)
  await expect(bad).toContainText('crate')
  await scan(page, 'import preview')
  await bad.getByRole('button', { name: /^Fix row/ }).click()
  await expect(sheet.getByLabel('convertsTo')).toHaveValue('pices')
  await sheet.getByLabel('convertsTo').fill('pcs')
  await sheet.getByRole('button', { name: 'Save row' }).click()
  await expect(page.getByText(`${total} rows: ${total} valid, 0 invalid`)).toBeVisible()
  await page.getByRole('button', { name: 'Re-validate' }).click()
  // The same counts are on the page before and after: wait for the check to start and to end.
  await expect(page.getByText('Checking the rows')).toBeVisible()
  await expect(page.getByText('Checking the rows')).toHaveCount(0, { timeout: 30_000 })
  await expect(page.getByText(`${total} rows: ${total} valid, 0 invalid`)).toBeVisible()
  await confirmImport(page, total)
  // Opened again, the finished job cannot be confirmed a second time.
  await page.reload()
  await expect(page.getByRole('button', { name: 'Confirm import' })).toBeDisabled()
  expect(admin.confirms).toHaveLength(1)
  await page.getByRole('link', { name: 'Back to units' }).click()
  const units = page.getByRole('table', { name: 'Units' })
  await expect(units.getByRole('row')).toHaveCount(total + 1)
  await expect(units.getByText('1 crate = 24 pcs')).toBeVisible()
  await page.getByLabel('Quantity').fill('2')
  await choose(page, 'From unit', /\(box\)/)
  await choose(page, 'To unit', /\(pcs\)/)
  await page.getByRole('button', { name: 'Convert' }).click()
  await expect(page.getByText('2 box = 24 pcs')).toBeVisible()
  await scan(page, 'units')

  // The global Food category is read-only; own sub-categories go under it, by hand and from the demo file.
  await open(page, 'Categories')
  const categories = page.getByRole('table', { name: 'Categories' })
  await expect(categories.getByRole('row', { name: /^Food Global/ })).toBeVisible()
  await expect(categories.getByRole('row', { name: /^Food Global/ }).getByRole('button')).toHaveCount(0)
  await page.getByRole('button', { name: 'New category' }).click()
  await sheet.getByLabel('Name').fill('Dry Fruit Mixes')
  await choose(page, 'Parent category', 'Food (global)')
  await expect(sheet.getByLabel('Compliance profile')).toHaveValue('Food (FSSAI)')
  await sheet.getByRole('button', { name: 'Create category' }).click()
  await expect(categories.getByRole('button', { name: 'Edit Dry Fruit Mixes' })).toBeVisible()
  await importDemoFile(page, 'categories')
  await expect(categories.getByRole('button', { name: 'Edit Gift Boxes' })).toBeVisible()
  await scan(page, 'categories')

  // Brands and suppliers from their demo files, then every supplier in an export.
  await open(page, 'Brands')
  const brands = await importDemoFile(page, 'brands')
  await expect(page.getByRole('table', { name: 'Brands' }).getByRole('row')).toHaveCount(brands + 1)
  await open(page, 'Suppliers')
  const suppliers = await importDemoFile(page, 'suppliers')
  await expect(page.getByRole('table', { name: 'Suppliers' }).getByRole('row')).toHaveCount(suppliers + 1)
  await scan(page, 'suppliers')
  await page.getByRole('button', { name: 'Export' }).click()
  const download = page.waitForEvent('download')
  await page.getByRole('menuitem', { name: 'CSV' }).click()
  const file = await download
  expect(file.suggestedFilename()).toMatch(/^suppliers-.+\.csv$/)
  const exported = readFileSync(await file.path(), 'utf8').trim().split(/\r?\n/).slice(1)
  const names = (lines: string[]) => lines.map((line) => line.split(',')[0]).sort()
  expect(names(exported)).toEqual(names(demoLines('suppliers')))

  // Default tax: saved, still there when reopened, changed after a confirmation, and in the history.
  await open(page, 'Tax')
  await choose(page, 'Default rate', 'GST 12%')
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  await expect(page.getByText('Tax defaults saved.')).toBeVisible()
  await open(page, 'Dashboard')
  await open(page, 'Tax')
  await expect(page.getByRole('combobox', { name: 'Default rate' })).toHaveText('GST 12%')
  for (const [label, value] of [['CGST (%)', '6'], ['SGST (%)', '6'], ['IGST (%)', '12']]) await expect(page.getByLabel(label)).toHaveValue(value)
  await choose(page, 'Default rate', 'GST 18%')
  await page.getByRole('button', { name: 'Save tax defaults' }).click()
  const change = page.getByRole('alertdialog')
  await expect(change).toContainText('Old rate: 12% (CGST 6 + SGST 6)')
  await expect(change).toContainText('New rate: 18% (CGST 9 + SGST 9)')
  await change.getByRole('button', { name: 'Change rate' }).click()
  await expect(page.getByText('Products that followed it: 0.')).toBeVisible()
  await scan(page, 'tax settings')
  await page.getByRole('tab', { name: 'Rate history' }).click()
  const newest = page.getByRole('table', { name: 'Tax rate changes' }).getByRole('row').nth(1)
  await expect(newest.getByRole('cell').nth(0)).toHaveText(/\d{4}/)
  await expect(newest.getByRole('cell').nth(1)).toHaveText(ADMIN)
  await expect(newest.getByRole('cell').nth(2)).toHaveText('12% (CGST 6 + SGST 6)')
  await expect(newest.getByRole('cell').nth(3)).toHaveText('18% (CGST 9 + SGST 9)')
  await expect(newest.getByRole('cell').nth(4)).toHaveText('Company default')
  await expect(newest.getByRole('cell').nth(5)).toHaveText('0')
  await expect(page.getByRole('table', { name: 'Tax rate changes' }).getByRole('row').nth(2).getByRole('cell').nth(2)).toHaveText('Not set')

  // A staff user with a view-only role.
  await open(page, 'Roles')
  await page.getByRole('link', { name: 'Add role' }).click()
  await page.getByLabel('Name').fill('Catalogue viewer')
  await page.getByRole('checkbox', { name: 'Categories: View' }).click()
  await page.getByRole('button', { name: 'Save role' }).click()
  await expect(page.getByRole('link', { name: 'Catalogue viewer', exact: true })).toBeVisible()
  await open(page, 'Staff')
  await page.getByRole('link', { name: 'Add staff' }).click()
  await page.getByLabel('Full name').fill('Ravi Demo')
  await page.getByLabel('Email').fill(staffEmail)
  await page.getByRole('checkbox', { name: 'Catalogue viewer' }).click()
  await page.getByRole('button', { name: 'Add staff member' }).click()
  await expect(page.getByRole('row', { name: /Ravi Demo/ })).toContainText('Invitation sent')
  await open(page, 'Subscription')
  await expect(page.getByText('Staff 1 of 5')).toBeVisible()
  expect(admin.failures).toEqual([])
  await admin.context.close()

  // The staff user is kept out of Master Configuration.
  const staff = await device(browser)
  await acceptInvite(staff.page, staffEmail, staffPhrase)
  await signIn(staff.page, staffEmail, staffPhrase)
  await expect(menu(staff.page).getByRole('link')).toHaveText(['Dashboard', 'Categories', 'Profile'])
  await staff.page.goto('/settings/master-configuration')
  await expect(staff.page.getByRole('heading', { name: 'No access' })).toBeVisible()
  await scan(staff.page, 'no access')
  expect(staff.failures).toEqual([])
  await staff.context.close()
})
