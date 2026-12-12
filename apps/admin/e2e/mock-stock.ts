// The stock part of the mock API (WB-1.4.2 stock, ledger and approvals; WB-1.4.3 masters, stock-in, wastage, alerts, expiry and
// valuation): in memory, on the data and the server rules of `src/test/stock-masters-fixtures.ts`, typed by the contract.
import type { Route } from '@playwright/test'
import type { StockCaller } from '../src/test/stock-fixtures.ts'
import { stockMastersServer } from '../src/test/stock-masters-fixtures.ts'

export function stockMock() {
  const server = stockMastersServer()

  /** True when the request was one of these operations. */
  async function handle(route: Route, caller: StockCaller) {
    const request = route.request()
    const url = new URL(request.url())
    const path = url.pathname.replace('/v1/', '')
    const json = request.headers()['content-type']?.includes('application/json')
    // The products mock leaves every upload that is not a product image to the others.
    const design = request.method() === 'POST' && path === 'files' && request.postData()?.includes('label-design')
    const answer = design ? server.addFile('application/pdf', 'design.pdf') : server.handle(request.method(), path, url.searchParams, json ? request.postDataJSON() : undefined, caller, request.headers()['idempotency-key'] ?? null)
    if (!answer) return false
    await route.fulfill({ status: answer.status, contentType: answer.status >= 400 ? 'application/problem+json' : 'application/json', body: JSON.stringify(answer.body) })
    return true
  }

  return { handle, state: server.state, runAlertJob: server.runAlertJob }
}
