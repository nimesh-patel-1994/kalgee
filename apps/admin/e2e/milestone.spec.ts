import { expect, test, type Page } from '@playwright/test'
import { INVITE_TOKEN } from './mock-access.ts'
import { mockApi } from './mock-api.ts'
import { OWNER } from './mock-companies.ts'

// Journey J-5 (UI-019, WB-1.1.5): the MS-1.1 milestone in one run against the production build with the mocked API.
// The real-backend run is e2e-live/milestone.live.spec.ts.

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

async function acceptInvite(page: Page, password: string) {
  await page.goto(`/reset-password?token=${INVITE_TOKEN}`)
  await page.getByLabel('New password', { exact: true }).fill(password)
  await page.getByLabel('Confirm new password').fill(password)
  await page.getByRole('button', { name: 'Set password' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
}

test('J-5: Super Admin creates a company, its Admin adds a role and staff, and the staff member sees only the permitted menu', async ({ page }) => {
  await mockApi(page)
  const menu = page.getByRole('navigation', { name: 'Main' })
  const adminPassword = 'kiran-password-1' // secret-scan:ignore (dummy test value or field name, not a secret)
  const staffPassword = 'meena-password-1' // secret-scan:ignore (dummy test value or field name, not a secret)

  await page.goto('/login')
  await signIn(page, OWNER.email, OWNER.password)
  await menu.getByRole('link', { name: 'Companies' }).click()
  await page.getByRole('link', { name: 'New company' }).click()
  await page.getByLabel('Company name').fill('Sunrise Foods')
  await page.getByLabel('GSTIN').fill('24AAAAA0000A1Z8')
  await page.getByLabel('Address line 1').fill('12 Market Road')
  await page.getByLabel('City').fill('Ahmedabad')
  await page.getByLabel('Pincode').fill('380001')
  await page.getByLabel('Contact email').fill('office@sunrise.example.test')
  await page.getByLabel('Contact phone').fill('+91 79 4000 0000')
  await page.getByRole('button', { name: 'Create company' }).click()
  await expect(page.getByRole('heading', { name: 'Sunrise Foods', level: 1 })).toBeVisible()
  await page.getByRole('tab', { name: 'Company Admin' }).click()
  await page.getByRole('button', { name: 'Create Admin' }).click()
  await page.getByLabel('Full name').fill('Kiran Patel')
  await page.getByLabel('Email').fill('kiran@example.test')
  await page.getByRole('combobox', { name: 'Admin role' }).click()
  await page.getByRole('option', { name: 'Company Admin – full' }).click()
  await page.getByRole('button', { name: 'Create Admin' }).click()
  await expect(page.getByRole('button', { name: 'Reset credentials' })).toBeVisible()
  await signOut(page)

  await acceptInvite(page, adminPassword)
  await signIn(page, 'kiran@example.test', adminPassword)
  await expect(page.getByTestId('company-name')).toHaveText('Sunrise Foods')
  await menu.getByRole('link', { name: 'Roles' }).click()
  await page.getByRole('link', { name: 'Add role' }).click()
  await page.getByLabel('Name').fill('Store assistant')
  await page.getByRole('checkbox', { name: 'Staff: View' }).click()
  await page.getByRole('button', { name: 'Save role' }).click()
  await expect(page.getByRole('link', { name: 'Store assistant', exact: true })).toBeVisible()
  await menu.getByRole('link', { name: 'Staff' }).click()
  await page.getByRole('link', { name: 'Add staff' }).click()
  await page.getByLabel('Full name').fill('Meena Iyer')
  await page.getByLabel('Email').fill('meena@example.test')
  await page.getByRole('checkbox', { name: 'Store assistant' }).click()
  await page.getByRole('button', { name: 'Add staff member' }).click()
  await expect(page.getByRole('row', { name: /Meena Iyer/ })).toContainText('Invitation sent')
  await signOut(page)

  await acceptInvite(page, staffPassword)
  await signIn(page, 'meena@example.test', staffPassword)
  // The whole menu: only what the role permits, plus the entries everyone signed in has.
  await expect(menu.getByRole('link')).toHaveText(['Dashboard', 'Staff', 'Profile'])
  await menu.getByRole('link', { name: 'Staff' }).click()
  await expect(page.getByRole('link', { name: 'Meena Iyer', exact: true })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Add staff' })).toHaveCount(0)
  await expect(page.getByRole('link', { name: /^Edit/ })).toHaveCount(0)
  await expect(page.getByRole('button', { name: /^Deactivate/ })).toHaveCount(0)
  for (const path of ['/roles', '/platform/companies']) {
    await page.evaluate((to) => {
      history.pushState({}, '', to) // in-app navigation: the session lives in memory
      dispatchEvent(new PopStateEvent('popstate'))
    }, path)
    await expect(page.getByText("You don't have access to this page."), path).toBeVisible()
  }
})
