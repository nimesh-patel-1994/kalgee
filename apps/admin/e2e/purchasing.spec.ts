import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi, USER } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-065 to UI-067 (WB-2.1.1): a staff member turns a low-stock alert into a draft purchase order and submits it; the
// Company Admin approves it in the inbox. Against the production build with the mocked API, with the accessibility scan.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
const RAVI = { email: 'ravi@example.test', password: 'ravi-password-1' } // secret-scan:ignore (dummy test value or field name, not a secret)

async function scan(page: Page, where: string) {
  // Toasts and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, `${where}: ${JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.map((n) => [n.target, n.any[0]?.message]) })))}`).toEqual([])
  expect(await noPageOverflow(page), `${where}: sideways scroll`).toBe(true)
}

async function signIn(page: Page, identifier: string, password: string) {
  await page.getByLabel('Email or mobile number').fill(identifier)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByRole('navigation', { name: 'Main' })).toBeVisible()
}

async function signOut(page: Page) {
  await page.getByRole('button', { name: 'User menu' }).click()
  await page.getByRole('menuitem', { name: 'Sign out' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
}

test('@WB-2.1.1 low-stock alert to approved purchase order', async ({ page }) => {
  await mockApi(page, { stockStaff: true, buyerStaff: true })
  const menu = page.getByRole('navigation', { name: 'Main' })
  await page.goto('/login')

  // Staff: the alert becomes a draft with item and supplier; above the approval value it waits.
  await signIn(page, RAVI.email, RAVI.password)
  await menu.getByRole('link', { name: 'Alerts' }).click()
  await page.getByRole('button', { name: 'Create PO for Turmeric powder' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'PO/2627/00001' })).toBeVisible()
  await expect(page.getByRole('rowheader', { name: 'Turmeric powder' })).toBeVisible()
  await expect(page.getByText('Banyan Packaging Works')).toBeVisible()
  await scan(page, 'draft purchase order')
  await page.getByRole('button', { name: 'Submit' }).click()
  await expect(page.getByText('Waiting for approval')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Approve' })).toHaveCount(0)
  await signOut(page)

  // The Company Admin approves it in the inbox.
  await signIn(page, USER.email, USER.password)
  await menu.getByRole('link', { name: /^Approvals/ }).click()
  await page.getByRole('tab', { name: 'Purchase orders' }).click()
  await expect(page.getByRole('table', { name: 'Purchase orders to approve' })).toBeVisible()
  await scan(page, 'purchase order approvals')
  await page.getByRole('button', { name: 'Approve PO/2627/00001' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Approve' }).click()
  await expect(page.getByText('No purchase order waits for your approval.')).toBeVisible()
  await menu.getByRole('link', { name: 'Purchase orders' }).click()
  await expect(page.getByRole('table', { name: 'Purchase orders' }).getByText('Approved', { exact: true })).toBeVisible()
  await scan(page, 'purchase order list')
})
