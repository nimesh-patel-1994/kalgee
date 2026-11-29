import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { INVITE_TOKEN } from './mock-access.ts'
import { mockApi } from './mock-api.ts'
import { OWNER } from './mock-companies.ts'
import { noPageOverflow } from './overflow.ts'

// Journey J-4 (UI-015..UI-018, WB-1.1.4 "create company and its Admin, log in as the Admin") against the production build
// with the mocked API, and the accessibility scan (WCAG 2.2 A/AA) of the new screens. The real-backend run belongs to the
// integration batch.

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

async function fillCompany(page: Page, gstin: string) {
  await page.getByLabel('Company name').fill('Sunrise Foods')
  await page.getByLabel('GSTIN').fill(gstin)
  await page.getByLabel('Address line 1').fill('12 Market Road')
  await page.getByLabel('City').fill('Ahmedabad')
  await page.getByLabel('Pincode').fill('380001')
  await page.getByLabel('Contact email').fill('office@sunrise.example.test')
  await page.getByLabel('Contact phone').fill('+91 79 4000 0000')
}

test('DES-040 / BUG-003: the table header stays in view while a long list scrolls', async ({ page }) => {
  await mockApi(page)
  await page.route('**/v1/platform/companies?*', async (route) => {
    const row = { id: '0', name: 'Company', gstin: '27AAPFU0939F1ZV', pan: 'AAPFU0939F', stateCode: '27', stateName: 'Maharashtra', status: 'trial', adminName: null, hasAdmin: false, deleted: false, createdAt: '2026-11-10T04:15:00Z' }
    const items = Array.from({ length: 25 }, (_, i) => ({ ...row, id: String(i), name: `Company ${i}` }))
    await route.fulfill({ json: { page: 1, pageSize: 25, totalCount: 25, hasNextPage: false, items } })
  })
  await page.goto('/login')
  await signIn(page, OWNER.email, OWNER.password)
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Companies' }).click()
  const header = page.getByRole('columnheader', { name: 'Name' })
  await expect(page.getByRole('link', { name: 'Company 24' })).toBeAttached()
  const before = (await header.boundingBox())!.y

  await page.getByRole('link', { name: 'Company 24' }).scrollIntoViewIfNeeded()

  await expect(page.getByRole('link', { name: 'Company 0', exact: true })).not.toBeInViewport()
  await expect(header).toBeInViewport()
  expect(Math.abs((await header.boundingBox())!.y - before)).toBeLessThan(before)
})

test('J-4: create a company and its Admin, log in as the company, then log in as the Admin', async ({ page }) => {
  const api = await mockApi(page)
  const menu = page.getByRole('navigation', { name: 'Main' })
  const banner = page.getByRole('region', { name: 'Login as a company' })
  const password = 'kiran-password-1' // secret-scan:ignore (dummy test value or field name, not a secret)

  await page.goto('/login')
  await signIn(page, OWNER.email, OWNER.password)
  await menu.getByRole('link', { name: 'Companies' }).click()
  await page.getByRole('link', { name: 'New company' }).click()

  // AC WB-1.1.4 #2: a wrong GSTIN is a field error and nothing is sent.
  await fillCompany(page, '24aaaaa0000a1z5')
  await page.getByRole('button', { name: 'Create company' }).click()
  await expect(page.getByText('The check character of the GSTIN is wrong. Check the number.')).toBeVisible()
  expect(api.calls).not.toContain('POST /v1/platform/companies')
  await page.getByLabel('GSTIN').fill('24AAAAA0000A1Z8')
  await expect(page.getByLabel('PAN', { exact: true })).toHaveValue('AAAAA0000A')
  await expect(page.getByLabel('State')).toHaveValue('Gujarat')
  await page.getByRole('button', { name: 'Create company' }).click()
  await expect(page.getByRole('heading', { name: 'Sunrise Foods', level: 1 })).toBeVisible()

  // AC WB-1.1.4 #1: the same GSTIN is refused.
  await menu.getByRole('link', { name: 'Companies' }).click()
  await page.getByRole('link', { name: 'New company' }).click()
  await fillCompany(page, '24AAAAA0000A1Z8')
  await page.getByRole('button', { name: 'Create company' }).click()
  await expect(page.getByText('Another company already uses this GSTIN.')).toBeVisible()
  await menu.getByRole('link', { name: 'Companies' }).click()
  await page.getByRole('link', { name: 'Sunrise Foods' }).click()

  // AC WB-1.1.4 #3: one Admin; no second-Admin action once it exists.
  await page.getByRole('tab', { name: 'Company Admin' }).click()
  await page.getByRole('button', { name: 'Create Admin' }).click()
  await page.getByLabel('Full name').fill('Kiran Patel')
  await page.getByLabel('Email').fill('kiran@example.test')
  await page.getByRole('combobox', { name: 'Admin role' }).click()
  await page.getByRole('option', { name: 'Company Admin – full' }).click()
  await page.getByRole('button', { name: 'Create Admin' }).click()
  await expect(page.getByRole('button', { name: 'Reset credentials' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Create Admin' })).toHaveCount(0)
  const detailUrl = page.url()

  // AC WB-1.1.4 #4: 'login as', change a record; the audit entry names the Super Admin.
  await page.getByRole('button', { name: 'Log in as this company' }).click()
  await page.getByLabel('Reason').fill('Set up the first role')
  await page.getByRole('button', { name: 'Start login-as' }).click()
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  await expect(banner).toContainText('You are acting as Sunrise Foods (Super Admin). Every change is recorded.')
  await expect(page.getByTestId('company-name')).toHaveText('Sunrise Foods')
  await expect(menu.getByRole('link', { name: 'Companies' })).toHaveCount(0)
  await expectNoViolations(page)
  await menu.getByRole('link', { name: 'Roles' }).click()
  await page.getByRole('link', { name: 'Add role' }).click()
  await page.getByLabel('Name').fill('Support viewer')
  await page.getByRole('checkbox', { name: 'Staff: View' }).click()
  await page.getByRole('button', { name: 'Save role' }).click()
  await page.getByRole('link', { name: 'Support viewer', exact: true }).click()
  await expect(banner).toBeVisible()
  await page.getByRole('button', { name: 'History' }).click()
  const drawer = page.getByRole('dialog', { name: 'History' })
  await expect(drawer).toContainText('by Platform Owner')
  await expect(drawer).toContainText('via login-as')
  await page.keyboard.press('Escape')

  await banner.getByRole('button', { name: 'End' }).click()
  await expect(page.getByRole('heading', { name: 'Sunrise Foods', level: 1 })).toBeVisible()
  expect(page.url()).toBe(detailUrl)
  await expect(banner).toHaveCount(0)
  await expect(menu.getByRole('link', { name: 'Companies' })).toBeVisible()
  expect(await page.evaluate(() => localStorage.length + sessionStorage.length)).toBe(0)
  await signOut(page)

  // The Company Admin sets a password from the invite and signs in to the own company.
  await page.goto(`/reset-password?token=${INVITE_TOKEN}`)
  await page.getByLabel('New password', { exact: true }).fill(password)
  await page.getByLabel('Confirm new password').fill(password)
  await page.getByRole('button', { name: 'Set password' }).click()
  await page.goto('/login')
  await signIn(page, 'kiran@example.test', password)
  await expect(page.getByTestId('company-name')).toHaveText('Sunrise Foods')
  await expect(menu.getByRole('link', { name: 'Roles' })).toBeVisible()
  await expect(menu.getByRole('link', { name: 'Companies' })).toHaveCount(0)
  await expect(banner).toHaveCount(0)
})

for (const width of [375, 1280]) {
  test(`axe: company list, form, detail, dialogs and the login-as banner have no violations at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    await mockApi(page, { signedIn: true, role: 'super_admin' })
    const scan = async () => {
      await expectNoViolations(page)
      expect(await noPageOverflow(page)).toBe(true)
    }
    const name = 'Lakshmi Traders and Cold Storage with a long trading name'

    await page.goto('/platform/companies')
    await expect(page.getByRole('link', { name })).toBeVisible()
    await scan()
    await page.getByLabel('Search').fill('nothing like this')
    await expect(page.getByText('No company matches these filters.')).toBeVisible()
    await scan()
    await page.getByRole('button', { name: 'Clear filters' }).click()

    await page.getByRole('link', { name: 'New company' }).click()
    await page.getByRole('button', { name: 'Create company' }).click()
    await expect(page.getByText('Enter the company name.')).toBeVisible()
    await scan()

    await page.goto('/platform/companies')
    await page.getByRole('link', { name }).click()
    await expect(page.getByRole('heading', { name, level: 1 })).toBeVisible()
    await expect(page.getByText('4 Dock Road, Mumbai, 400001')).toBeVisible()
    await scan()
    await page.getByRole('link', { name: 'Edit', exact: true }).click()
    await expect(page.getByLabel('GSTIN')).toHaveValue('27AAPFU0939F1ZV')
    await scan()
    await page.getByRole('link', { name: 'Cancel' }).click()

    await page.getByRole('tab', { name: 'Company Admin' }).click()
    await expect(page.getByText('This company has no Company Admin yet.')).toBeVisible()
    await scan()
    await page.getByRole('button', { name: 'Create Admin' }).click()
    await page.getByRole('button', { name: 'Create Admin' }).click()
    await expect(page.getByText('Choose an admin role.')).toBeVisible()
    await scan()
    await page.getByRole('tab', { name: 'Usage' }).click()
    await expect(page.getByText('Orders this month')).toBeVisible()
    await scan()

    await page.getByRole('button', { name: 'Delete' }).click()
    await expect(page.getByRole('alertdialog')).toBeVisible()
    await scan()
    await page.keyboard.press('Escape')
    await expect(page.getByRole('button', { name: 'Delete' })).toBeFocused()

    await page.getByRole('button', { name: 'Suspend' }).click()
    await expect(page.getByRole('dialog')).toBeVisible()
    await scan()
    await page.getByLabel('Reason').fill('Payment overdue')
    await page.getByRole('button', { name: 'Suspend company' }).click()
    await expect(page.getByRole('button', { name: 'Reactivate' })).toBeVisible()
    await page.getByRole('tab', { name: 'Status history' }).click()
    await expect(page.getByRole('table', { name: 'Status history' })).toContainText('Payment overdue')
    await scan()

    await page.getByRole('button', { name: 'Log in as this company' }).click()
    await expect(page.getByRole('dialog')).toBeVisible()
    await scan()
    await page.getByLabel('Reason').fill('Support call')
    await page.getByRole('button', { name: 'Start login-as' }).click()
    await expect(page.getByRole('region', { name: 'Login as a company' })).toContainText('This company is suspended.')
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    await scan()
  })
}
