import { cleanup, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { productId, products } from '@/test/products-fixtures'
import { allGrants, serveProducts } from '@/test/products-server'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const MASALA = 'Masala Mix 200 g'
const CLEANER = 'Floor cleaner 1 l'

async function choose(combobox: string, option: string) {
  await userEvent.click(screen.getByRole('combobox', { name: combobox }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}

async function setCount(dialog: HTMLElement, name: string, value: string) {
  const input = within(dialog).getByLabelText(`Labels for ${name}`)
  await userEvent.clear(input)
  if (value) await userEvent.type(input, value)
}

const print = (dialog: HTMLElement) => userEvent.click(within(dialog).getByRole('button', { name: 'Print' }))

/** From the list: selects the products and opens the dialog. */
async function openFor(...names: string[]) {
  renderApp('/products')
  const table = await screen.findByRole('table', { name: 'Products' })
  for (const name of names) await userEvent.click(within(table).getByRole('checkbox', { name: `Select ${name}` }))
  await userEvent.click(screen.getByRole('button', { name: 'Print labels' }))
  return screen.findByRole('dialog', { name: 'Print labels' })
}

let downloaded: string[]

beforeEach(() => {
  resetSession()
  setViewport(1280)
  URL.createObjectURL = vi.fn(() => 'blob:labels')
  URL.revokeObjectURL = vi.fn()
  vi.spyOn(window, 'open').mockReturnValue(null)
  downloaded = []
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
    if (this.download) downloaded.push(this.download)
  })
})

afterEach(() => vi.restoreAllMocks())

describe('UI-T-056: PrintLabelsDialog', () => {
  it('UI-T-056: asks for the PDF with the chosen count, layout, symbology and price, downloads it and opens a tab', async () => {
    const api = serveProducts()
    const dialog = await openFor(MASALA)
    const image = await within(dialog).findByRole('img', { name: `Code on the label of ${MASALA}` })
    expect(image).toHaveAttribute('src', 'blob:labels')
    await setCount(dialog, MASALA, '10')
    expect(dialog).toHaveTextContent('10 labels in all (at most 1,000).')
    await choose('Layout', 'Roll, 50 × 25 mm')
    await choose('Symbology', 'QR code')
    await waitFor(() => expect(api.calls.some((entry) => entry.call.endsWith('/barcode') && entry.query.get('symbology') === 'qr')).toBe(true))
    await choose('Price line', 'Selling price')
    await print(dialog)
    expect(await screen.findByText('10 labels downloaded.')).toBeInTheDocument()
    expect(api.products.printed).toEqual([{ items: [{ productId: productId(1), count: 10 }], layout: 'roll-50x25', symbology: 'qr', price: 'selling', showName: true }])
    expect(downloaded).toEqual(['labels-20261212.pdf'])
    expect(window.open).toHaveBeenCalledWith('blob:labels', '_blank', 'noopener')
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(screen.getByRole('button', { name: 'Print labels' })).toHaveFocus()
  })

  it('UI-T-056: several products keep their own counts; a count out of 1 to 500 and more than 1,000 in all are not sent', async () => {
    const api = serveProducts()
    const dialog = await openFor(MASALA, CLEANER, 'Festive hamper of assorted dry fruits and sweets in a large gift box')
    for (const value of ['0', '501', '1.5']) {
      await setCount(dialog, MASALA, value)
      await print(dialog)
      expect(await within(dialog).findByText('Enter a whole number from 1 to 500.')).toBeInTheDocument()
    }
    await setCount(dialog, MASALA, '500')
    await setCount(dialog, CLEANER, '500')
    await print(dialog)
    expect(await within(dialog).findByText('Print at most 1,000 labels at a time.')).toBeInTheDocument()
    expect(api.products.printed).toHaveLength(0)
    await setCount(dialog, CLEANER, '2')
    await print(dialog)
    await waitFor(() => expect(api.products.printed).toHaveLength(1))
    expect(api.products.printed[0]?.items.map((item) => item.count)).toEqual([500, 2, 1])
  }, 30_000)

  it('UI-T-056: a value that is not EAN-13 is said on its preview and on print, and the dialog stays', async () => {
    serveProducts()
    const dialog = await openFor(CLEANER)
    await choose('Symbology', 'EAN-13')
    expect(await within(dialog).findByText(/^EAN-13 needs a valid 13-digit barcode/)).toBeInTheDocument()
    await print(dialog)
    expect(await within(dialog).findByText(/^One of these products cannot be printed as EAN-13/)).toBeInTheDocument()
    expect(downloaded).toEqual([])
  })

  it('UI-T-056: a preview that fails can be retried; a refused print shows why; Escape closes', async () => {
    serveProducts()
    server.use(http.get('*/v1/products/:id/barcode', () => problem(500, 'internal-error', 'Server error'), { once: true }))
    server.use(http.post('*/v1/barcode-labels/pdf', () => problem(404, 'not-found', 'Not found')))
    const dialog = await openFor(MASALA)
    await userEvent.click(await within(dialog).findByRole('button', { name: `Retry the preview of ${MASALA}` }))
    expect(await within(dialog).findByRole('img')).toBeInTheDocument()
    await print(dialog)
    expect(await within(dialog).findByText(/A chosen product no longer exists/)).toBeInTheDocument()
    await userEvent.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })

  it('UI-T-056: at most 20 products can be selected, and the selection can be cleared', async () => {
    const many = Array.from({ length: 21 }, (_, n) => ({ ...products()[0]!, id: productId(n + 1), name: `Spice ${String(n + 1).padStart(2, '0')}`, sku: `S-${n}` }))
    serveProducts({ start: many })
    renderApp('/products')
    const table = await screen.findByRole('table', { name: 'Products' })
    const boxes = within(table).getAllByRole('checkbox')
    for (const box of boxes.slice(0, 20)) await userEvent.click(box)
    expect(screen.getByText('20 of up to 20 products selected for labels.')).toBeInTheDocument()
    expect(boxes[20]).toBeDisabled()
    await userEvent.click(screen.getByRole('button', { name: 'Clear selection' }))
    expect(boxes[20]).toBeEnabled()
    expect(screen.getByRole('button', { name: 'Print labels' })).toBeDisabled()
  }, 30_000)

  it('UI-T-056, UI-T-057: the product form prints for one product, also for a view-only user; a new product has no button', async () => {
    const api = serveProducts({ roleKind: 'staff', grants: allGrants(['view']) })
    renderApp(`/products/${productId(1)}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Print labels' }))
    const dialog = await screen.findByRole('dialog', { name: 'Print labels' })
    await print(dialog)
    await waitFor(() => expect(api.products.printed).toEqual([expect.objectContaining({ items: [{ productId: productId(1), count: 1 }], layout: 'a4-24', symbology: 'auto', price: 'mrp' })]))
    cleanup()
    resetSession()
    serveProducts()
    renderApp('/products/new')
    await screen.findByRole('button', { name: 'Create product' })
    expect(screen.queryByRole('button', { name: 'Print labels' })).not.toBeInTheDocument()
  })
})
