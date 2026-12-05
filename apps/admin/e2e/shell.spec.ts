import { expect, test } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// The shell is behind the sign-in since UI-003: every test starts with a session.
test.beforeEach(async ({ page }) => {
  await mockApi(page, { signedIn: true })
})

// UI-001 smoke: "shell loads" (WB-1.1.1), at the three widths the shell must support.
test('shell loads on desktop @smoke',async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 800 })
  await page.goto('/')
  await expect(page.getByText('Kalagee', { exact: true })).toBeVisible()
  await expect(page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Dashboard' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
})

for (const width of [375, 768]) {
  test(`shell is usable at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    await page.goto('/')
    await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
    expect(await noPageOverflow(page)).toBe(true)
    if (width < 768) {
      await page.getByRole('button', { name: 'Open menu' }).click()
      await expect(page.getByRole('dialog').getByRole('link', { name: 'Dashboard' })).toBeVisible()
    } else {
      await expect(page.getByRole('navigation', { name: 'Main' })).toBeVisible()
    }
  })
}

test('unknown route shows the 404 page', async ({ page }) => {
  await page.goto('/does-not-exist')
  await expect(page.getByRole('heading', { name: 'Page not found' })).toBeVisible()
})
