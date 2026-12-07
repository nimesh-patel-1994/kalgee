import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi, USER } from './mock-api.ts'
import { OWNER } from './mock-companies.ts'
import { subscriptionMock } from './mock-subscriptions.ts'
import { noPageOverflow } from './overflow.ts'

// UI-022, UI-023, UI-024 (WB-1.2.2): billing from empty settings to a paid invoice, notifications, plan limits and the
// expiry banner, against the production build with the mocked API, with the accessibility scan (WCAG 2.2 A/AA).

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function scan(page: Page) {
  // Toasts, sheets and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, JSON.stringify(results.violations.map((v) => ({ id: v.id, targets: v.nodes.map((n) => n.target) })))).toEqual([])
  expect(await noPageOverflow(page)).toBe(true)
}

async function choose(page: Page, combobox: string, option: string | RegExp) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: true }).click()
}

async function signIn(page: Page, email: string, password: string) {
  await page.goto('/login')
  await page.getByLabel('Email or mobile number').fill(email)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
}

for (const width of [375, 1280]) {
  test(`@WB-1.2.2 journey: billing settings, invoice, payment and history at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    const api = await mockApi(page)
    await signIn(page, OWNER.email, OWNER.password)
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await expect(page.getByRole('button', { name: /^Notifications/ })).toHaveCount(0)
    if (width < 768) await page.getByRole('button', { name: 'Open menu' }).click()
    await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Billing' }).click()

    await expect(page.getByText('No invoices yet.')).toBeVisible()
    await expect(page.getByText(/Complete these first/)).toBeVisible()
    await scan(page)

    const dialog = page.getByRole('dialog')
    // Old Mill's subscription ended five days ago: the next period starts the day after its end.
    const nextPeriod = new Date(Date.parse(new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Kolkata' }).format(new Date())) - 4 * 86_400_000)
      .toISOString()
      .slice(0, 10)
    const issue = async () => {
      await page.getByRole('button', { name: 'Issue invoice' }).click()
      await choose(page, 'Company', 'Old Mill')
      await dialog.getByLabel('Period start date').fill(nextPeriod)
      await dialog.getByRole('button', { name: 'Issue invoice' }).click()
    }
    await issue()
    await expect(dialog.getByRole('alert')).toContainText('Complete these first')
    await scan(page)
    await dialog.getByRole('button', { name: 'Open billing settings' }).click()

    await page.getByRole('button', { name: 'Save billing settings' }).click()
    await expect(page.getByText('Enter the legal name.')).toBeVisible()
    await scan(page)
    await page.getByLabel('Legal name').fill('Example Platform Services')
    await page.getByLabel('GSTIN').fill('24AAAAA0000A1Z8')
    await page.getByLabel('Address').fill('1 Sample Street, Ahmedabad 380001')
    await page.getByLabel('SAC code').fill('998314')
    await page.getByLabel('GST rate (%)').fill('18')
    await page.getByLabel('Invoice number prefix').fill('KLG')
    await page.getByRole('button', { name: 'Save billing settings' }).click()
    await expect(page.getByText('Billing settings saved.')).toBeVisible()
    await expect(page.getByText(/Complete these first/)).toHaveCount(0)

    await page.getByRole('tab', { name: 'Invoices' }).click()
    await page.getByRole('button', { name: 'Issue invoice' }).click()
    await choose(page, 'Company', 'Old Mill')
    await dialog.getByLabel('Period start date').fill('2000-01-01')
    await dialog.getByRole('button', { name: 'Issue invoice' }).click()
    await expect(dialog.getByText('Choose a day from the start of the subscription to the day after its end.')).toBeVisible()
    await page.keyboard.press('Escape')
    await issue()
    const invoices = page.getByRole('table', { name: 'Invoices' })
    await expect(invoices).toContainText('KLG/2627/00001')
    await expect(invoices).toContainText('Due')
    await scan(page)

    const view = page.getByRole('button', { name: 'View KLG/2627/00001' })
    await view.click()
    await expect(dialog.getByText('998314')).toBeVisible()
    await scan(page)
    await page.keyboard.press('Escape')
    await expect(view).toBeFocused()

    const download = page.waitForEvent('download')
    await page.getByRole('button', { name: 'Download PDF of KLG/2627/00001' }).click()
    expect((await download).suggestedFilename()).toBe('KLG-2627-00001.pdf')

    await page.getByRole('button', { name: 'Record payment for KLG/2627/00001' }).click()
    await expect(dialog.getByLabel('Amount (INR)')).toHaveValue('1178.82')
    await choose(page, 'Payment method', 'Bank transfer')
    await dialog.getByLabel('Reference').fill('NEFT-000123')
    await scan(page)
    const paidOn = await dialog.getByLabel('Payment date').inputValue()
    await dialog.getByLabel('Payment date').fill('2099-01-01')
    await dialog.getByRole('button', { name: 'Record payment' }).click()
    await expect(dialog.getByText('The payment date cannot be after today.')).toBeVisible()
    await dialog.getByLabel('Payment date').fill(paidOn)
    await dialog.getByRole('button', { name: 'Record payment' }).click()
    await expect(dialog).toHaveCount(0)
    await expect(invoices).toContainText('Paid')
    await expect(page.getByRole('region', { name: 'Invoice results' })).toBeFocused()
    // One refused for its date, one recorded.
    expect(api.calls.filter((call) => call.endsWith('/payments'))).toHaveLength(2)

    if (width < 768) await page.getByRole('button', { name: 'Open menu' }).click()
    await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Companies' }).click()
    await page.getByRole('link', { name: 'Old Mill' }).click()
    await page.getByRole('tab', { name: 'Payments' }).click()
    await expect(page.getByRole('table', { name: 'Payment history' })).toContainText('NEFT-000123')
    await scan(page)
    await page.getByRole('tab', { name: 'Usage' }).click()
    await expect(page.getByText('Staff limit (invited and active staff)')).toBeVisible()
    await scan(page)
  })

  test(`@WB-1.2.2 journey: expiry banner, notifications, preferences and the staff limit at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    await mockApi(page, { planExpiredAtStaffLimit: true })
    await signIn(page, USER.email, USER.password)
    await expect(page.getByText(/subscription has expired\. Renew it now/)).toBeVisible()
    await scan(page)

    const bell = page.getByRole('button', { name: 'Notifications, 1 unread' })
    await bell.click()
    const panel = page.getByRole('dialog', { name: 'Notifications' })
    await expect(panel.getByText('Unread', { exact: true })).toBeVisible()
    await scan(page)
    await panel.getByRole('button', { name: /ends in 3 days/ }).click()
    await expect(panel.getByText('Unread', { exact: true })).toHaveCount(0)
    await scan(page)
    await page.keyboard.press('Escape')
    await expect(page.getByRole('button', { name: 'Notifications', exact: true })).toBeFocused()

    await page.goto('/profile')
    // CHG-103: the approval types are listed with their defaults.
    await expect(page.getByRole('checkbox', { name: 'Approval requests' })).toBeChecked()
    await expect(page.getByRole('checkbox', { name: 'Approval decisions' })).not.toBeChecked()
    const email = page.getByRole('checkbox', { name: 'Payment received' })
    await email.click()
    await expect(page.getByText('Email settings saved.')).toBeVisible()
    await expect(email).toBeChecked()
    await scan(page)

    await page.goto('/staff/new')
    await page.getByLabel('Full name').fill('Meera Nair')
    await page.getByLabel('Email').fill('meera@example.test')
    await page.getByRole('checkbox', { name: 'Sales' }).click()
    await page.getByRole('button', { name: 'Add staff member' }).click()
    await expect(page.getByRole('alert')).toContainText('1 in use, the plan allows 1. Upgrade the plan')
    await scan(page)
  })
}

test('@WB-1.2.2 CHG-035: the mock refuses a start date after today', async ({ page }) => {
  await mockApi(page, { signedIn: true, role: 'super_admin' })
  await page.goto('/platform/companies')
  await page.getByRole('link', { name: /Lakshmi Traders/ }).click()
  await page.getByRole('tab', { name: 'Subscription' }).click()
  await page.getByRole('button', { name: 'Assign plan' }).click()
  const dialog = page.getByRole('dialog')
  await choose(page, 'Plan', 'Starter')
  const nextWeek = new Date(Date.now() + 7 * 86_400_000).toISOString().slice(0, 10)
  await dialog.getByLabel('Start date').fill(nextWeek)
  await dialog.getByLabel('Reason').fill('Next week')
  await dialog.getByRole('button', { name: 'Assign plan' }).click()
  await expect(dialog.getByText('The start date cannot be in the future.')).toBeVisible()
})

test('@WB-1.2.2 CHG-035: a manual reactivation with a paused subscription makes the company active', () => {
  const subscriptions = subscriptionMock({ ownerName: OWNER.fullName })
  subscriptions.seedPaused('paused-company')
  expect(subscriptions.reactivation('paused-company')).toEqual({ status: 'active' })
})
