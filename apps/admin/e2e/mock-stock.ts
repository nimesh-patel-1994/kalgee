// The stock part of the mock API (WB-1.4.2 stock, ledger and approvals; WB-1.4.3 masters, stock-in, wastage, alerts, expiry and
// valuation): in memory, on the data and the server rules of `src/test/stock-masters-fixtures.ts`, typed by the contract.
import type { Route } from '@playwright/test'
import { purchasingServer } from '../src/test/purchasing-fixtures.ts'
import type { StockCaller } from '../src/test/stock-fixtures.ts'
import { stockMastersServer } from '../src/test/stock-masters-fixtures.ts'

const PIXEL_PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64')

export function stockMock() {
  const server = stockMastersServer()
  const purchasing = purchasingServer(server)
  /** Delivery photos uploaded so far (J-9): the upload is multipart, which the servers do not read. */
  const photos: string[] = []

  /** True when the request was one of these operations. */
  async function handle(route: Route, caller: StockCaller) {
    const request = route.request()
    const url = new URL(request.url())
    const path = url.pathname.replace('/v1/', '')
    const json = request.headers()['content-type']?.includes('application/json')
    // The products mock leaves every upload that is not a product image to the others.
    const design = request.method() === 'POST' && path === 'files' && /label-design|purchase-bill/.test(request.postData() ?? '')
    // The printable bill: a few bytes, not JSON.
    if (request.method() === 'GET' && /^purchase-bills\/[^/]+\/pdf$/.test(path)) {
      await route.fulfill({ status: 200, contentType: 'application/pdf', body: Buffer.from('%PDF-1.4 dummy') })
      return true
    }
    // A delivery photo: stored by id and given back as a pixel.
    if (request.method() === 'POST' && path === 'files' && request.postData()?.includes('delivery-photo')) {
      const id = `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f7a${String(photos.length + 1).padStart(2, '0')}`
      photos.push(id)
      await route.fulfill({ status: 201, contentType: 'application/json', body: JSON.stringify({ id, purpose: 'delivery-photo', contentType: 'image/png', sizeBytes: 2048 }) })
      return true
    }
    if (request.method() === 'GET' && path.startsWith('files/') && photos.includes(path.split('/')[1] ?? '')) {
      await route.fulfill({ status: 200, contentType: 'image/png', body: PIXEL_PNG })
      return true
    }
    const body = json ? request.postDataJSON() : undefined
    const key = request.headers()['idempotency-key'] ?? null
    const answer = design ? server.addFile('application/pdf', 'design.pdf') : purchasing.handle(request.method(), path, url.searchParams, body, caller, key) ?? server.handle(request.method(), path, url.searchParams, body, caller, key)
    if (!answer) return false
    await route.fulfill({ status: answer.status, contentType: answer.status >= 400 ? 'application/problem+json' : 'application/json', body: JSON.stringify(answer.body) })
    return true
  }

  return { handle, state: server.state, runAlertJob: server.runAlertJob }
}
