// The WB-1.3.2 part of the mock API (categories, brands, suppliers, tax): in memory, on the data and the server rules
// of `src/test/masters-fixtures.ts`, typed by the contract. `reference/gst-states` is answered by the companies mock.
import type { Route } from '@playwright/test'
import { mastersServer, type Caller } from '../src/test/masters-fixtures.ts'

export function mastersMock() {
  const server = mastersServer()

  /** True when the request was one of these operations. */
  async function handle(route: Route, caller: Caller) {
    const request = route.request()
    const url = new URL(request.url())
    const method = request.method()
    const body: unknown = method === 'POST' || method === 'PUT' ? request.postDataJSON() : undefined
    const answer = server.handle(method, url.pathname.replace('/v1/', ''), url.searchParams, body, caller)
    if (!answer) return false
    await route.fulfill({
      status: answer.status,
      ...(answer.body !== undefined && { contentType: answer.status >= 400 ? 'application/problem+json' : 'application/json', body: JSON.stringify(answer.body) }),
    })
    return true
  }

  return { handle, state: server.state }
}
