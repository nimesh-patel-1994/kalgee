// The WB-1.4.2 part of the mock API (stock on hand, ledger, FEFO preview, opening stock, adjustments, approvals): in memory, on
// the data and the server rules of `src/test/stock-fixtures.ts`, typed by the contract.
import type { Route } from '@playwright/test'
import { stockServer, type StockCaller } from '../src/test/stock-fixtures.ts'

export function stockMock() {
  const server = stockServer()

  /** True when the request was one of these operations. */
  async function handle(route: Route, caller: StockCaller) {
    const request = route.request()
    const url = new URL(request.url())
    const path = url.pathname.replace('/v1/', '')
    const json = request.headers()['content-type']?.includes('application/json')
    const answer = server.handle(request.method(), path, url.searchParams, json ? request.postDataJSON() : undefined, caller, request.headers()['idempotency-key'] ?? null)
    if (!answer) return false
    await route.fulfill({ status: answer.status, contentType: answer.status >= 400 ? 'application/problem+json' : 'application/json', body: JSON.stringify(answer.body) })
    return true
  }

  return { handle, state: server.state }
}
