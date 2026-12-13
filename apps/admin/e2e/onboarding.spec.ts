import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { expect, test, type Page } from '@playwright/test'
import { INVITE_TOKEN } from './mock-access.ts'
import { mockApi } from './mock-api.ts'
import { OWNER } from './mock-companies.ts'
import { demoFile, demoRows } from './mock-onboarding.ts'

// Journey J-7 (UI-043, UI-T-044, WB-1.3.4, TS-020 step 1): a company set up from zero, in one run against the production
// build with the mocked API, with the import files of the demo. The accessibility scans of the MS-1.3 screens are in
// milestone-a11y.spec.ts; the real-backend run is e2e-live/onboarding.live.spec.ts.

const ADMIN = { name: 'Meera Demo', email: 'meera@lotus.example.test' }
const STAFF = { name: 'Ravi Demo', email: 'ravi@lotus.example.test' }
const COMPANY = 'Lotus Kitchen Supplies'

async function signIn(page: Page, identifier: string, password: string) {
  await page.getByLabel('Email or mobile number').fill(identifier)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
}

async function signOut(page: Page) {
  await page.getByRole('button', { name: 'User menu' }).click()
  await page.getByRole('menuitem', { name: 'Sign out' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
}

async function acceptInvite(page: Page, password: string) {
  await page.goto(`/reset-password?token=${INVITE_TOKEN}`)
  await page.getByLabel('New password', { exact: true }).fill(password)
  await page.getByLabel('Confirm new password').fill(password)
  await page.getByRole('button', { name: 'Set password' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
}

const menu = (page: Page) => page.getByRole('navigation', { name: 'Main' })
const open = (page: Page, link: string) => menu(page).getByRole('link', { name: link, exact: true }).click()

async function choose(page: Page, combobox: string, option: string | RegExp) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: typeof option === 'string' }).click()
}

/** From a master list: opens the wizard and uploads the demo file of that master. */
async function upload(page: Page, entity: string) {
  // The new list first: until then the "Import" link on screen is still the one of the page before.
  await expect(page.getByRole('heading', { level: 1, name: entity[0]!.toUpperCase() + entity.slice(1), exact: true })).toBeVisible()
  await page.getByRole('main').getByRole('link', { name: 'Import' }).first().click()
  await page.getByLabel('File', { exact: true }).setInputFiles(fileURLToPath(demoFile(entity)))
  await page.getByRole('button', { name: 'Upload and check' }).click()
  await expect(page.getByRole('table', { name: 'Rows of the file' })).toBeVisible()
}

async function confirmImport(page: Page, count: number) {
  await page.getByRole('button', { name: 'Confirm import' }).click()
  const dialog = page.getByRole('alertdialog')
  await expect(dialog).toContainText(`Import ${count} valid rows; 0 invalid rows are skipped.`)
  // A double click: the second confirmation must not be sent.
  await dialog.getByRole('button', { name: 'Import' }).dblclick()
  await expect(page.getByText('Import completed.')).toBeVisible({ timeout: 15_000 })
  await expect(page.getByText(`${count} created, 0 updated`)).toBeVisible()
  await expect(page.getByRole('button', { name: 'Confirm import' })).toBeDisabled()
}

test('@WB-1.3.4 UI-T-044 J-7: a company set up from zero', async ({ page }) => {
  test.slow()
  const api = await mockApi(page, { newCompany: true, mayExport: true })
  const adminPassword = 'meera-password-1' // secret-scan:ignore (dummy test value or field name, not a secret)
  const staffPassword = 'ravi-password-1' // secret-scan:ignore (dummy test value or field name, not a secret)
  const accountNumber = '000555566667'
  const key = 'made-up-key-value-4821' // secret-scan:ignore (dummy test value or field name, not a secret)

  // The Super Admin: a plan with five staff, the company, its Company Admin and the assignment.
  await page.goto('/login')
  await signIn(page, OWNER.email, OWNER.password)
  await open(page, 'Plans')
  await page.getByRole('link', { name: 'New plan' }).click()
  await page.getByLabel('Plan name', { exact: true }).fill('Setup five')
  const monthly = page.getByRole('group', { name: 'Monthly' })
  await monthly.getByLabel('Price (INR)').fill('999')
  await monthly.getByLabel('Staff limit').fill('5')
  await monthly.getByRole('checkbox', { name: 'Staff', exact: true }).click()
  await page.getByRole('button', { name: 'Create plan' }).click()
  await expect(page.getByRole('link', { name: 'Setup five', exact: true })).toBeVisible()
  await open(page, 'Companies')
  await page.getByRole('link', { name: 'New company' }).click()
  await page.getByLabel('Company name').fill(COMPANY)
  await page.getByLabel('GSTIN').fill('24DDDDD3333D1ZZ')
  await page.getByLabel('Address line 1').fill('18 Sample Street')
  await page.getByLabel('City').fill('Ahmedabad')
  await page.getByLabel('Pincode').fill('380001')
  await page.getByLabel('Contact email').fill('office@lotus.example.test')
  await page.getByLabel('Contact phone').fill('+91 79 4000 0000')
  await page.getByRole('button', { name: 'Create company' }).click()
  await expect(page.getByRole('heading', { name: COMPANY, level: 1 })).toBeVisible()
  await page.getByRole('tab', { name: 'Company Admin' }).click()
  await page.getByRole('button', { name: 'Create Admin' }).click()
  await page.getByLabel('Full name').fill(ADMIN.name)
  await page.getByLabel('Email').fill(ADMIN.email)
  await choose(page, 'Admin role', 'Company Admin – full')
  await page.getByRole('button', { name: 'Create Admin' }).click()
  await expect(page.getByRole('button', { name: 'Reset credentials' })).toBeVisible()
  await page.getByRole('tab', { name: 'Subscription' }).click()
  await page.getByRole('button', { name: 'Assign plan' }).click()
  await choose(page, 'Plan', 'Setup five')
  await page.getByRole('dialog').getByLabel('Reason').fill('First plan')
  await page.getByRole('dialog').getByRole('button', { name: 'Assign plan' }).click()
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await expect(page.getByRole('table', { name: 'Subscription history' })).toContainText('Assigned')
  await signOut(page)

  // The Company Admin: password, profile and settings.
  await acceptInvite(page, adminPassword)
  await signIn(page, ADMIN.email, adminPassword)
  await expect(page.getByTestId('company-name')).toHaveText(COMPANY)
  await open(page, 'Company')
  await page.getByLabel('Address line 2').fill('Near Test Tower')
  await page.getByRole('button', { name: 'Save profile' }).click()
  await expect(page.getByText('Profile saved.')).toBeVisible()
  await page.getByRole('tab', { name: 'Bank' }).click()
  await page.getByLabel('Bank name').fill('Sample Bank')
  await page.getByLabel('Branch').fill('Test Branch')
  await page.getByLabel('IFSC').fill('ABCD0123456')
  await page.getByLabel('Account holder').fill(COMPANY)
  await page.getByLabel('Account number', { exact: true }).fill(accountNumber)
  await page.getByRole('button', { name: 'Save bank details' }).click()
  await expect(page.getByText('Bank details saved.')).toBeVisible()
  await page.reload()
  await expect(page.getByText('Saved, ends in 6667')).toBeVisible()
  await expect(page.getByLabel('Account number', { exact: true })).toHaveCount(0)
  expect(await page.content()).not.toContain(accountNumber)
  await page.getByRole('tab', { name: 'Invoices' }).click()
  await page.getByLabel('Invoice prefix').fill('LKS')
  await page.getByRole('button', { name: 'Save invoice settings' }).click()
  await expect(page.getByLabel('Next number preview')).toHaveValue(/^LKS\/.+\/00001$/)
  await page.getByRole('tab', { name: 'Alerts' }).click()
  await page.getByLabel('Alert 1 (days before)').fill('60')
  await page.getByLabel('Alert 2 (days before)').fill('30')
  await page.getByLabel('Alert 3 (days before)').fill('7')
  await page.getByLabel('Approval value (₹)', { exact: true }).fill('7500')
  await page.getByRole('button', { name: 'Save alert settings' }).click()
  await expect(page.getByText('Alert settings saved.')).toBeVisible()
  await page.getByRole('tab', { name: 'Stock rules' }).click()
  for (const rule of ['First expiry, first out (FEFO)', 'No negative stock']) await expect(page.getByText(rule, { exact: true })).toBeVisible()
  await expect(page.getByText('Always on', { exact: true })).toHaveCount(2)
  await choose(page, 'Raw material cost basis', 'Latest price')
  await page.getByRole('button', { name: 'Save price basis' }).click()
  await expect(page.getByText('Price basis saved.')).toBeVisible()

  // WhatsApp: on without a key it is inactive; with a key it is active and only the end of the key comes back.
  await open(page, 'Master Configuration')
  const whatsapp = page.getByRole('row').filter({ has: page.getByRole('switch', { name: 'WhatsApp' }) })
  const sheet = page.getByRole('dialog')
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
  await expect(sheet.getByLabel('API key', { exact: true })).toHaveCount(0)
  await page.keyboard.press('Escape')

  // The subscription: the plan, no staff of five yet, and when it renews.
  await open(page, 'Subscription')
  const plan = page.getByRole('region', { name: 'Your plan' })
  await expect(plan).toContainText('Setup five')
  await expect(plan.getByText('Staff 0 of 5')).toBeVisible()
  await expect(plan.locator('dt:text-is("Renewal date") + dd')).toHaveText(/^\d{1,2} \w+ \d{4}$/)

  // Units from the demo file: one row names an unknown unit; it is fixed, checked again and confirmed once.
  await open(page, 'Units')
  const total = demoRows('units').length
  await upload(page, 'units')
  await expect(page.getByText(`${total} rows: ${total - 1} valid, 1 invalid`)).toBeVisible()
  const bad = page.getByRole('row').filter({ hasText: 'No unit has this code.' })
  await expect(bad).toHaveCount(1)
  await expect(bad).toContainText('crate')
  await bad.getByRole('button', { name: /^Fix row/ }).click()
  await expect(sheet.getByLabel('convertsTo')).toHaveValue('pices')
  await sheet.getByLabel('convertsTo').fill('pcs')
  await sheet.getByRole('button', { name: 'Save row' }).click()
  await expect(page.getByText(`${total} rows: ${total} valid, 0 invalid`)).toBeVisible()
  await page.getByRole('button', { name: 'Re-validate' }).click()
  // The same counts are on the page before and after: wait for the check to start and to end.
  await expect(page.getByText('Checking the rows')).toBeVisible()
  await expect(page.getByText('Checking the rows')).toHaveCount(0, { timeout: 15_000 })
  await expect(page.getByText(`${total} rows: ${total} valid, 0 invalid`)).toBeVisible()
  await confirmImport(page, total)
  expect(api.calls.filter((call) => call.endsWith('/confirm'))).toHaveLength(1)
  await page.getByRole('link', { name: 'Back to units' }).click()
  const units = page.getByRole('table', { name: 'Units' })
  await expect(units.getByRole('row')).toHaveCount(total + 1)
  await expect(units.getByText('1 crate = 24 pcs')).toBeVisible()
  await page.getByLabel('Quantity').fill('2')
  await choose(page, 'From unit', /\(box\)/)
  await choose(page, 'To unit', /\(pcs\)/)
  await page.getByRole('button', { name: 'Convert' }).click()
  await expect(page.getByText('2 box = 24 pcs')).toBeVisible()

  // The global Food category is read-only; an own sub-category goes under it.
  await open(page, 'Categories')
  const categories = page.getByRole('table', { name: 'Categories' })
  await expect(categories.getByRole('row', { name: /^Food Global/ })).toBeVisible()
  await expect(categories.getByRole('row', { name: /^Food Global/ }).getByRole('button')).toHaveCount(0)
  await page.getByRole('button', { name: 'New category' }).click()
  await sheet.getByLabel('Name').fill('Dry Fruit Mixes')
  await choose(page, 'Parent category', 'Food (global)')
  await expect(sheet.getByLabel('Compliance profile')).toHaveValue('Food')
  await sheet.getByRole('button', { name: 'Create category' }).click()
  await expect(categories.getByRole('button', { name: 'Edit Dry Fruit Mixes' })).toBeVisible()

  // Brands and suppliers from their demo files, then every supplier in an export.
  for (const [link, entity, table] of [['Brands', 'brands', 'Brands'], ['Suppliers', 'suppliers', 'Suppliers']] as const) {
    const count = demoRows(entity).length
    await open(page, link)
    await upload(page, entity)
    await expect(page.getByText(`${count} rows: ${count} valid, 0 invalid`)).toBeVisible()
    await confirmImport(page, count)
    await page.getByRole('link', { name: `Back to ${entity}` }).click()
    await expect(page.getByRole('table', { name: table }).getByRole('row')).toHaveCount(count + 1)
  }
  await page.getByRole('button', { name: 'Export' }).click()
  const download = page.waitForEvent('download')
  await page.getByRole('menuitem', { name: 'CSV' }).click()
  const file = await download
  expect(file.suggestedFilename()).toMatch(/^suppliers-\d{8}\.csv$/)
  const exported = readFileSync(await file.path(), 'utf8').trim().split(/\r?\n/)
  expect(exported).toHaveLength(demoRows('suppliers').length + 1)
  for (const row of demoRows('suppliers')) expect(exported.some((line) => line.startsWith(`${row.name},`)), row.name ?? '').toBe(true)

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
  await page.getByRole('tab', { name: 'Rate history' }).click()
  const newest = page.getByRole('table', { name: 'Tax rate changes' }).getByRole('row').nth(1)
  await expect(newest.getByRole('cell').nth(0)).toHaveText(/\d{4}/)
  await expect(newest.getByRole('cell').nth(1)).toHaveText(ADMIN.name)
  await expect(newest.getByRole('cell').nth(2)).toHaveText('12% (CGST 6 + SGST 6)')
  await expect(newest.getByRole('cell').nth(3)).toHaveText('18% (CGST 9 + SGST 9)')
  await expect(newest.getByRole('cell').nth(4)).toHaveText('Company default')
  await expect(newest.getByRole('cell').nth(5)).toHaveText('0')
  await expect(page.getByRole('table', { name: 'Tax rate changes' }).getByRole('row').nth(2).getByRole('cell').nth(2)).toHaveText('Not set')

  // A staff user is kept out of Master Configuration.
  await open(page, 'Roles')
  await page.getByRole('link', { name: 'Add role' }).click()
  await page.getByLabel('Name').fill('Catalogue viewer')
  await page.getByRole('checkbox', { name: 'Categories: View' }).click()
  await page.getByRole('button', { name: 'Save role' }).click()
  await expect(page.getByRole('link', { name: 'Catalogue viewer', exact: true })).toBeVisible()
  await open(page, 'Staff')
  await page.getByRole('link', { name: 'Add staff' }).click()
  await page.getByLabel('Full name').fill(STAFF.name)
  await page.getByLabel('Email').fill(STAFF.email)
  await page.getByRole('checkbox', { name: 'Catalogue viewer' }).click()
  await page.getByRole('button', { name: 'Add staff member' }).click()
  await expect(page.getByRole('row', { name: new RegExp(STAFF.name) })).toContainText('Invitation sent')
  await open(page, 'Subscription')
  await expect(page.getByText('Staff 1 of 5')).toBeVisible()
  await signOut(page)
  await acceptInvite(page, staffPassword)
  await signIn(page, STAFF.email, staffPassword)
  await expect(menu(page).getByRole('link')).toHaveText(['Dashboard', 'Categories', 'Profile'])
  await page.goto('/settings/master-configuration')
  await expect(page.getByRole('heading', { name: 'No access' })).toBeVisible()
  await expect(page.getByText("You don't have access to this page.")).toBeVisible()
})
