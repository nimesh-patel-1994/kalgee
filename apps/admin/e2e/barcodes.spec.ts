import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { mockApi } from './mock-api.ts'
import { noPageOverflow } from './overflow.ts'

// UI-055 (REQ-029): barcode labels from the product list and the product form, against the production build with the mocked
// API, with the accessibility scan (WCAG 2.2 A/AA) of the dialog in light and dark.

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function scan(page: Page, where: string) {
  // Toasts and dialogs fade in: scan the settled page.
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  const results = await new AxeBuilder({ page }).withTags(tags).analyze()
  expect(results.violations.map((v) => `${where}: ${v.id} (${v.impact}) ${v.nodes.map((n) => n.target).join(' ')}`)).toEqual([])
  expect(await noPageOverflow(page), `${where}: sideways scroll`).toBe(true)
}

test('@WB-1.4.3 print a barcode label', async ({ page }) => {
  const api = await mockApi(page, { signedIn: true })
  await page.goto('/products')
  const table = page.getByRole('table', { name: 'Products' })
  const print = page.getByRole('button', { name: 'Print labels' })
  await expect(print).toBeDisabled()
  await table.getByRole('checkbox', { name: 'Select Masala Mix 200 g' }).click()
  await print.click()
  const dialog = page.getByRole('dialog', { name: 'Print labels' })
  await expect(dialog.getByRole('img', { name: 'Code on the label of Masala Mix 200 g' })).toBeVisible()
  await dialog.getByLabel('Labels for Masala Mix 200 g').fill('10')
  const download = page.waitForEvent('download')
  await dialog.getByRole('button', { name: 'Print' }).click()
  expect((await download).suggestedFilename()).toMatch(/^labels-\d{8}\.pdf$/)
  await expect(page.getByText('10 labels downloaded.')).toBeVisible()
  await expect(dialog).toHaveCount(0)
  await expect(print).toBeFocused()
  expect(api.labelPrints).toHaveLength(1)
  expect(api.labelPrints[0]).toMatchObject({ layout: 'a4-24', symbology: 'auto', price: 'mrp', items: [{ count: 10 }] })

  // From the product form, on the 50 x 25 mm roll as QR codes.
  await table.getByRole('link', { name: 'Masala Mix 200 g', exact: true }).click()
  // The form first: until then the button on screen is still the one of the list.
  await expect(page.getByRole('heading', { level: 1, name: 'Masala Mix 200 g' })).toBeVisible()
  await print.click()
  await dialog.getByRole('combobox', { name: 'Layout' }).click()
  await page.getByRole('option', { name: 'Roll, 50 × 25 mm' }).click()
  await dialog.getByRole('combobox', { name: 'Symbology' }).click()
  await page.getByRole('option', { name: 'QR code' }).click()
  await dialog.getByRole('button', { name: 'Print' }).click()
  await expect(dialog).toHaveCount(0)
  expect(api.labelPrints[1]).toMatchObject({ layout: 'roll-50x25', symbology: 'qr', items: [{ count: 1 }] })
})

for (const theme of ['light', 'dark'] as const) {
  for (const width of [375, 1280]) {
    test.describe(`@WB-1.4.3 accessibility of the print labels dialog: ${theme} at ${width}px`, () => {
      test.use({ colorScheme: theme, viewport: { width, height: 800 } })

      test('selection, dialog, error state', async ({ page }) => {
        await mockApi(page, { signedIn: true })
        await page.goto('/products')
        await page.getByRole('checkbox', { name: 'Select Masala Mix 200 g' }).click()
        await page.getByRole('checkbox', { name: /^Select Festive hamper/ }).click()
        await scan(page, 'products with a selection')
        await page.getByRole('button', { name: 'Print labels' }).click()
        const dialog = page.getByRole('dialog', { name: 'Print labels' })
        await expect(dialog.getByRole('img')).toHaveCount(2)
        await scan(page, 'print labels dialog')
        await dialog.getByLabel('Labels for Masala Mix 200 g').fill('0')
        await dialog.getByRole('combobox', { name: 'Symbology' }).click()
        await page.getByRole('option', { name: 'EAN-13' }).click()
        await dialog.getByRole('button', { name: 'Print' }).click()
        await expect(dialog.getByText('Enter a whole number from 1 to 500.')).toBeVisible()
        await expect(dialog.getByText(/^EAN-13 needs a valid/)).toBeVisible()
        await scan(page, 'print labels dialog with errors')
        await page.keyboard.press('Escape')
        await expect(dialog).toHaveCount(0)
      })
    })
  }
}
