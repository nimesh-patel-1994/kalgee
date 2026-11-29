import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-001 / REQ-NFR-004: accessibility scan (WCAG 2.2 A/AA) of every shell state added in WB-1.1.1.
const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

// The shell is behind the sign-in since UI-003; the signed-out screens below start their own anonymous mock.
test.beforeEach(async ({ page }) => {
  await mockApi(page, { signedIn: true })
})

async function expectNoViolations(page: Page) {
  // Dialogs and toasts fade in: a scan during the fade measures washed-out colours. Scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.length })))).toEqual([])
}

for (const width of [375, 768, 1280]) {
  test(`axe: dashboard has no violations at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    await page.goto('/')
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    const results = await new AxeBuilder({ page }).withTags(tags).analyze()
    expect(results.violations, JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.length })))).toEqual([])
  })
}

test('axe: mobile menu sheet has no violations', async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 800 })
  await page.goto('/')
  await page.getByRole('button', { name: 'Open menu' }).click()
  await expect(page.getByRole('dialog')).toBeVisible()
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.length })))).toEqual([])
})

test('axe: 404 page has no violations', async ({ page }) => {
  await page.goto('/does-not-exist')
  await expect(page.getByRole('heading', { name: 'Page not found' })).toBeVisible()
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.length })))).toEqual([])
})

// UI-004..UI-007 (WB-1.1.2): the auth screens and their error states.
test.describe('signed-out screens', () => {
  test.beforeEach(async ({ page }) => {
    await page.unrouteAll()
    await mockApi(page)
  })

  for (const width of [375, 1280]) {
    test(`axe: login has no violations at ${width}px, also with errors shown`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 })
      await page.goto('/login?reason=expired')
      await expect(page.getByRole('status')).toBeVisible()
      await expectNoViolations(page)
      await page.getByRole('button', { name: 'Sign in' }).click()
      await expect(page.getByText('Enter your password.')).toBeVisible()
      await expectNoViolations(page)
      await page.getByLabel('Email or mobile number').fill('nobody@example.test')
      await page.getByLabel('Password', { exact: true }).fill('wrong-password')
      await page.getByRole('button', { name: 'Sign in' }).click()
      await expect(page.getByRole('alert')).toBeVisible()
      await expectNoViolations(page)
    })
  }

  test('axe: forgot password has no violations, before and after sending', async ({ page }) => {
    await page.goto('/forgot-password')
    await expect(page.getByRole('heading', { name: 'Forgot your password?' })).toBeVisible()
    await expectNoViolations(page)
    await page.getByLabel('Email or mobile number').fill('asha@example.test')
    await page.getByRole('button', { name: 'Send link' }).click()
    await expect(page.getByRole('status')).toBeVisible()
    await expectNoViolations(page)
  })

  test('axe: reset password has no violations, form and invalid-link state', async ({ page }) => {
    await page.goto('/reset-password?token=reset-token-0123456789abcdef')
    await expect(page.getByLabel('Confirm new password')).toBeVisible()
    await page.getByRole('button', { name: 'Set password' }).click()
    await expect(page.getByText('Use at least 8 characters.')).toBeVisible()
    await expectNoViolations(page)
    await page.goto('/reset-password')
    await expect(page.getByRole('alert')).toBeVisible()
    await expectNoViolations(page)
  })
})

for (const width of [375, 1280]) {
  test(`axe: change password has no violations at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    await page.goto('/profile/password')
    await expect(page.getByRole('heading', { name: 'Change password', level: 1 })).toBeVisible()
    await page.getByRole('button', { name: 'Change password' }).click()
    await expect(page.getByText('Enter your current password.')).toBeVisible()
    await expectNoViolations(page)
  })

  test(`axe: active sessions and its confirmation have no violations at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    await page.goto('/profile/sessions')
    await expect(page.getByText('This device')).toBeVisible()
    await expectNoViolations(page)
    expect(await noPageOverflow(page)).toBe(true)
    await page.getByRole('button', { name: 'Log out from all devices' }).click()
    await expect(page.getByRole('alertdialog')).toBeVisible()
    await expectNoViolations(page)
  })
}

// UI-T-020 (UI-019): the routes of MS-1.1 that no other scan visits. Covered elsewhere: dashboard, 404 and the account
// and sign-in routes above; staff, roles, new role, profile and the admin role list and system role in access.spec.ts;
// the company routes in companies.spec.ts.
for (const width of [375, 1280]) {
  test(`axe (UI-T-020): role detail and the 403 route have no violations at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    await page.goto('/roles')
    await page.getByRole('link', { name: 'Sales', exact: true }).click()
    await expect(page.getByRole('checkbox', { name: 'Staff: View' })).toBeVisible()
    await expectNoViolations(page)
    await page.goto('/403')
    await expect(page.getByText("You don't have access to this page.")).toBeVisible()
    await expectNoViolations(page)
  })

  test(`axe (UI-T-020): new and editable Company Admin role have no violations at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    await page.unrouteAll()
    await mockApi(page, { signedIn: true, role: 'super_admin' })
    await page.goto('/platform/admin-roles/new')
    await page.getByRole('button', { name: 'Save role' }).click()
    await expect(page.getByText('Enter a name for the role.')).toBeVisible()
    await expectNoViolations(page)
    await page.goto('/platform/admin-roles')
    await page.getByRole('link', { name: 'Company Admin without export', exact: true }).click()
    await expect(page.getByRole('button', { name: 'Save role' })).toBeVisible()
    await expectNoViolations(page)
  })
}

test('axe: the open user menu has no violations', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: 'User menu' }).click()
  await expect(page.getByRole('menuitem', { name: 'Sign out' })).toBeVisible()
  await expectNoViolations(page)
})
