import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { apiClient } from '@/api/client'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { supplierId } from '@/test/masters-fixtures'
import { setViewport } from '@/test/matchMedia'
import { BARCODES, orderId, photoId, receiptId } from '@/test/purchasing-fixtures'
import { servePurchasing } from '@/test/purchasing-server'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { stockItemId } from '@/test/stock-fixtures'

const MASALA = 'Masala Mix 200 g'
const RECEIVE = `/purchasing/orders/${orderId(1)}/receive`

/** An approved order: line 1 turmeric (a lot), line 2 Masala Mix (a batch). */
function serve(quantity = 40) {
  const api = servePurchasing()
  api.add(
    { supplierId: supplierId(1), lines: [{ stockItemId: stockItemId(10), quantity, rate: 220, igstRate: 5 }, { stockItemId: stockItemId(1), quantity: 100, rate: 60, igstRate: 12 }] },
    { status: 'approved' },
  )
  return api
}

const posts = (api: ReturnType<typeof serve>, call = 'POST /v1/goods-receipts') => api.calls.filter((c) => c.call === call)
const entry = (name: string) => within(screen.getByRole('group', { name }))
const quantityOf = (name: string) => entry(name).getByLabelText(/^Quantity/)
const press = (name: string) => userEvent.click(screen.getByRole('button', { name }))
const scan = async (code: string) => userEvent.type(await screen.findByLabelText('Scan or type code'), `${code}{Enter}`)
const image = (name: string, bytes = 10) => new File([new Uint8Array(bytes)], name, { type: 'image/png' })

beforeEach(() => {
  resetSession()
  setViewport(1280)
  let n = 0
  URL.createObjectURL = vi.fn(() => `blob:photo-${++n}`)
  URL.revokeObjectURL = vi.fn()
})
afterEach(() => vi.restoreAllMocks())

describe('UI-T-091: ReceiveForm', () => {
  it('UI-T-091: a scanned barcode focuses its line; an unknown code is said', async () => {
    const api = serve()
    renderApp(RECEIVE)
    await scan(BARCODES['MM-200'])
    expect(quantityOf(`Batch 1 of ${MASALA}`)).toHaveFocus()
    await scan('rm-tur')
    expect(quantityOf('Lot 1 of Turmeric powder')).toHaveFocus()
    await scan('0000')
    expect(screen.getByText('No line for this code.')).toBeInTheDocument()
    expect(posts(api)).toHaveLength(0)
  })

  it('UI-T-091: more than open, two entries summed and a batch without expiry are field errors before sending', async () => {
    const api = serve()
    renderApp(RECEIVE)
    await screen.findByLabelText('Scan or type code')
    await userEvent.type(quantityOf('Lot 1 of Turmeric powder'), '41')
    await press('Receive goods')
    expect(await screen.findByText('Only 40 kg are open on this line.')).toBeInTheDocument()
    await userEvent.clear(quantityOf('Lot 1 of Turmeric powder'))
    await userEvent.type(quantityOf('Lot 1 of Turmeric powder'), '30')
    await press('Add another lot for Turmeric powder')
    await userEvent.type(quantityOf('Lot 2 of Turmeric powder'), '11')
    await press('Receive goods')
    expect(await entry('Lot 2 of Turmeric powder').findByText('Only 40 kg are open on this line.')).toBeInTheDocument()
    await press('Remove lot 2 of Turmeric powder')
    await userEvent.type(quantityOf(`Batch 1 of ${MASALA}`), '5')
    await press('Receive goods')
    expect(await screen.findByText('Enter the expiry date.')).toBeInTheDocument()
    expect(posts(api)).toHaveLength(0)
  })

  it('UI-T-091: a busy stock keeps the key for the retry, then the receipt opens', async () => {
    const api = serve()
    const keys: (string | null)[] = []
    // The client repeats a busy request twice on its own, so three refusals reach the form; then the mock answers.
    server.use(
      http.post('*/v1/goods-receipts', ({ request }) => {
        keys.push(request.headers.get('Idempotency-Key'))
        return keys.length <= 3 ? problem(409, 'stock-busy', 'The stock is busy. Try again.') : undefined
      }),
    )
    renderApp(RECEIVE)
    await screen.findByLabelText('Scan or type code')
    await userEvent.type(quantityOf('Lot 1 of Turmeric powder'), '10')
    await press('Receive goods')
    expect(await screen.findByText(/The stock is busy/, undefined, { timeout: 10_000 })).toBeInTheDocument()
    await press('Receive goods')
    expect(await screen.findByRole('heading', { level: 1, name: 'GRN/2627/00001' })).toBeInTheDocument()
    expect(keys[0]).toBeTruthy()
    expect(new Set([...keys, posts(api)[0].key]).size).toBe(1)
    expect(posts(api)[0].body).toMatchObject({ purchaseOrderId: orderId(1), lines: [{ quantity: 10 }] })
  })

  it('UI-T-091: a refusal by the server is shown on the line with the open quantity', async () => {
    const api = serve()
    renderApp(RECEIVE)
    await screen.findByLabelText('Scan or type code')
    server.use(
      http.post('*/v1/goods-receipts', () => problem(422, 'receipt-exceeds-open-quantity', 'More than open', { purchaseOrderLineId: api.orders[0].lines[0].id, open: 4, requested: 10 })),
    )
    await userEvent.type(quantityOf('Lot 1 of Turmeric powder'), '10')
    await press('Receive goods')
    expect(await entry('Lot 1 of Turmeric powder').findByText('Only 4 kg are open on this line.')).toBeInTheDocument()
  })
})

describe('UI-T-091: ReceiveForm safeguards', () => {
  it('UI-T-091: nothing can be sent while a photo is uploading', async () => {
    const api = serve()
    // The upload is held in the client: a multipart request held by MSW fails in jsdom.
    let release = () => {}
    const held = new Promise<void>((resolve) => (release = resolve))
    const send = apiClient.POST as (path: string, init: unknown) => Promise<unknown>
    vi.spyOn(apiClient, 'POST').mockImplementation((async (path: string, init: unknown) => {
      if (path === '/v1/files') await held
      return send(path, init)
    }) as never)
    renderApp(RECEIVE)
    await screen.findByLabelText('Scan or type code')
    await userEvent.type(quantityOf('Lot 1 of Turmeric powder'), '10')
    await userEvent.upload(screen.getByLabelText('Add photos'), image('one.png'))
    expect(screen.getByRole('button', { name: 'Receive goods' })).toBeDisabled()
    release()
    await waitFor(() => expect(screen.getByRole('button', { name: 'Receive goods' })).toBeEnabled())
    await press('Receive goods')
    await screen.findByRole('heading', { level: 1, name: 'GRN/2627/00001' })
    expect(posts(api)[0].body).toMatchObject({ photoFileIds: [photoId(1)] })
  })

  it('UI-T-091: after a server failure the result is unknown and the unchanged retry is sent with the same key', async () => {
    const api = serve()
    const keys: (string | null)[] = []
    server.use(
      http.post('*/v1/goods-receipts', ({ request }) => {
        keys.push(request.headers.get('Idempotency-Key'))
        const order = api.orders[0]
        if (keys.length === 1) {
          // The receipt was saved, only the answer was lost.
          order.lines.forEach((line) => Object.assign(line, { receivedQty: line.quantity, openQty: 0 }))
          order.status = 'closed'
          return problem(500, 'unexpected', 'Failed')
        }
        const receipt = { id: receiptId(1), number: 'GRN/2627/00001', purchaseOrderId: order.id, purchaseOrderNumber: order.number, supplierName: order.supplierName, receivedOn: '2026-12-13', fullyBilled: false, photos: [], lines: [] }
        return HttpResponse.json(receipt, { status: 201 })
      }),
    )
    renderApp(RECEIVE)
    await screen.findByLabelText('Scan or type code')
    await userEvent.type(quantityOf('Lot 1 of Turmeric powder'), '40')
    await press('Receive goods')
    expect(await screen.findByText(/The result is unknown/)).toBeInTheDocument()
    expect(screen.queryByText(/Nothing was received/)).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'goods receipts of this order' })).toHaveAttribute('href', `/purchasing/orders/${orderId(1)}`)
    await waitFor(() => expect(screen.getByText(/open 0 kg/)).toBeInTheDocument())
    await press('Receive goods')
    expect(await screen.findByRole('heading', { level: 1, name: 'GRN/2627/00001' })).toBeInTheDocument()
    expect(keys).toHaveLength(2)
    expect(keys[1]).toBe(keys[0])
  })

  it('UI-T-091: an expiry date before the manufacture date is a field error', async () => {
    const api = serve()
    renderApp(RECEIVE)
    await screen.findByLabelText('Scan or type code')
    const batch = entry(`Batch 1 of ${MASALA}`)
    await userEvent.type(batch.getByLabelText(/^Quantity/), '5')
    await userEvent.type(batch.getByLabelText('Manufactured'), '2026-12-01')
    await userEvent.type(batch.getByLabelText(/^Expiry date/), '2026-11-30')
    await press('Receive goods')
    expect(await screen.findByText('The expiry date cannot be before the manufacture date.')).toBeInTheDocument()
    expect(posts(api)).toHaveLength(0)
  })
})

describe('UI-T-092: GRN view and photos', () => {
  async function receive(api: ReturnType<typeof serve>, photos: string[]) {
    renderApp(RECEIVE)
    await screen.findByLabelText('Scan or type code')
    await userEvent.type(quantityOf('Lot 1 of Turmeric powder'), '60')
    if (photos.length) {
      await userEvent.upload(
        screen.getByLabelText('Add photos'),
        photos.map((name) => image(name)),
      )
      await screen.findByRole('img', { name: `Goods at delivery ${photos.length}` })
    }
    expect(posts(api, 'POST /v1/files')).toHaveLength(photos.length)
    await press('Receive goods')
    await screen.findByRole('heading', { level: 1, name: 'GRN/2627/00001' })
  }

  it('UI-T-092: thumbnails are blob URLs, released on leaving; a 3 MB photo is refused without a request; too many is shown', async () => {
    const api = serve(100)
    await receive(api, ['one.png', 'two.png'])
    expect(api.receipts[0].photos.map((p) => p.id)).toEqual([photoId(1), photoId(2)])
    expect((await screen.findByRole('img', { name: 'Goods at delivery 2' })).getAttribute('src')).toMatch(/^blob:/)

    await userEvent.upload(screen.getByLabelText('Add photos'), image('big.png', 3 * 1024 * 1024))
    expect(await screen.findByText('big.png is larger than 2 MB.')).toBeInTheDocument()
    expect(posts(api, 'POST /v1/files')).toHaveLength(2)

    server.use(http.post('*/v1/goods-receipts/:id/photos', () => problem(422, 'too-many-photos', 'A goods receipt has at most 10 photos.')))
    await userEvent.upload(screen.getByLabelText('Add photos'), image('three.png'))
    expect(await screen.findByText('A goods receipt has at most 10 photos.')).toBeInTheDocument()

    await userEvent.click(within(screen.getByRole('navigation', { name: /breadcrumb/i })).getByRole('link', { name: 'Goods receipts' }))
    expect(await screen.findByRole('table', { name: 'Goods receipts' })).toBeInTheDocument()
    expect(screen.getByText('Not billed')).toBeInTheDocument()
    await waitFor(() => expect(URL.revokeObjectURL).toHaveBeenCalled())
  })

  it('UI-T-092: after 60 of 100 the order is partly received with 40 open (AC WB-2.1.2 #1)', async () => {
    const api = serve(100)
    await receive(api, [])
    await userEvent.click(screen.getByRole('link', { name: 'PO/2627/00001' }))
    await screen.findByRole('heading', { level: 1, name: 'PO/2627/00001' })
    await screen.findByText('Partly received')
    const row = (await screen.findByRole('rowheader', { name: 'Turmeric powder' })).closest('tr')!
    expect(
      within(row)
        .getAllByRole('cell')
        .slice(1, 4)
        .map((cell) => cell.textContent),
    ).toEqual(['60', '0', '40'])
    expect(await screen.findByRole('link', { name: 'GRN/2627/00001' })).toHaveAttribute('href', `/purchasing/receipts/${receiptId(1)}`)
    expect(screen.getByRole('link', { name: 'Receive goods' })).toBeInTheDocument()
  })
})
