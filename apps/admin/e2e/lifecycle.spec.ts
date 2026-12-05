import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { INVITE_TOKEN } from './mock-access.ts'
import { mockApi } from './mock-api.ts'
import { OWNER } from './mock-companies.ts'
import { noPageOverflow } from './overflow.ts'

// Journey J-6 (UI-032, WB-1.2.4): the MS-1.2 subscription lifecycle in one run against the production build with the mocked
// API, with the accessibility scan (WCAG 2.2 A/AA) of the screens on the way. The real-backend run is
// e2e-live/subscriptions.live.spec.ts.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
const COMPANY = 'Lakshmi Traders and Cold Storage with a long trading name'
const ADMIN = 'kiran@example.test'

async function scan(page: Page, state: string) {
  // Toasts, sheets and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations.map((v) => `${state}: ${v.id} ${v.nodes.map((n) => n.target).join(' ')}`)).toEqual([])
  expect(await noPageOverflow(page), `${state}: page overflow`).toBe(true)
}

async function signIn(page: Page, identifier: string, password: string) {
  await page.getByLabel('Email or mobile number').fill(identifier)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
}

async function signOut(page: Page) {
  await page.getByRole('button', { name: 'User menu' }).click()
  await page.getByRole('menuitem', { name: 'Sign out' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
}

async function open(page: Page, link: string) {
  if ((page.viewportSize()?.width ?? 0) < 768) await page.getByRole('button', { name: 'Open menu' }).click()
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: link, exact: true }).click()
}

async function choose(page: Page, combobox: string, option: string) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: true }).click()
}

/** Issues the invoice of the period and records its payment by hand. */
async function invoiceAndPay(page: Page, periodStart: string, number: string) {
  const dialog = page.getByRole('dialog')
  await open(page, 'Billing')
  await page.getByRole('tab', { name: 'Invoices' }).click()
  await page.getByRole('button', { name: 'Issue invoice' }).click()
  await choose(page, 'Company', COMPANY)
  await dialog.getByLabel('Period start date').fill(periodStart)
  await scan(page, 'issue invoice')
  await dialog.getByRole('button', { name: 'Issue invoice' }).click()
  await page.getByRole('button', { name: `Record payment for ${number}` }).click()
  await choose(page, 'Payment method', 'Bank transfer')
  await dialog.getByLabel('Reference').fill(`NEFT ${number}`)
  await scan(page, 'record payment')
  await dialog.getByRole('button', { name: 'Record payment' }).click()
  await expect(dialog).toHaveCount(0)
  await expect(page.getByRole('button', { name: `Record payment for ${number}` })).toHaveCount(0)
  await scan(page, 'paid invoice')
}

async function openSubscription(page: Page) {
  await open(page, 'Companies')
  await page.getByRole('link', { name: COMPANY }).click()
  await page.getByRole('tab', { name: 'Subscription' }).click()
  await expect(page.getByRole('heading', { name: 'Current plan' })).toBeVisible()
}

/** The value beside a label of the current plan. */
const value = (page: Page, label: string) => page.locator(`dt:text-is("${label}") + dd`)

for (const width of [375, 1280]) {
  test(`@WB-1.2.4 J-6: plan, invoice, staff limit, reminder, grace, suspension and reactivation at ${width}px`, async ({ page }) => {
    test.slow()
    await page.setViewportSize({ width, height: 800 })
    const api = await mockApi(page)
    const adminPassword = 'kiran-password-1' // secret-scan:ignore (dummy test value or field name, not a secret)
    const today = new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Kolkata' }).format(new Date())
    const dialog = page.getByRole('dialog')

    await page.goto('/login')
    await signIn(page, OWNER.email, OWNER.password)
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await scan(page, 'platform dashboard')

    // A plan with 5 staff.
    await open(page, 'Plans')
    await page.getByRole('link', { name: 'New plan' }).click()
    await page.getByLabel('Plan name', { exact: true }).fill('Counter five')
    const monthly = page.getByRole('group', { name: 'Monthly' })
    await monthly.getByLabel('Price (INR)').fill('999')
    await monthly.getByLabel('Grace days').fill('3')
    await monthly.getByLabel('Staff limit').fill('5')
    await monthly.getByRole('checkbox', { name: 'Staff', exact: true }).click()
    await scan(page, 'plan form')
    await page.getByRole('button', { name: 'Create plan' }).click()
    await expect(page.getByRole('link', { name: 'Counter five', exact: true })).toBeVisible()
    await scan(page, 'plan list')

    // The company gets an Admin and the plan.
    await open(page, 'Companies')
    await page.getByRole('link', { name: COMPANY }).click()
    await page.getByRole('tab', { name: 'Company Admin' }).click()
    await page.getByRole('button', { name: 'Create Admin' }).click()
    await page.getByLabel('Full name').fill('Kiran Patel')
    await page.getByLabel('Email').fill(ADMIN)
    await choose(page, 'Admin role', 'Company Admin – full')
    await page.getByRole('button', { name: 'Create Admin' }).click()
    await expect(page.getByRole('button', { name: 'Reset credentials' })).toBeVisible()
    await page.getByRole('tab', { name: 'Subscription' }).click()
    await page.getByRole('button', { name: 'Assign plan' }).click()
    await choose(page, 'Plan', 'Counter five')
    await dialog.getByLabel('Reason').fill('First plan')
    await dialog.getByRole('button', { name: 'Assign plan' }).click()
    await expect(value(page, 'Staff limit')).toHaveText('5')
    await scan(page, 'subscription assigned')

    // Invoice issued and paid.
    await open(page, 'Billing')
    await page.getByRole('tab', { name: 'Billing settings' }).click()
    await page.getByLabel('Legal name').fill('Example Platform Services')
    await page.getByLabel('GSTIN').fill('24AAAAA0000A1Z8')
    await page.getByLabel('Address').fill('1 Sample Street, Ahmedabad 380001')
    await page.getByLabel('SAC code').fill('998314')
    await page.getByLabel('GST rate (%)').fill('18')
    await page.getByLabel('Invoice number prefix').fill('KLG')
    await scan(page, 'billing settings')
    await page.getByRole('button', { name: 'Save billing settings' }).click()
    await expect(page.getByText('Billing settings saved.')).toBeVisible()
    await invoiceAndPay(page, today, 'KLG/2627/00001')
    await signOut(page)

    // The Company Admin fills the plan: the 6th staff user is refused.
    await page.goto(`/reset-password?token=${INVITE_TOKEN}`)
    await page.getByLabel('New password', { exact: true }).fill(adminPassword)
    await page.getByLabel('Confirm new password').fill(adminPassword)
    await page.getByRole('button', { name: 'Set password' }).click()
    await signIn(page, ADMIN, adminPassword)
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await open(page, 'Staff')
    const addStaff = async (n: number) => {
      await page.getByRole('link', { name: 'Add staff' }).click()
      await page.getByLabel('Full name').fill(`Staff ${n}`)
      await page.getByLabel('Email').fill(`staff${n}@example.test`)
      await page.getByRole('checkbox', { name: 'Sales' }).click()
      await page.getByRole('button', { name: 'Add staff member' }).click()
    }
    // One staff member exists already.
    for (let n = 2; n <= 5; n++) {
      await addStaff(n)
      await expect(page.getByRole('link', { name: `Staff ${n}`, exact: true })).toBeVisible()
      // BUG-007: on a phone the success toast sits at the top and lets taps through; the next save does not wait for it.
      const viewport = page.viewportSize()!
      if (viewport.width <= 600) {
        const toast = page.locator('[data-sonner-toast][data-type="success"]').first()
        await expect(toast).toHaveCSS('pointer-events', 'none')
        await expect.poll(async () => (await toast.boundingBox())?.y).toBeLessThan(viewport.height / 2)
      }
    }
    await addStaff(6)
    await expect(page.getByRole('alert')).toContainText('5 in use, the plan allows 5. Upgrade the plan')
    await scan(page, 'staff limit')

    // Three days before the end: the reminder.
    api.setDaysToEnd(3)
    await page.goto('/')
    await page.getByRole('button', { name: /^Notifications, \d+ unread$/ }).click()
    await expect(dialog.getByRole('button', { name: /Renewal reminder: 3 days left/ })).toBeVisible()
    await scan(page, 'reminder')
    await page.keyboard.press('Escape')
    await expect(page.getByText(/subscription has expired/)).toHaveCount(0)

    // The day after the end: grace, with the banner; the Admin still works.
    api.setDaysToEnd(-1)
    await page.reload()
    await expect(page.getByText(/subscription has expired\. Renew it now/)).toBeVisible()
    await scan(page, 'grace banner')

    // Past the grace days: suspended, signed out, sign-in refused.
    const endDate = api.setDaysToEnd(-4)
    await page.reload()
    await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
    await signIn(page, ADMIN, adminPassword)
    await expect(page.getByRole('alert')).toContainText("Your company's access is suspended.")
    await scan(page, 'sign-in refused')

    // A recorded payment reactivates the company.
    await signIn(page, OWNER.email, OWNER.password)
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await openSubscription(page)
    await expect(value(page, 'Status')).toHaveText('Expired')
    await scan(page, 'expired subscription')
    const nextStart = new Date(Date.parse(endDate) + 86_400_000).toISOString().slice(0, 10)
    await invoiceAndPay(page, nextStart, 'KLG/2627/00002')
    await openSubscription(page)
    await expect(value(page, 'Status')).toHaveText('Active')
    await expect(page.getByRole('table', { name: 'Subscription history' }).getByRole('row').nth(1)).toContainText('Payment')
    await scan(page, 'reactivated subscription')
    await signOut(page)
    await signIn(page, ADMIN, adminPassword)
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await expect(page.getByText(/subscription has expired/)).toHaveCount(0)
  })
}
