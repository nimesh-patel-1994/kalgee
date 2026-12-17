import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { MASALA_BARCODE } from '../src/test/sales-fixtures.ts'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-078 (WB-2.2.2): print, download and share an invoice, and the invoice settings, against the production build with
// the mocked API, with the accessibility scan in light and dark, on a phone and a desktop.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function scan(page: Page, where: string) {
  // Toasts and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect.soft(results.violations.map((v) => `${where}: ${v.id} (${v.impact}) ${v.nodes.map((n) => n.target).join(' ')}`)).toEqual([])
  expect.soft(await noPageOverflow(page), `${where}: sideways scroll`).toBe(true)
}

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(`@WB-2.2.2 ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 }, reducedMotion: 'reduce', permissions: ['clipboard-read', 'clipboard-write'] })

      test('print, download and share an invoice', async ({ page }) => {
        test.setTimeout(120_000)
        await mockApi(page, { signedIn: true })

        await page.goto('/sales/invoices/new')
        await page.getByLabel('Scan or search product').fill(MASALA_BARCODE)
        await page.getByLabel('Scan or search product').press('Enter')
        await expect(page.getByLabel('Quantity (pcs)')).toHaveValue('1')
        await page.getByRole('button', { name: 'Save invoice' }).click()
        await expect(page.getByRole('heading', { level: 1, name: 'INV/2627/00001' })).toBeVisible()

        const menu = async (item: string) => {
          await page.getByRole('button', { name: 'Print / PDF' }).click()
          await page.getByRole('menuitem', { name: item }).click()
        }
        for (const item of ['Download A4', 'Download thermal (80 mm)']) {
          const download = page.waitForEvent('download')
          await menu(item)
          expect((await download).suggestedFilename()).toBe('INV-2627-00001.pdf')
        }
        const tab = page.waitForEvent('popup')
        await menu('Print')
        await (await tab).close()

        await page.getByRole('button', { name: 'Share' }).click()
        const dialog = page.getByRole('dialog', { name: 'Share invoice INV/2627/00001' })
        await expect(dialog.getByText('No links yet.')).toBeVisible()
        await scan(page, 'share, link')
        await dialog.getByRole('button', { name: 'Create link' }).click()
        const url = await dialog.getByLabel('Share link').inputValue()
        await dialog.getByRole('button', { name: 'Copy link' }).click()
        await expect.poll(() => page.evaluate(() => navigator.clipboard.readText())).toBe(url)
        await expect(dialog.getByRole('listitem')).toHaveCount(1)
        await scan(page, 'share, link made')

        await dialog.getByRole('tab', { name: 'WhatsApp' }).click()
        await dialog.getByLabel('Mobile number').fill('9822200002')
        await dialog.getByRole('button', { name: 'Prepare message' }).click()
        await expect(dialog.getByRole('button', { name: 'Open WhatsApp' })).toBeVisible()
        await scan(page, 'share, WhatsApp')

        await dialog.getByRole('tab', { name: 'SMS' }).click()
        await dialog.getByRole('button', { name: 'Prepare message' }).click()
        await expect(dialog.getByText('Open this on a phone or copy the message.')).toBeVisible()
        await scan(page, 'share, SMS')

        await dialog.getByRole('tab', { name: 'Email' }).click()
        await dialog.getByLabel('To').fill('buyer@example.test')
        await dialog.getByRole('button', { name: 'Send email' }).click()
        await expect(dialog.getByText('Email sent.')).toBeVisible()
        await scan(page, 'share, email')

        await dialog.getByRole('button', { name: /^Revoke the Link link/ }).click()
        await page.getByRole('alertdialog').getByRole('button', { name: 'Revoke link' }).click()
        await expect(dialog.getByText('Revoked', { exact: true })).toBeVisible()
        await page.keyboard.press('Escape')
        await expect(dialog).toHaveCount(0)
        await expect(page.getByRole('button', { name: 'Share' })).toBeFocused()

        await page.goto('/settings/company?tab=invoices')
        await page.getByLabel('UPI ID for payment QR').fill('sunrise@examplebank')
        await page.getByLabel('Invoice terms').fill('Goods once sold are not taken back.')
        await scan(page, 'invoice settings')
        await page.getByRole('button', { name: 'Save invoice settings' }).click()
        await expect(page.getByText('Invoice settings saved.')).toBeVisible()
      })
    })
  }
}
