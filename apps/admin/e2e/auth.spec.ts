import { expect, test, type Page } from '@playwright/test'
import { mockApi, RESET_TOKEN, USER } from './mock-api.ts'

// Journey J-2 (UI-003..UI-008) against the production build, with the API mocked by `mock-api.ts`.
// The real-backend run of J-2 (link from Mailpit) belongs to the integration batch.

async function signIn(page: Page, identifier: string, password: string) {
  await page.getByLabel('Email or mobile number').fill(identifier)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
}

const storedKeys = (page: Page) => page.evaluate(() => Object.keys(localStorage).length + Object.keys(sessionStorage).length)

test('protected route: an anonymous visitor is sent to login and returns to the requested page', async ({ page }) => {
  await mockApi(page)
  await page.goto('/profile/sessions')
  await expect(page).toHaveURL(/\/login$/)
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  await signIn(page, USER.email, USER.password)
  await expect(page).toHaveURL(/\/profile\/sessions$/)
  await expect(page.getByRole('heading', { name: 'Active sessions', level: 1 })).toBeVisible()
})

test('login with the mobile number reaches the dashboard and keeps no token in storage (AC WB-1.1.2 #1)', async ({ page }) => {
  await mockApi(page)
  await page.goto('/login')
  await signIn(page, USER.mobile, USER.password)
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  await expect(page.getByTestId('company-name')).toHaveText('Sunrise Foods')
  expect(await storedKeys(page)).toBe(0)
  expect(page.url()).not.toContain('token')
})

test('a reload restores the session by silent refresh', async ({ page }) => {
  const api = await mockApi(page, { signedIn: true })
  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  expect(api.calls.filter((c) => c === 'POST /v1/auth/refresh')).toHaveLength(2)
})

test('wrong password, then lockout after 5 failures with the wait (AC WB-1.1.2 #2)', async ({ page }) => {
  await mockApi(page)
  await page.goto('/login')
  for (let attempt = 1; attempt <= 5; attempt++) {
    await signIn(page, USER.email, `wrong-${attempt}`)
    await expect(page.getByRole('alert')).toHaveText('The email/mobile number or password is wrong.')
    await expect(page.getByRole('button', { name: 'Sign in' })).toBeEnabled()
  }
  await signIn(page, USER.email, USER.password)
  await expect(page.getByRole('alert')).toHaveText('Too many attempts. Try again in 15 minutes.')
})

test('logout from the user menu returns to login and the session is gone', async ({ page }) => {
  const api = await mockApi(page, { signedIn: true })
  await page.goto('/')
  await page.getByRole('button', { name: 'User menu' }).click()
  await expect(page.getByText('Asha Verma')).toBeVisible()
  await page.getByRole('menuitem', { name: 'Sign out' }).click()
  await expect(page).toHaveURL(/\/login$/)
  expect(api.calls).toContain('POST /v1/auth/logout')
  await page.goto('/')
  await expect(page).toHaveURL(/\/login$/)
})

test('forgot and reset password: neutral message, token leaves the address bar, old password refused (AC REQ-002 #2)', async ({ page }) => {
  await mockApi(page)
  await page.goto('/login')
  await page.getByRole('link', { name: 'Forgot your password?' }).click()
  // The sign-in page has a field with the same label and stays visible while the lazy page loads.
  await expect(page.getByRole('heading', { name: 'Forgot your password?' })).toBeVisible()
  await page.getByLabel('Email or mobile number').fill(USER.email)
  await page.getByRole('button', { name: 'Send link' }).click()
  await expect(page.getByRole('status')).toHaveText('If an account exists for this email or mobile, we sent a link.')

  // The link from the email.
  await page.goto(`/reset-password?token=${RESET_TOKEN}`)
  await expect(page.getByRole('heading', { name: 'Set your password' })).toBeVisible()
  await expect(page).toHaveURL(/\/reset-password$/)
  await page.getByLabel('New password', { exact: true }).fill('a-brand-new-password')
  await page.getByLabel('Confirm new password').fill('a-brand-new-password')
  await page.getByRole('button', { name: 'Set password' }).click()
  await expect(page.getByRole('status')).toHaveText('Password set. Please sign in.')

  await signIn(page, USER.email, USER.password)
  await expect(page.getByRole('alert')).toHaveText('The email/mobile number or password is wrong.')
  await signIn(page, USER.email, 'a-brand-new-password')
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
})

test('an invalid reset link offers a new one', async ({ page }) => {
  await mockApi(page)
  await page.goto('/reset-password?token=some-expired-token-000000')
  await page.getByLabel('New password', { exact: true }).fill('a-brand-new-password')
  await page.getByLabel('Confirm new password').fill('a-brand-new-password')
  await page.getByRole('button', { name: 'Set password' }).click()
  await expect(page.getByRole('alert')).toContainText('This link is invalid or has expired.')
  await page.getByRole('link', { name: 'Request a new link' }).click()
  await expect(page).toHaveURL(/\/forgot-password$/)
})

test('change password, then log out one device and all devices (AC WB-1.1.2 #3)', async ({ page }) => {
  const api = await mockApi(page, { signedIn: true })
  await page.goto('/profile/sessions')
  await expect(page.getByText('This device')).toBeVisible()
  await page.getByRole('button', { name: 'Log out Pixel 8' }).click()
  await expect(page.getByText('Pixel 8')).toHaveCount(0)
  await expect(page.getByText('No other devices are signed in.')).toBeVisible()

  await page.getByRole('button', { name: 'User menu' }).click()
  await page.getByRole('menuitem', { name: 'Change password' }).click()
  await page.getByLabel('Current password').fill('not-my-password')
  await page.getByLabel('New password', { exact: true }).fill('a-brand-new-password')
  await page.getByLabel('Confirm new password').fill('a-brand-new-password')
  await page.getByRole('button', { name: 'Change password' }).click()
  await expect(page.getByText('The current password is wrong.')).toBeVisible()
  await page.getByLabel('Current password').fill(USER.password)
  await page.getByRole('button', { name: 'Change password' }).click()
  await expect(page.getByText('Password changed. Other devices were signed out.')).toBeVisible()

  await page.getByRole('button', { name: 'User menu' }).click()
  await page.getByRole('menuitem', { name: 'Active sessions' }).click()
  await page.getByRole('button', { name: 'Log out from all devices' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Log out everywhere' }).click()
  await expect(page).toHaveURL(/\/login$/)
  expect(api.signedIn).toBe(false)
})

test('a refused refresh in mid-session lands on login with the inactivity message', async ({ page }) => {
  const api = await mockApi(page, { signedIn: true })
  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  api.signedIn = false // the server ended the session (idle timeout): the next API call gets 401 and the refresh is refused
  await page.getByRole('button', { name: 'User menu' }).click()
  await page.getByRole('menuitem', { name: 'Active sessions' }).click()
  await expect(page).toHaveURL(/\/login\?reason=expired$/)
  await expect(page.getByRole('status')).toHaveText('You were signed out after inactivity.')
})

test('the sign-in and session screens work under the Content Security Policy without violations (SEC-UI-004)', async ({ page }) => {
  await mockApi(page)
  const policy = [
    "default-src 'self'",
    "script-src 'self'",
    "style-src 'self' 'unsafe-inline'",
    "img-src 'self' data: blob:",
    "connect-src 'self'",
    "frame-ancestors 'none'",
    "base-uri 'self'",
    "form-action 'self'",
  ].join('; ')
  await page.route(
    (url) => !url.pathname.startsWith('/v1/'),
    async (route) => {
      if (route.request().resourceType() !== 'document') return route.fallback()
      const response = await route.fetch()
      await route.fulfill({ response, headers: { ...response.headers(), 'content-security-policy': policy } })
    },
  )
  const violations: string[] = []
  await page.exposeFunction('reportViolation', (violation: string) => violations.push(violation))
  await page.addInitScript(() => {
    document.addEventListener('securitypolicyviolation', (event) => {
      void (window as unknown as { reportViolation: (v: string) => void }).reportViolation(`${event.violatedDirective} ${event.blockedURI}`)
    })
  })

  const response = await page.goto('/profile/sessions')
  expect(response?.headers()['content-security-policy']).toBe(policy)
  await signIn(page, USER.email, USER.password)
  await expect(page.getByText('This device')).toBeVisible()
  await page.getByRole('button', { name: 'Log out from all devices' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Log out everywhere' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  expect(violations).toEqual([])
})
