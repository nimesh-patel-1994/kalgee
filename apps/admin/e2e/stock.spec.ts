import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi, USER } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-046, UI-047, UI-048, UI-049 (WB-1.4.2): opening stock, an adjustment that waits for approval, the approval inbox and the
// stock views, against the production build with the mocked API, with the accessibility scan (WCAG 2.2 A/AA) in light and dark.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']
const HAMPER = 'Festive hamper of assorted dry fruits and sweets in a large gift box'
const RAVI = { email: 'ravi@example.test', password: 'ravi-password-1' } // secret-scan:ignore (dummy test value or field name, not a secret)
const MASALA_STOCK = '/stock/0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f5201'

async function scan(page: Page, where: string) {
  // Toasts and dialogs fade in: scan the settled page.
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

/** In-app navigation: the session lives in memory, so a full page load would sign out. */
async function openHamper(page: Page) {
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Stock on hand' }).click()
  await page.getByRole('table', { name: 'Stock: Finished goods' }).getByRole('link', { name: HAMPER }).click()
  await expect(page.getByRole('heading', { level: 1, name: HAMPER })).toBeVisible()
}

test('@WB-1.4.2 journey: opening stock and an adjustment with approval', async ({ page }) => {
  const api = await mockApi(page, { stockStaff: true })
  const menu = page.getByRole('navigation', { name: 'Main' })
  await page.goto('/login')
  await signIn(page, USER.email, USER.password)

  // The Company Admin enters the opening stock of the hamper: one batch of 10.
  await openHamper(page)
  await expect(page.getByText('No batches with stock.')).toBeVisible()
  await page.getByRole('link', { name: 'Opening stock' }).click()
  await expect(page.getByRole('heading', { level: 1, name: `Opening stock: ${HAMPER}` })).toBeVisible()
  await page.getByLabel('Quantity (pcs)').fill('10')
  await page.getByLabel('Unit cost (₹)').fill('900')
  // The expiry of a batch is required: refused before sending.
  await page.getByRole('button', { name: 'Save opening stock' }).click()
  await expect(page.getByText('Enter the expiry date.')).toBeVisible()
  await scan(page, 'opening stock with an error')
  expect(api.calls).not.toContain('POST /v1/stock/opening')
  await page.getByLabel('Expiry date').fill('2027-03-31')
  await page.getByRole('button', { name: 'Save opening stock' }).click()
  await expect(page.getByText('Opening stock saved. On hand: 10 pcs.')).toBeVisible()
  await expect(page.getByRole('heading', { level: 1, name: HAMPER })).toBeVisible()
  await expect(page.getByRole('table', { name: 'Batches, first to expire first' }).getByRole('row')).toHaveCount(2)
  await expect(page.locator('dt:text-is("On hand") + dd')).toHaveText('10 pcs')
  await signOut(page)

  // A staff member reduces it by 8 (₹7,200, above the approval value): it waits, and the stock does not change.
  await signIn(page, RAVI.email, RAVI.password)
  await expect(menu.getByRole('link', { name: /^Approvals/ })).toHaveCount(0)
  await openHamper(page)
  await expect(page.getByRole('link', { name: 'Opening stock' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Adjust' }).click()
  const dialog = page.getByRole('dialog', { name: 'Adjust stock' })
  await dialog.getByLabel('Quantity (pcs)').fill('8')
  await expect(dialog.getByRole('region', { name: 'Stock used' })).toContainText('8 pcs at ₹900.00')
  await expect(dialog.getByRole('region', { name: 'Stock used' })).toContainText('Value: ₹7,200.00')
  await dialog.getByLabel('Reason').fill('Gift boxes crushed in transit')
  await scan(page, 'adjust dialog')
  await dialog.getByRole('button', { name: 'Save adjustment' }).click()
  await expect(page.getByText('Sent for approval; stock changes after the Company Admin approves.')).toBeVisible()
  await expect(dialog).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Adjust' })).toBeFocused()
  await expect(page.locator('dt:text-is("On hand") + dd')).toHaveText('10 pcs')
  await page.evaluate(() => {
    history.pushState({}, '', '/approvals')
    dispatchEvent(new PopStateEvent('popstate'))
  })
  await expect(page.getByText("You don't have access to this page.")).toBeVisible()
  await signOut(page)

  // The Company Admin approves it; then the stock is 2 and the ledger shows the adjustment.
  await signIn(page, USER.email, USER.password)
  await menu.getByRole('link', { name: /^Approvals\s*, 1 pending$/ }).click()
  const row = page.getByRole('table', { name: 'Approval requests' }).getByRole('row', { name: new RegExp(HAMPER) })
  await expect(row).toContainText('Reduce 8 pcs')
  await expect(row).toContainText('₹7,200.00')
  await expect(row).toContainText('Ravi Kumar')
  await scan(page, 'approval inbox')
  await page.getByRole('button', { name: `Approve ${HAMPER}` }).click()
  await page.getByRole('alertdialog', { name: 'Approve this request?' }).getByRole('button', { name: 'Approve' }).click()
  await expect(page.getByText(`Approved: ${HAMPER}, reduce 8 pcs.`)).toBeVisible()
  await expect(page.getByText('Nothing waits for your approval.')).toBeVisible()
  await expect(menu.getByRole('link', { name: 'Approvals', exact: true })).toBeVisible()
  expect(api.calls.filter((call) => call.endsWith('/approve'))).toHaveLength(1)

  await openHamper(page)
  await expect(page.locator('dt:text-is("On hand") + dd')).toHaveText('2 pcs')
  await page.getByRole('tab', { name: 'Ledger' }).click()
  const ledger = page.getByRole('table', { name: 'Movements, newest first' })
  await expect(ledger.getByRole('row').nth(1)).toContainText('Adjustment')
  await expect(ledger.getByRole('row').nth(1)).toContainText('−8')
  await expect(ledger.getByRole('row').nth(1)).toContainText('Gift boxes crushed in transit')
  await expect(ledger.getByRole('row').nth(2)).toContainText('Opening')
  await expect(ledger.getByRole('row').nth(2)).toContainText('+10')
  await scan(page, 'ledger')

  await menu.getByRole('link', { name: 'Adjustments' }).click()
  await expect(page.getByRole('table', { name: 'Adjustments' }).getByRole('row', { name: new RegExp(HAMPER) })).toContainText('Applied')
})

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(`@WB-1.4.2 accessibility: ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 } })

      test('stock on hand, stock detail, opening stock, adjustments and approvals', async ({ page }) => {
        await mockApi(page, { signedIn: true })
        await open(page, '/stock')
        await scan(page, 'stock on hand')
        await open(page, '/stock?type=raw-material')
        await expect(page.getByText('Below minimum')).toBeVisible()
        await scan(page, 'raw material')
        await open(page, MASALA_STOCK)
        await scan(page, 'stock detail')
        await page.getByRole('tab', { name: 'Ledger' }).click()
        await expect(page.getByRole('table', { name: 'Movements, newest first' })).toBeVisible()
        await scan(page, 'ledger')
        await open(page, '/stock/opening?stockItemId=0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f5210')
        await expect(page.getByLabel('Lot number')).toBeVisible()
        await scan(page, 'opening stock (lots)')
        await open(page, '/stock/adjustments')
        await scan(page, 'adjustments')
        await open(page, '/approvals')
        await scan(page, 'approvals')
      })
    })
  }
}
