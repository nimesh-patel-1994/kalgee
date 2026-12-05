import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-025 to UI-031 (WB-1.2.3): platform administration and online payment against the production build with the mocked
// API, with the accessibility scan (WCAG 2.2 A/AA) at phone and desktop width.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function scan(page: Page) {
  // Toasts, sheets and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations, JSON.stringify(results.violations.map((v) => ({ id: v.id, targets: v.nodes.map((n) => n.target) })))).toEqual([])
  expect(await noPageOverflow(page)).toBe(true)
}

async function choose(page: Page, combobox: string, option: string | RegExp) {
  await page.getByRole('combobox', { name: combobox }).click()
  await page.getByRole('option', { name: option, exact: true }).click()
}

async function go(page: Page, width: number, name: string) {
  if (width < 768) await page.getByRole('button', { name: 'Open menu' }).click()
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name, exact: true }).click()
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
}

// SEC-UI-004: the policy of docs/security.md with the Razorpay hosts. The checkout opens a frame from api.razorpay.com.
const CSP = [
  "default-src 'self'",
  "script-src 'self' https://checkout.razorpay.com",
  "style-src 'self' 'unsafe-inline'",
  "img-src 'self' data: blob:",
  "connect-src 'self' https://api.razorpay.com https://lumberjack.razorpay.com",
  'frame-src https://checkout.razorpay.com https://api.razorpay.com',
  "frame-ancestors 'none'",
  "base-uri 'self'",
  "form-action 'self'",
].join('; ')

// Stands in for Razorpay's checkout.js: the test picks the outcome with its buttons.
const CHECKOUT_STUB = `window.Razorpay = function (options) {
  this.open = function () {
    var box = document.createElement('div')
    box.setAttribute('role', 'dialog')
    box.setAttribute('aria-label', 'Test checkout')
    box.style.cssText = 'position:fixed;bottom:0;left:0;z-index:100;background:white;padding:16px'
    ;[['Pay', function () { options.handler() }], ['Close checkout', function () { options.modal.ondismiss() }]].forEach(function (choice) {
      var button = document.createElement('button')
      button.textContent = choice[0]
      button.onclick = function () { box.remove(); choice[1]() }
      box.append(button)
    })
    document.body.append(box)
  }
}`

for (const width of [375, 1280]) {
  test(`@WB-1.2.3 journey: announcements and online payment of the Company Admin at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    const violations: string[] = []
    page.on('console', (message) => {
      if (/Content Security Policy/i.test(message.text())) violations.push(message.text())
    })
    await page.route('**/*', async (route) => {
      if (route.request().resourceType() !== 'document') return route.fallback()
      const response = await route.fetch()
      await route.fulfill({ response, headers: { ...response.headers(), 'content-security-policy': CSP } })
    })
    const api = await mockApi(page, { signedIn: true, companyInvoice: true })
    // Registered after the mock API, whose `/v1/` pattern also matches the script's address.
    let scripts = 0
    await page.route('https://checkout.razorpay.com/**', (route) => {
      scripts++
      return route.fulfill({ contentType: 'application/javascript', body: CHECKOUT_STUB })
    })

    await page.goto('/')
    const banners = page.getByRole('region', { name: 'Announcements' })
    await expect(banners.locator('p').first()).toContainText('Maintenance: Planned maintenance')
    await expect(banners).toContainText('<b>Shown as text.</b>')
    await scan(page)
    await banners.getByRole('button', { name: /^Dismiss Planned maintenance/ }).click()
    await expect(banners).not.toContainText('Planned maintenance')
    await expect(banners).toContainText('New reports')

    await go(page, width, 'Subscription')
    await expect(page.getByRole('table', { name: 'Your invoices' })).toContainText('KLG/2627/00090')
    await expect(banners).not.toContainText('Planned maintenance')
    await scan(page)
    const download = page.waitForEvent('download')
    await page.getByRole('button', { name: 'Download PDF of KLG/2627/00090' }).click()
    expect((await download).suggestedFilename()).toBe('KLG-2627-00090.pdf')
    expect(scripts).toBe(0)

    const pay = page.getByRole('button', { name: 'Pay now: KLG/2627/00090' })
    await pay.click()
    await page.getByRole('button', { name: 'Close checkout' }).click()
    await expect(page.getByText(/was not completed/)).toBeVisible()
    await scan(page)
    await page.getByRole('button', { name: 'Try again' }).click()
    await page.getByRole('button', { name: 'Pay', exact: true }).click()
    await expect(page.getByText(/Waiting for confirmation/)).toBeVisible()
    await expect(page.getByRole('table', { name: 'Your invoices' })).toContainText('Due')
    await scan(page)
    api.confirmPayments()
    await expect(page.getByText(/Payment received\. Invoice/)).toBeVisible({ timeout: 10_000 })
    await expect(page.getByRole('table', { name: 'Your invoices' })).toContainText('Paid')
    await expect(pay).toHaveCount(0)
    await scan(page)
    expect(scripts).toBe(1)
    expect(violations).toEqual([])
  })

  test(`@WB-1.2.3 journey: dashboard, announcements, categories, settings, activity and offboarding at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 })
    const api = await mockApi(page, { signedIn: true, role: 'super_admin' })
    await page.goto('/')
    const dialog = page.getByRole('dialog')
    const alert = page.getByRole('alertdialog')

    await go(page, width, 'Platform dashboard')
    await expect(page.getByRole('table', { name: 'Plan distribution report' })).toContainText('75%')
    await expect(page.getByText('No paid invoice in the last 30 days.')).toBeVisible()
    await expect(page.getByRole('region', { name: 'Announcements' })).toHaveCount(0)
    await scan(page)

    await go(page, width, 'Announcements')
    await expect(page.getByRole('table', { name: 'Announcement list' })).toContainText('New reports')
    await scan(page)
    await page.getByRole('button', { name: 'New announcement' }).click()
    await dialog.getByRole('button', { name: 'Create announcement' }).click()
    await expect(dialog.getByText('Enter a title.')).toBeVisible()
    await scan(page)
    await dialog.getByLabel('Title').fill('Holiday hours')
    await dialog.getByLabel('Message').fill('Support is closed on Monday.')
    await dialog.getByRole('button', { name: 'Create announcement' }).click()
    await expect(dialog).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'New announcement' })).toBeFocused()
    await page.getByRole('button', { name: 'End now: New reports' }).click()
    await alert.getByRole('button', { name: 'End announcement' }).click()
    await expect(page.getByRole('row', { name: /New reports/ })).toContainText('Ended')

    await go(page, width, 'Global categories')
    await expect(page.getByRole('table', { name: 'Category list' })).toContainText('Spices')
    await scan(page)
    await page.getByRole('button', { name: 'New category' }).click()
    await dialog.getByLabel('Name').fill('Sweets')
    await choose(page, 'Compliance profile', 'Food')
    await expect(dialog.getByText(/FSSAI licence number/)).toBeVisible()
    await scan(page)
    await dialog.getByRole('button', { name: 'Create category' }).click()
    await expect(page.getByRole('row', { name: /Sweets/ })).toContainText('Food')
    await page.getByRole('button', { name: /^Delete Groceries/ }).click()
    await alert.getByRole('button', { name: 'Delete category' }).click()
    await expect(page.getByRole('alert')).toContainText('Delete or move its sub-categories first.')
    await scan(page)

    await go(page, width, 'Settings')
    await expect(page.getByRole('tab', { name: 'Billing' })).toBeVisible()
    await scan(page)
    await page.getByRole('tab', { name: 'Online payments' }).click()
    await page.getByLabel('Razorpay key ID', { exact: true }).fill('rzp_test_dummyAB12')
    await page.getByRole('button', { name: 'Save Online payments settings' }).click()
    await expect(page.getByText('Saved, ends in AB12')).toBeVisible()
    await scan(page)
    await page.reload()
    await page.getByRole('tab', { name: 'Online payments' }).click()
    await expect(page.getByText('Saved, ends in AB12')).toBeVisible()
    await page.getByRole('button', { name: 'Replace Razorpay key ID' }).click()
    await expect(page.getByLabel('Razorpay key ID', { exact: true })).toBeFocused()
    await expect(page.getByLabel('Razorpay key ID', { exact: true })).toHaveValue('')
    await page.getByRole('tab', { name: 'Tax templates' }).click()
    await page.getByRole('button', { name: 'Add tax template' }).click()
    await scan(page)

    await go(page, width, 'Companies')
    await page.getByRole('link', { name: 'Old Mill' }).click()
    await page.getByRole('button', { name: 'Offboard' }).click()
    await dialog.getByLabel('Company name').fill('Old Mill')
    await dialog.getByLabel('Reason').fill('The company is closing.')
    await scan(page)
    await dialog.getByRole('button', { name: 'Start offboarding' }).click()
    await expect(page.getByRole('button', { name: 'Reactivate' })).toBeDisabled()
    await expect(page.getByRole('group', { name: 'Company actions' })).toBeFocused()
    await expect(page.getByRole('button', { name: /Log in as|Delete/ })).toHaveCount(0)
    await scan(page)

    await go(page, width, 'Offboarding')
    const requests = page.getByRole('table', { name: 'Offboarding requests' })
    await expect(requests).toContainText('Requested')
    api.runJobs()
    await page.getByRole('button', { name: 'Refresh' }).click()
    await expect(requests).toContainText('Export ready')
    await scan(page)
    const zip = page.waitForEvent('download')
    await page.getByRole('button', { name: 'Download export of Old Mill' }).click()
    expect((await zip).suggestedFilename()).toMatch(/^offboarding-[0-9a-f]+\.zip$/)
    await page.getByRole('button', { name: 'Cancel request of Old Mill' }).click()
    await scan(page)
    await alert.getByRole('button', { name: 'Cancel offboarding' }).click()
    await expect(requests).toContainText('Cancelled')

    await go(page, width, 'Activity log')
    const activity = page.getByRole('list', { name: 'Activity, newest first' })
    await expect(activity.getByRole('listitem').first()).toBeVisible()
    await scan(page)
    await choose(page, 'Company', 'Old Mill')
    await expect(activity).not.toContainText('Platform setting')
    await expect(activity).toContainText('Old Mill')
    await scan(page)
  })
}
