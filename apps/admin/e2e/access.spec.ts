import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { INVITE_TOKEN } from './mock-access.ts'
import { mockApi, USER } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// Journey J-3 (UI-009..UI-014, WB-1.1.3 "role creation and restricted menu") against the production build with the mocked
// API, and the accessibility scan (WCAG 2.2 A/AA) of the new screens. The real-backend run belongs to the integration batch.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function expectNoViolations(page: Page) {
  // Toasts and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, JSON.stringify(results.violations.map((v) => ({ id: v.id, targets: v.nodes.map((n) => n.target) })))).toEqual([])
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

test('J-3: create a role, add staff with it, and that staff member gets a restricted menu', async ({ page }) => {
  await mockApi(page)
  const menu = page.getByRole('navigation', { name: 'Main' })
  const password = 'meena-password-1' // secret-scan:ignore (dummy test value or field name, not a secret)

  await page.goto('/login')
  await signIn(page, USER.email, USER.password)
  await menu.getByRole('link', { name: 'Roles' }).click()
  await page.getByRole('link', { name: 'Add role' }).click()
  await page.getByLabel('Name').fill('Staff viewer')
  // AC WB-1.1.3 #2: the admin lacks "export", so it cannot be granted.
  const exportBox = page.getByRole('checkbox', { name: 'Products: Export' })
  await expect(exportBox).toHaveAttribute('aria-disabled', 'true')
  await exportBox.click({ force: true })
  await expect(exportBox).not.toBeChecked()
  await page.getByRole('checkbox', { name: 'Staff: View' }).click()
  await page.getByRole('button', { name: 'Save role' }).click()
  await expect(page.getByRole('link', { name: 'Staff viewer', exact: true })).toBeVisible()

  // AC WB-1.1.3 #3: the record history shows who and the new values.
  await page.getByRole('link', { name: 'Staff viewer', exact: true }).click()
  await page.getByRole('button', { name: 'History' }).click()
  const drawer = page.getByRole('dialog', { name: 'History' })
  await expect(drawer).toContainText('Create')
  await expect(drawer).toContainText('by Asha Verma')
  await expect(drawer).toContainText('staff:view')
  await page.keyboard.press('Escape')

  await menu.getByRole('link', { name: 'Staff' }).click()
  await page.getByRole('link', { name: 'Add staff' }).click()
  await page.getByLabel('Full name').fill('Meena Iyer')
  await page.getByLabel('Email').fill('meena@example.test')
  await page.getByRole('checkbox', { name: 'Staff viewer' }).click()
  await page.getByRole('button', { name: 'Add staff member' }).click()
  await expect(page.getByRole('row', { name: /Meena Iyer/ })).toContainText('Invitation sent')
  await signOut(page)

  await page.goto(`/reset-password?token=${INVITE_TOKEN}`)
  await page.getByLabel('New password', { exact: true }).fill(password)
  await page.getByLabel('Confirm new password').fill(password)
  await page.getByRole('button', { name: 'Set password' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  await signIn(page, 'meena@example.test', password)

  // AC WB-1.1.3 #1: view only. The menu has Staff and no Roles; no create, edit or deactivate control.
  await expect(menu.getByRole('link', { name: 'Staff' })).toBeVisible()
  await expect(menu.getByRole('link', { name: 'Roles' })).toHaveCount(0)
  await menu.getByRole('link', { name: 'Staff' }).click()
  await expect(page.getByRole('link', { name: 'Meena Iyer', exact: true })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Add staff' })).toHaveCount(0)
  await expect(page.getByRole('link', { name: /^Edit/ })).toHaveCount(0)
  await expect(page.getByRole('button', { name: /^Deactivate/ })).toHaveCount(0)
  await page.evaluate(() => {
    history.pushState({}, '', '/roles') // in-app navigation: the session lives in memory
    dispatchEvent(new PopStateEvent('popstate'))
  })
  await expect(page.getByText("You don't have access to this page.")).toBeVisible()
  await expectNoViolations(page)
  await signOut(page)

  // AC REQ-001 #3: a deactivated user cannot sign in.
  await signIn(page, USER.email, USER.password)
  await menu.getByRole('link', { name: 'Staff' }).click()
  await page.getByRole('button', { name: 'Deactivate Meena Iyer' }).click()
  await page.getByRole('button', { name: 'Deactivate staff member' }).click()
  await expect(page.getByRole('row', { name: /Meena Iyer/ })).toContainText('Inactive')
  await signOut(page)
  await signIn(page, 'meena@example.test', password)
  await expect(page.getByRole('alert')).toHaveText('Your account is not active. Contact your administrator.')
})

for (const width of [375, 1280]) {
  test.describe(`axe at ${width}px`, () => {
    test.use({ viewport: { width, height: 800 } })

    test(`company screens, dialogs and form errors have no violations at ${width}px`, async ({ page }) => {
      // Seven axe scans and several full page loads: about 10 s alone, more than the 30 s default on a loaded machine.
      test.slow()
      await mockApi(page, { signedIn: true })
      await page.goto('/staff')
      await expect(page.getByRole('table', { name: 'Staff' })).toBeVisible()
      expect(await noPageOverflow(page)).toBe(true)
      // BUG-005: on a phone the pinned name column leaves room for the actions, however long the name is.
      if (width < 768) {
        const share = await page.getByRole('row', { name: /Ravi/ }).evaluate((row: HTMLTableRowElement) => row.cells[0].offsetWidth / row.closest('[data-slot=table-container]')!.clientWidth)
        expect(share).toBeLessThanOrEqual(0.55)
      }
      await expectNoViolations(page)
      await page.getByRole('button', { name: /^Deactivate Ravi/ }).click()
      await expect(page.getByRole('alertdialog')).toBeVisible()
      await expectNoViolations(page)
      await page.keyboard.press('Escape')

      await page.getByRole('link', { name: /^Edit Ravi/ }).click()
      await expect(page.getByRole('button', { name: 'Save changes' })).toBeVisible()
      await expect(page.getByRole('checkbox', { name: 'Sales' })).toBeVisible()
      expect(await noPageOverflow(page)).toBe(true)
      await expectNoViolations(page)
      await page.getByRole('button', { name: 'History' }).click()
      await expect(page.getByText('No changes recorded yet.')).toBeVisible()
      await expectNoViolations(page)

      await page.goto('/staff/new')
      await page.getByRole('button', { name: 'Add staff member' }).click()
      await expect(page.getByText('Choose at least one role.')).toBeVisible()
      await expectNoViolations(page)

      await page.goto('/roles')
      await expect(page.getByRole('table', { name: 'Roles' })).toBeVisible()
      expect(await noPageOverflow(page)).toBe(true)
      await expectNoViolations(page)

      await page.goto('/roles/new')
      await page.getByRole('button', { name: 'Save role' }).click()
      await expect(page.getByText('Enter a name for the role.')).toBeVisible()
      expect(await noPageOverflow(page)).toBe(true)
      await expectNoViolations(page)

      await page.goto('/profile')
      await expect(page.getByLabel('Full name')).toBeVisible()
      await expectNoViolations(page)
    })

    test(`Super Admin role screens have no violations at ${width}px`, async ({ page }) => {
      await mockApi(page, { signedIn: true, role: 'super_admin' })
      await page.goto('/platform/admin-roles')
      await expect(page.getByRole('table', { name: 'Company Admin roles' })).toBeVisible()
      expect(await noPageOverflow(page)).toBe(true)
      await expectNoViolations(page)
      await page.getByRole('link', { name: 'Company Admin – full' }).click()
      await expect(page.getByText('The system role cannot be changed or deleted.')).toBeVisible()
      expect(await noPageOverflow(page)).toBe(true)
      await expectNoViolations(page)
    })
  })
}
