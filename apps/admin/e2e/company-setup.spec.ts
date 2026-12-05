import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-033, UI-034, UI-035, UI-038 (WB-1.3.1): company settings, Master Configuration, the subscription page and units,
// against the production build with the mocked API, with the accessibility scan (WCAG 2.2 A/AA) in light and dark.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function scan(page: Page, where: string) {
  // Toasts, sheets and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, `${where}: ${JSON.stringify(results.violations.map((v) => ({ id: v.id, nodes: v.nodes.map((n) => [n.target, n.any[0]?.message]) })))}`).toEqual([])
  expect(await noPageOverflow(page), `${where}: sideways scroll`).toBe(true)
}

async function open(page: Page, path: string) {
  await page.goto(path)
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await expect(page.getByRole('status', { name: /^Loading/ })).toHaveCount(0)
}

async function choose(page: Page, combobox: string, option: string | RegExp) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option }).click()
}

test('@WB-1.3.1 journey: settings, Master Configuration, subscription and units', async ({ page }) => {
  const api = await mockApi(page, { signedIn: true })

  // The bank account number comes back as its last four characters only.
  await open(page, '/settings/company')
  await page.getByRole('tab', { name: 'Bank' }).click()
  await expect(page.getByText('Saved, ends in 4321')).toBeVisible()
  await page.getByRole('button', { name: 'Replace Account number' }).click()
  await page.getByLabel('Account number', { exact: true }).fill('123456789098765')
  await page.getByRole('button', { name: 'Save bank details' }).click()
  await expect(page.getByText('Saved, ends in 8765')).toBeVisible()

  // Unsaved changes ask before the tab changes.
  await page.getByLabel('Branch').fill('Satellite')
  await page.getByRole('tab', { name: 'Stock rules' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Keep editing' }).click()
  await expect(page.getByLabel('Branch')).toHaveValue('Satellite')
  await page.getByRole('tab', { name: 'Stock rules' }).click()
  await page.getByRole('button', { name: 'Discard changes' }).click()
  await expect(page.getByRole('region', { name: 'Fixed stock rules' }).getByText('Always on')).toHaveCount(2)
  await expect(page).toHaveURL(/tab=stock-rules/)

  // WhatsApp on without a key stays inactive; with a key it is active and only the end of the key is shown.
  const menu = page.getByRole('navigation', { name: 'Main' })
  await menu.getByRole('link', { name: 'Master Configuration' }).click()
  const whatsapp = page.getByRole('row').filter({ has: page.getByRole('switch', { name: 'WhatsApp' }) })
  await whatsapp.getByRole('switch').click()
  await expect(whatsapp.getByText('Keys needed')).toBeVisible()
  await whatsapp.getByRole('button', { name: 'Configure WhatsApp' }).click()
  const sheet = page.getByRole('dialog')
  await sheet.getByLabel('API key', { exact: true }).fill('dummy-key-value-98765')
  await sheet.getByRole('button', { name: 'Save' }).click()
  await expect(sheet).toHaveCount(0)
  await expect(whatsapp.getByText('Active', { exact: true })).toBeVisible()
  await whatsapp.getByRole('button', { name: 'Configure WhatsApp' }).click()
  await expect(sheet.getByText('Saved, ends in 8765')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(whatsapp.getByRole('button', { name: 'Configure WhatsApp' })).toBeFocused()

  await menu.getByRole('link', { name: 'Subscription' }).click()
  await expect(page.getByText('Staff 3 of 5')).toBeVisible()
  await expect(page.getByText('1 Dec 2026')).toBeVisible()

  await menu.getByRole('link', { name: 'Units' }).click()
  await page.getByRole('button', { name: 'New unit' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Code').fill('crate')
  await dialog.getByLabel('Name').fill('Crate')
  await choose(page, 'Converts to', /\(pcs\)/)
  await dialog.getByLabel('Factor').fill('24')
  await dialog.getByRole('button', { name: 'Create unit' }).click()
  await expect(page.getByRole('table', { name: 'Units' }).getByText('1 crate = 24 pcs')).toBeVisible()
  await page.getByLabel('Quantity').fill('2')
  await choose(page, 'From unit', /\(box\)/)
  await choose(page, 'To unit', /\(pcs\)/)
  await page.getByRole('button', { name: 'Convert' }).click()
  await expect(page.getByText('2 box = 24 pcs')).toBeVisible()
  await page.getByRole('button', { name: 'Delete pcs' }).click()
  await page.getByRole('button', { name: 'Delete unit' }).click()
  await expect(page.getByText(/Pieces was not deleted\. It is in use/)).toBeVisible()

  expect(api.calls.filter((call) => call === 'PATCH /v1/company/settings')).toHaveLength(1)
})

test('@WB-1.3.1 the platform owner, not acting as a company, gets the 403 page', async ({ page }) => {
  await mockApi(page, { signedIn: true, role: 'super_admin' })
  for (const path of ['/settings/company', '/settings/master-configuration']) {
    await open(page, path)
    await expect(page.getByRole('heading', { name: 'No access' })).toBeVisible()
  }
})

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(`@WB-1.3.1 accessibility: ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 } })

      test('company settings tabs', async ({ page }) => {
        await mockApi(page, { signedIn: true })
        for (const tab of ['profile', 'bank', 'invoices', 'alerts', 'stock-rules', 'session']) {
          await open(page, `/settings/company?tab=${tab}`)
          await scan(page, tab)
        }
        await open(page, '/settings/company?tab=invoices')
        await page.getByLabel('Invoice prefix').fill('')
        await page.getByRole('button', { name: 'Save invoice settings' }).click()
        await expect(page.locator('[aria-invalid="true"]')).toHaveCount(1)
        await scan(page, 'invoices with errors')
        await page.getByRole('tab', { name: 'Session' }).click()
        await expect(page.getByRole('alertdialog')).toBeVisible()
        await scan(page, 'unsaved changes')
      })

      test('Master Configuration, subscription and units', async ({ page }) => {
        await mockApi(page, { signedIn: true })
        await open(page, '/settings/master-configuration')
        await scan(page, 'master configuration')
        await page.getByRole('button', { name: 'Configure Monthly CA pack' }).click()
        await page.getByRole('dialog').getByRole('button', { name: 'Add email' }).click()
        await scan(page, 'feature sheet')
        await open(page, '/settings/subscription')
        await expect(page.getByText('Staff 3 of 5')).toBeVisible()
        await scan(page, 'subscription')
        await open(page, '/masters/units')
        await page.getByLabel('Quantity').fill('2')
        await choose(page, 'From unit', /\(box\)/)
        await choose(page, 'To unit', /\(pcs\)/)
        await page.getByRole('button', { name: 'Convert' }).click()
        await expect(page.getByText('2 box = 24 pcs')).toBeVisible()
        await scan(page, 'units')
        await page.getByRole('button', { name: 'Edit box' }).click()
        await expect(page.getByRole('dialog')).toBeVisible()
        await scan(page, 'unit dialog')
      })
    })
  }
}
