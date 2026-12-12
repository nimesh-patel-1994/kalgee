// The WB-1.4.1 part of the mock API (products, product images, apply to selected, compliance profiles): in memory, on the data and
// the server rules of `src/test/products-fixtures.ts`, typed by the contract. The company's default tax is the one of the masters mock.
import type { Route } from '@playwright/test'
import type { components } from '../src/api/schema.ts'
import { productDefaultsOf, productsServer, type ProductCaller } from '../src/test/products-fixtures.ts'

export function productsMock(taxDefaults: () => components['schemas']['CompanyTaxDefaults']) {
  const server = productsServer({ defaults: () => productDefaultsOf(taxDefaults()) })

  /** True when the request was one of these operations. */
  async function handle(route: Route, caller: ProductCaller) {
    const request = route.request()
    const url = new URL(request.url())
    const method = request.method()
    const path = url.pathname.replace('/v1/', '')
    const upload = method === 'POST' && path === 'files'
    // No other upload is mocked, so a file that is not a product image is left to the other mocks.
    if (upload && !request.postData()?.includes('product-image')) return false
    const json = request.headers()['content-type']?.includes('application/json')
    const answer = server.handle(method, path, url.searchParams, json ? request.postDataJSON() : undefined, caller)
    if (!answer) return false
    if (answer.bytes) {
      const headers: Record<string, string> = answer.fileName ? { 'Content-Disposition': `attachment; filename=${answer.fileName}` } : {}
      await route.fulfill({ status: 200, contentType: answer.type ?? 'image/png', headers, body: Buffer.from(answer.bytes) })
    } else {
      await route.fulfill({
        status: answer.status,
        ...(answer.body !== undefined && { contentType: answer.status >= 400 ? 'application/problem+json' : 'application/json', body: JSON.stringify(answer.body) }),
      })
    }
    return true
  }

  return { handle, state: server.state }
}
