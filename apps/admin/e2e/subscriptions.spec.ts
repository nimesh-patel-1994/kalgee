import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { OWNER } from './mock-companies.ts'
import { noPageOverflow } from './overflow.ts'

// UI-020, UI-021 (WB-1.2.1): the Super Admin defines a plan, assigns it, upgrades and renews, against the production build
// with the mocked API, and the accessibility scan (WCAG 2.2 A/AA) of the new screens.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
const LAKSHMI = 'Lakshmi Traders and Cold Storage with a long trading name'
const LONG_PLAN = 'Growth with online store, multi-counter billing and a long plan name'

async function scan(page: Page) {
  // Toasts and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, JSON.stringify(results.violations.map((v) => ({ id: v.id, targets: v.nodes.map((n) => n.target) })))).toEqual([])
  expect(await noPageOverflow(page)).toBe(true)
}

/** The value beside a label of the current plan. */
const value = (page: Page, label: string) => page.locator(`dt:text-is("${label}") + dd`)

async function choose(page: Page, combobox: string, option: string | RegExp) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: true }).click()
}

async function openSubscription(page: Page, company: string) {
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Companies' }).click()
  await page.getByRole('link', { name: company }).click()
  await page.getByRole('tab', { name: 'Subscription' }).click()
  await expect(page.getByRole('heading', { name: 'Current plan' })).toBeVisible()
}

async function act(page: Page, button: string, confirm: string, reason: string) {
  const dialog = page.getByRole('dialog')
  if (!(await dialog.isVisible())) await page.getByRole('button', { name: button, exact: true }).click()
  await dialog.getByLabel('Reason').fill(reason)
  await dialog.getByRole('button', { name: confirm }).click()
  await expect(dialog).toHaveCount(0)
}

test('@WB-1.2.1 journey: create a plan, assign it, upgrade and renew', async ({ page }) => {
  const api = await mockApi(page)
  const menu = page.getByRole('navigation', { name: 'Main' })
  const history = page.getByRole('table', { name: 'Subscription history' })

  await page.goto('/login')
  await page.getByLabel('Email or mobile number').fill(OWNER.email)
  await page.getByLabel('Password', { exact: true }).fill(OWNER.password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await menu.getByRole('link', { name: 'Plans' }).click()

  // AC REQ-008 #1: a plan without a price is refused before anything is sent.
  await page.getByRole('link', { name: 'New plan' }).click()
  await page.getByLabel('Plan name', { exact: true }).fill('Counter')
  await page.getByRole('button', { name: 'Create plan' }).click()
  await expect(page.getByText('Enter a price.')).toBeVisible()
  expect(api.calls).not.toContain('POST /v1/platform/plans')
  const monthly = page.getByRole('group', { name: 'Monthly' })
  await monthly.getByLabel('Price (INR)').fill('499')
  await monthly.getByLabel('Staff limit').fill('2')
  await monthly.getByRole('checkbox', { name: 'Staff', exact: true }).click()
  await page.getByRole('button', { name: 'Create plan' }).click()
  await expect(page.getByRole('link', { name: 'Counter', exact: true })).toBeVisible()

  // Assign: the company had no plan.
  await openSubscription(page, LAKSHMI)
  await expect(page.getByText('No plan. Assign one to start a subscription.')).toBeVisible()
  await page.getByRole('button', { name: 'Assign plan' }).click()
  await choose(page, 'Plan', 'Counter')
  await act(page, 'Assign plan', 'Assign plan', 'First plan')
  await expect(value(page, 'Plan')).toHaveText('Counter')
  await expect(value(page, 'Status')).toHaveText('Active')
  await expect(value(page, 'Staff limit')).toHaveText('2')
  await expect(history).toContainText('Assigned')

  // AC WB-1.2.1 #2: the upgrade applies the new limits at once and is in the history.
  await page.getByRole('button', { name: 'Upgrade' }).click()
  await choose(page, 'Plan', LONG_PLAN)
  await act(page, 'Upgrade', 'Upgrade plan', 'More staff')
  await expect(value(page, 'Staff limit')).toHaveText('25')
  await expect(value(page, 'Product limit')).toHaveText('Unlimited')
  await expect(value(page, 'Price')).toHaveText('₹2,49,999.50')
  await expect(history.getByRole('row').nth(1)).toContainText('Upgraded')
  await expect(history.getByRole('row').nth(1)).toContainText('More staff')

  const endBefore = await value(page, 'End date').innerText()
  await act(page, 'Renew', 'Renew subscription', 'Next month')
  await expect(value(page, 'End date')).not.toHaveText(endBefore)
  await expect(history.getByRole('row').nth(1)).toContainText('Renewed')
  expect(api.calls.filter((call) => call.endsWith('/subscription/actions'))).toHaveLength(3)

  // An ended subscription: the company cannot be reactivated by hand; a renewal reactivates it.
  await openSubscription(page, 'Old Mill')
  await expect(value(page, 'Status')).toHaveText('Expired')
  await expect(history).toContainText('System')
  await page.getByRole('button', { name: 'Reactivate' }).click()
  await page.getByRole('dialog').getByLabel('Reason').fill('Paid by phone')
  await page.getByRole('dialog').getByRole('button', { name: 'Reactivate company' }).click()
  await expect(page.getByRole('dialog').getByRole('alert')).toHaveText('The subscription has ended; renew or assign first.')
  await page.keyboard.press('Escape')
  await expect(page.getByRole('button', { name: 'Assign plan' })).toBeVisible()
  await act(page, 'Renew', 'Renew subscription', 'Paid by phone')
  await expect(value(page, 'Status')).toHaveText('Active')
  await expect(history.getByRole('row').nth(1)).toContainText('Renewed')
  await expect(page.getByRole('button', { name: 'Suspend' })).toBeVisible()
})

for (const width of [375, 1280]) {
  test(`@WB-1.2.1 axe: plan list, plan form and archive confirmation have no violations at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    await mockApi(page, { signedIn: true, role: 'super_admin' })

    await page.goto('/platform/plans')
    await page.getByRole('checkbox', { name: 'Show archived' }).click()
    await expect(page.getByRole('link', { name: 'Old weekly' })).toBeVisible()
    await scan(page)

    await page.getByRole('button', { name: 'Archive Starter' }).click()
    await expect(page.getByRole('alertdialog')).toBeVisible()
    await scan(page)
    await page.keyboard.press('Escape')
    await expect(page.getByRole('button', { name: 'Archive Starter' })).toBeFocused()
    await page.getByRole('button', { name: 'Archive Starter' }).click()
    await page.getByRole('button', { name: 'Archive plan' }).click()
    await expect(page.getByText('Starter was archived.')).toBeVisible()
    await expect(page.getByRole('region', { name: 'Plan results' })).toBeFocused()

    await page.goto('/platform/plans/new')
    await page.getByRole('checkbox', { name: 'Offer the weekly cycle' }).click()
    await page.getByRole('button', { name: 'Create plan' }).click()
    await expect(page.getByText('Enter the plan name.')).toBeVisible()
    await scan(page)

    await page.goto('/platform/plans')
    await page.getByRole('link', { name: LONG_PLAN }).click()
    await expect(page.getByRole('group', { name: 'Yearly' }).getByLabel('Price (INR)')).toHaveValue('2499990')
    await scan(page)
  })

  test(`@WB-1.2.1 axe: subscription panel, dialogs and history have no violations at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    await mockApi(page, { signedIn: true, role: 'super_admin' })

    await page.goto('/platform/companies')
    await page.getByRole('link', { name: LAKSHMI }).click()
    await page.getByRole('tab', { name: 'Subscription' }).click()
    await expect(page.getByText('No subscription changes yet.')).toBeVisible()
    await scan(page)
    await page.getByRole('button', { name: 'Assign plan' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByRole('button', { name: 'Assign plan' }).click()
    await expect(dialog.getByText('Choose a plan.')).toBeVisible()
    await scan(page)
    await choose(page, 'Plan', LONG_PLAN)
    await choose(page, 'Billing cycle', /Monthly/)
    await dialog.getByLabel('Reason').fill('First plan')
    await scan(page)
    await dialog.getByRole('button', { name: 'Assign plan' }).click()
    await expect(page.getByRole('heading', { name: 'Current plan' })).toBeFocused()
    await expect(value(page, 'Plan')).toHaveText(LONG_PLAN)
    await scan(page)

    await page.getByRole('button', { name: 'Cancel subscription' }).click()
    await expect(dialog).toBeVisible()
    await scan(page)
    await page.keyboard.press('Escape')
    await expect(page.getByRole('button', { name: 'Cancel subscription' })).toBeFocused()

    await page.goto('/platform/companies')
    await page.getByRole('link', { name: 'Old Mill' }).click()
    await page.getByRole('tab', { name: 'Subscription' }).click()
    await expect(page.getByRole('table', { name: 'Subscription history' })).toContainText('Grace period started')
    await scan(page)
  })
}
