import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { PRODUCTS_CSV } from './mock-journey.ts'
import { noPageOverflow } from './overflow.ts'

// UI-056 (WB-1.4.4, phase gate): every screen of the PH-1 route table (`src/app/router.tsx`), scanned with axe (WCAG 2.2 A/AA)
// in light and dark on a phone and a desktop width: no finding of any impact and no sideways page scroll. Dialogs and error
// states are scanned by the specs of their features.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function scan(page: Page, where: string) {
  // Toasts, sheets and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect.soft(results.violations.map((v) => `${where}: ${v.id} (${v.impact}) ${v.nodes.map((n) => n.target).join(' ')}`)).toEqual([])
  expect.soft(await noPageOverflow(page), `${where}: sideways scroll`).toBe(true)
}

async function loaded(page: Page) {
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await expect(page.getByRole('status', { name: /^Loading/ })).toHaveCount(0)
}

async function visit(page: Page, path: string) {
  await page.goto(path)
  await loaded(page)
  await scan(page, path)
}

/** Opens a record from its list, for the ids the mock makes itself. */
async function record(page: Page, list: string, name: string | RegExp, where: string) {
  await page.goto(list)
  await loaded(page)
  await page.getByRole('main').getByRole('link', { name }).first().click()
  await expect(page).not.toHaveURL(new RegExp(`${list}$`))
  await loaded(page)
  await scan(page, where)
}

const PRODUCT = '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f5001'
const HAMPER_STOCK = '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f5202'

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(`@WB-1.4.4 UI-056 PH-1 screens: ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 } })

      test('signed-out screens', async ({ page }) => {
        await mockApi(page)
        for (const path of ['/login', '/forgot-password', '/reset-password?token=reset-token-0123456789abcdef']) await visit(page, path)
      })

      test('workspace, products and stock', async ({ page }) => {
        test.setTimeout(150_000)
        await mockApi(page, { signedIn: true })
        for (const path of [
          '/',
          '/products',
          '/products/new',
          `/products/${PRODUCT}`,
          '/stock',
          '/stock?type=raw-material',
          `/stock/${HAMPER_STOCK}`,
          `/stock/opening?stockItemId=${HAMPER_STOCK}`,
          '/stock/adjustments',
          '/stock/wastage',
          '/stock/expiry',
          '/stock/valuation',
          '/approvals',
          '/alerts',
          '/raw-materials',
          '/packing-items',
          '/labels',
        ]) {
          await visit(page, path)
        }
        await page.goto('/imports/new?entity=products')
        await loaded(page)
        await scan(page, 'import products')
        await page.getByLabel('File', { exact: true }).setInputFiles(PRODUCTS_CSV)
        await page.getByRole('button', { name: 'Upload and check' }).click()
        await expect(page.getByRole('table', { name: 'Rows of the file' })).toBeVisible({ timeout: 15_000 })
        await scan(page, 'import job')
      })

      test('masters, team, settings and account', async ({ page }) => {
        test.setTimeout(150_000)
        await mockApi(page, { signedIn: true, mayExport: true })
        for (const path of [
          '/masters/categories',
          '/masters/brands',
          '/masters/units',
          '/masters/suppliers',
          '/masters/suppliers/new',
          '/staff',
          '/staff/new',
          '/roles',
          '/roles/new',
          '/settings/company',
          '/settings/master-configuration',
          '/settings/subscription',
          '/settings/tax',
          '/profile',
          '/profile/password',
          '/profile/sessions',
          '/403',
          '/does-not-exist',
        ]) {
          await visit(page, path)
        }
        await record(page, '/masters/suppliers', 'Banyan Packaging Works', 'supplier')
        await record(page, '/staff', /^Ravi Kumar/, 'staff member')
        await record(page, '/roles', 'Sales', 'role')
      })

      test('platform screens', async ({ page }) => {
        test.setTimeout(150_000)
        await mockApi(page, { signedIn: true, role: 'super_admin' })
        for (const path of [
          '/platform/dashboard',
          '/platform/companies',
          '/platform/companies/new',
          '/platform/companies/0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0801',
          '/platform/companies/0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0801/edit',
          '/platform/plans',
          '/platform/plans/new',
          '/platform/billing',
          '/platform/admin-roles',
          '/platform/admin-roles/new',
          '/platform/categories',
          '/platform/announcements',
          '/platform/activity',
          '/platform/offboarding',
          '/platform/settings',
        ]) {
          await visit(page, path)
        }
        await record(page, '/platform/plans', /.+/, 'plan')
        await record(page, '/platform/admin-roles', 'Company Admin without export', 'admin role')
      })
    })
  }
}
