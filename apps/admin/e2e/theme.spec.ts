import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-T-066 (UI-063): the main screens in light and dark at 375 and 1280 px against the production build with the mocked
// API. Plus what only a real browser shows of REQ-148 / REQ-149: the stored choice after a reload, the generated
// asterisk outside the accessible name, and a button that stays under the pointer when a blur message appears.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function scan(page: Page, where: string) {
  // Toasts, sheets and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, `${where}: ${JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.map((n) => [n.target, n.any[0]?.message]) })))}`).toEqual([])
  expect(await noPageOverflow(page), `${where}: sideways scroll`).toBe(true)
}

const isDark = (page: Page) => page.evaluate(() => document.documentElement.classList.contains('dark'))

async function open(page: Page, path: string) {
  await page.goto(path)
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await expect(page.getByRole('status', { name: /^Loading/ })).toHaveCount(0)
}

/** Sends the empty form and scans it with the highlighted fields. */
async function refused(page: Page, button: string | RegExp, scope: Page | Locator, where: string) {
  await scope.getByRole('button', { name: button }).click()
  await expect(scope.locator('[aria-invalid="true"]').first()).toBeVisible()
  await scan(page, where)
}

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(`UI-T-066: ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 } })

      test('signed-out screens', async ({ page }) => {
        await mockApi(page)
        await open(page, '/login')
        expect(await isDark(page)).toBe(theme === 'dark')
        await scan(page, 'login')
        await refused(page, 'Sign in', page, 'login with errors')
        await page.getByRole('button', { name: 'Theme' }).click()
        await expect(page.getByRole('menuitemradio', { name: 'System' })).toBeChecked()
        await scan(page, 'theme menu')
        await open(page, '/forgot-password')
        await scan(page, 'forgot password')
        await open(page, '/reset-password?token=reset-token-0123456789abcdef')
        await refused(page, 'Set password', page, 'reset password with errors')
      })

      test('company screens', async ({ page }) => {
        await mockApi(page, { signedIn: true })
        for (const path of ['/', '/staff', '/roles', '/settings/subscription', '/profile', '/profile/sessions']) {
          await open(page, path)
          await scan(page, path)
        }
        await open(page, '/staff/new')
        await expect(page.getByRole('checkbox').first()).toBeVisible()
        await refused(page, 'Add staff member', page, 'new staff with errors')
        await open(page, '/roles/new')
        await refused(page, 'Save role', page, 'new role with errors')
        await open(page, '/profile/password')
        await refused(page, 'Change password', page, 'change password with errors')
        if (width < 768) {
          await page.getByRole('button', { name: 'Open menu' }).click()
          await expect(page.getByRole('dialog')).toBeVisible()
          await scan(page, 'menu sheet')
        }
      })

      test('platform screens', async ({ page }) => {
        await mockApi(page, { signedIn: true, role: 'super_admin' })
        for (const path of [
          '/platform/dashboard',
          '/platform/companies',
          '/platform/plans',
          '/platform/billing',
          '/platform/categories',
          '/platform/announcements',
          '/platform/admin-roles',
          '/platform/activity',
          '/platform/offboarding',
          '/platform/settings',
        ]) {
          await open(page, path)
          await scan(page, path)
        }
        await open(page, '/platform/companies/new')
        await refused(page, 'Create company', page, 'new company with errors')
        await open(page, '/platform/plans/new')
        await refused(page, 'Create plan', page, 'new plan with errors')
        await open(page, '/platform/categories')
        await page.getByRole('button', { name: 'New category' }).click()
        const dialog = page.getByRole('dialog')
        await expect(dialog.getByRole('combobox', { name: 'Compliance profile' })).toBeVisible()
        await refused(page, 'Create category', dialog, 'category dialog with errors')
      })
    })
  }
}

test('a chosen Light theme stays after a reload on a dark device; System removes the stored value (REQ-148)', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'dark' })
  await mockApi(page, { signedIn: true })
  await open(page, '/')
  expect(await isDark(page)).toBe(true)
  expect(await page.evaluate(() => getComputedStyle(document.documentElement).colorScheme)).toBe('dark')
  expect(await page.evaluate(() => localStorage.length)).toBe(0)

  const choose = async (name: string) => {
    await page.getByRole('button', { name: 'Theme' }).click()
    await page.getByRole('menuitemradio', { name }).click()
  }
  await choose('Light')
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  expect(await isDark(page)).toBe(false)
  expect(await page.evaluate(() => ({ ...localStorage }))).toEqual({ 'kalgee.theme': 'light' })

  await choose('System')
  expect(await isDark(page)).toBe(true)
  expect(await page.evaluate(() => localStorage.length)).toBe(0)
  await page.emulateMedia({ colorScheme: 'light' })
  await expect.poll(() => isDark(page)).toBe(false)
})

test('the asterisk follows the title without a space and is no part of the accessible name (REQ-149)', async ({ page }) => {
  await mockApi(page, { signedIn: true })
  await open(page, '/staff/new')
  const name = page.getByRole('textbox', { name: 'Full name', exact: true })
  await expect(name).toHaveAttribute('aria-required', 'true')
  await expect(page.getByLabel('Full name', { exact: true })).toBeVisible()

  const title = page.locator('label [data-required-mark]', { hasText: 'Full name' })
  expect(await title.evaluate((element) => ({ text: element.parentElement?.textContent, mark: getComputedStyle(element, '::after').content }))).toEqual({
    text: 'Full name',
    mark: '"*" / ""',
  })
  const spacing = await title.evaluate((element) => {
    const range = document.createRange()
    range.selectNodeContents(element)
    const after = getComputedStyle(element, '::after')
    return { extra: element.getBoundingClientRect().right - range.getBoundingClientRect().right, margin: after.marginLeft, padding: after.paddingLeft }
  })
  expect(spacing.extra).toBeGreaterThan(0) // the asterisk is drawn
  expect(spacing).toMatchObject({ margin: '0px', padding: '0px' })

  // Chromium's own accessibility tree: what a screen reader is given.
  const session = await page.context().newCDPSession(page)
  const { nodes } = await session.send('Accessibility.getFullAXTree')
  const names = nodes.filter((node) => !node.ignored && node.role?.value === 'textbox').map((node) => String(node.name?.value))
  expect(names).toContain('Full name')
  expect(names).toContain('Email')
  expect(nodes.filter((node) => !node.ignored && String(node.name?.value ?? '').includes('*') && node.role?.value !== 'StaticText')).toEqual([])
  await expect(page.getByRole('group', { name: 'Roles', exact: true })).toBeVisible()
})

test('a click made while leaving an empty required field is not lost to its message (REQ-149)', async ({ page }) => {
  await mockApi(page, { signedIn: true })
  await open(page, '/staff/new')
  const role = page.getByRole('checkbox').first()
  await expect(role).not.toBeChecked()
  const email = page.getByRole('textbox', { name: 'Email', exact: true })
  await email.focus()
  await role.click()
  await expect(role).toBeChecked()
  await expect(email).toHaveAttribute('aria-invalid', 'true')

  await open(page, '/profile/password')
  await page.getByLabel('Current password', { exact: true }).focus()
  const show = page.getByRole('button', { name: 'Show password' }).nth(1)
  await show.click()
  await expect(page.getByRole('button', { name: 'Hide password' })).toHaveCount(1)
  await expect(page.getByText('Enter your current password.')).toBeVisible()
})

test('an empty required field is highlighted on blur, and the button pressed right then still works (REQ-149)', async ({ page }) => {
  await mockApi(page, { signedIn: true, role: 'super_admin' })
  await open(page, '/platform/categories')
  await page.getByRole('button', { name: 'New category' }).click()
  const dialog = page.getByRole('dialog')
  const name = dialog.getByRole('textbox', { name: 'Name', exact: true })
  await expect(name).toHaveAttribute('aria-invalid', 'false')
  const plain = await name.evaluate((element) => getComputedStyle(element).backgroundColor)
  await name.focus()
  await dialog.getByRole('button', { name: 'Close' }).click()
  await expect(dialog).toHaveCount(0)

  await page.getByRole('button', { name: 'New category' }).click()
  await name.focus()
  await page.keyboard.press('Tab')
  await expect(dialog.getByText('Enter a name.')).toBeVisible()
  await expect(name).toHaveAttribute('aria-invalid', 'true')
  // The light theme's danger and danger background, once the colour transition has ended; also on the focused field.
  const look = () => name.evaluate((element) => ({ background: getComputedStyle(element).backgroundColor, border: getComputedStyle(element).borderTopColor }))
  const highlighted = { background: 'rgb(253, 232, 232)', border: 'rgb(168, 27, 27)' }
  await expect.poll(look).toEqual(highlighted)
  await name.focus()
  await expect.poll(look).toEqual(highlighted)
  expect(plain).not.toBe(highlighted.background)

  await open(page, '/platform/companies/new')
  await page.getByLabel('Company name').focus()
  await page.getByRole('link', { name: 'Cancel' }).click()
  await expect(page).toHaveURL(/\/platform\/companies$/)
})
