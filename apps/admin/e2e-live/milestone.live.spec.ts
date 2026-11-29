// Journey J-5 (UI-019, WB-1.1.5): the MS-1.1 milestone against the real API, database and Mailpit, through the screens only.
// Needs: LIVE_SUPER_EMAIL, LIVE_PASSWORD (the seeded Super Admin of a THROWAWAY stack), LIVE_MAILPIT. It creates a company.
import { randomBytes } from 'node:crypto'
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
const NAME = `Milestone ${RUN}`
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

// One client address per browser: the API trusts X-Forwarded-For from the loopback dev proxy (rate limits are per address).
let address = 0
async function device(browser: Browser) {
  const context = await browser.newContext({ baseURL: BASE, extraHTTPHeaders: { 'X-Forwarded-For': `10.40.${process.pid % 200}.${++address}` } })
  const page = await context.newPage()
  const failures: string[] = []
  page.on('response', (r) => {
    const path = new URL(r.url()).pathname
    if (path.startsWith('/v1/') && r.status() >= 500) failures.push(`${r.status()} ${path}`)
  })
  return { context, page, failures }
}

async function signIn(page: Page, identifier: string, password: string) {
  await page.getByLabel('Email or mobile number').fill(identifier)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
}

async function expectNoViolations(page: Page, state: string) {
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  await page.waitForTimeout(400)
  const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze()
  expect(result.violations.map((v) => `${state}: ${v.id} (${v.impact})`)).toEqual([])
}

/** Opens the invite mail of the address and sets the first password. */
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

test('J-5: Super Admin creates a company, its Admin adds a role and staff, and the staff member sees only the permitted menu', async ({ browser }) => {
  const adminEmail = mail('kiran')
  const staffEmail = mail('meena')
  const adminPhrase = phrase()
  const staffPhrase = phrase()
  const gstin = completeGstin(`24${letters(5)}${String(randomBytes(2).readUInt16BE() % 10000).padStart(4, '0')}Z1Z`)
  const menu = (page: Page) => page.getByRole('navigation', { name: 'Main' })

  const owner = await device(browser)
  await owner.page.goto('/login')
  await signIn(owner.page, env('LIVE_SUPER_EMAIL'), env('LIVE_PASSWORD'))
  await menu(owner.page).getByRole('link', { name: 'Companies' }).click()
  await owner.page.getByRole('link', { name: 'New company' }).click()
  await owner.page.getByLabel('Company name').fill(NAME)
  await owner.page.getByLabel('GSTIN').fill(gstin)
  await owner.page.getByLabel('Address line 1').fill('12 Market Road')
  await owner.page.getByLabel('City').fill('Ahmedabad')
  await owner.page.getByLabel('Pincode').fill('380001')
  await owner.page.getByLabel('Contact email').fill('office@verify.example.test')
  await owner.page.getByLabel('Contact phone').fill('+91 79 4000 0000')
  await owner.page.getByRole('button', { name: 'Create company' }).click()
  await expect(owner.page.getByRole('heading', { name: NAME, level: 1 })).toBeVisible()
  await owner.page.getByRole('tab', { name: 'Company Admin' }).click()
  await owner.page.getByRole('button', { name: 'Create Admin' }).click()
  await owner.page.getByLabel('Full name').fill('Kiran Patel')
  await owner.page.getByLabel('Email').fill(adminEmail)
  await owner.page.getByRole('combobox', { name: 'Admin role' }).click()
  await owner.page.getByRole('option', { name: 'Company Admin – full' }).click()
  await owner.page.getByRole('button', { name: 'Create Admin' }).click()
  await expect(owner.page.getByRole('button', { name: 'Reset credentials' })).toBeVisible()
  expect(owner.failures).toEqual([])
  await owner.context.close()

  const admin = await device(browser)
  await acceptInvite(admin.page, adminEmail, adminPhrase)
  await signIn(admin.page, adminEmail, adminPhrase)
  await expect(admin.page.getByTestId('company-name')).toHaveText(NAME)
  await menu(admin.page).getByRole('link', { name: 'Roles' }).click()
  await admin.page.getByRole('link', { name: 'Add role' }).click()
  await admin.page.getByLabel('Name').fill('Store assistant')
  await admin.page.getByRole('checkbox', { name: 'Staff: View' }).click()
  await admin.page.getByRole('button', { name: 'Save role' }).click()
  await expect(admin.page.getByRole('link', { name: 'Store assistant', exact: true })).toBeVisible()
  await menu(admin.page).getByRole('link', { name: 'Staff' }).click()
  await admin.page.getByRole('link', { name: 'Add staff' }).click()
  await admin.page.getByLabel('Full name').fill('Meena Iyer')
  await admin.page.getByLabel('Email').fill(staffEmail)
  await admin.page.getByRole('checkbox', { name: 'Store assistant' }).click()
  await admin.page.getByRole('button', { name: 'Add staff member' }).click()
  await expect(admin.page.getByRole('row', { name: /Meena Iyer/ })).toContainText('Invitation sent')
  expect(admin.failures).toEqual([])
  await admin.context.close()

  const staff = await device(browser)
  await acceptInvite(staff.page, staffEmail, staffPhrase)
  await signIn(staff.page, staffEmail, staffPhrase)
  await expect(staff.page.getByTestId('company-name')).toHaveText(NAME)
  await expect(menu(staff.page).getByRole('link')).toHaveText(['Dashboard', 'Staff', 'Profile'])
  await expectNoViolations(staff.page, 'staff dashboard')
  await menu(staff.page).getByRole('link', { name: 'Staff' }).click()
  await expect(staff.page.getByRole('link', { name: 'Meena Iyer', exact: true })).toBeVisible()
  await expect(staff.page.getByRole('link', { name: 'Add staff' })).toHaveCount(0)
  await expect(staff.page.getByRole('link', { name: /^Edit/ })).toHaveCount(0)
  await expect(staff.page.getByRole('button', { name: /^Deactivate/ })).toHaveCount(0)
  for (const path of ['/roles', '/platform/companies']) {
    await staff.page.evaluate((to) => {
      history.pushState({}, '', to) // in-app navigation: the session lives in memory
      dispatchEvent(new PopStateEvent('popstate'))
    }, path)
    await expect(staff.page.getByText("You don't have access to this page."), path).toBeVisible()
  }
  expect(staff.failures).toEqual([])
  await staff.context.close()
})
