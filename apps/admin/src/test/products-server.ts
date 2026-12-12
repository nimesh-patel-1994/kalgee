// Serves the WB-1.4.1 operations to the unit tests through MSW, on the rules of `products-fixtures.ts`, next to the masters of `masters-server.ts`.
import { http, HttpResponse } from 'msw'
import type { components } from '@/api/schema'
import { page } from './access-fixtures'
import { units } from './company-setup-fixtures'
import { serveMasters } from './masters-server'
import { productDefaultsOf, productsServer, type ProductAnswer } from './products-fixtures'
import { server } from './server'

type Schemas = components['schemas']

const MODULES = ['products', 'categories', 'brands', 'suppliers', 'tax', 'units']
const ACTIONS: Schemas['Action'][] = ['view', 'create', 'edit', 'delete']
export const allGrants = (actions: Schemas['Action'][] = ACTIONS) => MODULES.map((module) => ({ module, actions }))

/** The company's tax default is the one the masters server holds, so the tax settings page and the product form agree. */
export function serveProducts({
  roleKind = 'company_admin',
  grants = allGrants(),
  overrides = {},
  start,
  configured = true,
}: {
  roleKind?: Schemas['MyPermissions']['roleKind']
  grants?: Schemas['ModulePermission'][]
  /** Changes to what `getProductDefaults` answers. */
  overrides?: Partial<Schemas['ProductDefaults']>
  start?: Schemas['Product'][]
  /** The company has saved a default tax of 12%. */
  configured?: boolean
} = {}) {
  const masters = serveMasters({ roleKind, grants })
  if (configured) masters.state.defaults = { ...masters.state.defaults, configured: true, cgstRate: 6, sgstRate: 6, igstRate: 12, version: 2 }
  const products = productsServer({ defaults: () => productDefaultsOf(masters.state.defaults, overrides), start })
  const calls: { call: string; query: URLSearchParams; body?: unknown; key: string | null }[] = []
  server.use(
    http.get('*/v1/units', () => HttpResponse.json(page(units()))),
    http.all(/\/v1\/(products|barcode-labels|files|company\/tax-defaults\/apply-to-products|reference\/compliance-profiles)(\/|\?|$)/, async ({ request }) => {
      const url = new URL(request.url)
      const path = url.pathname.split('/v1/')[1] ?? ''
      const json = request.headers.get('Content-Type')?.includes('application/json')
      const body = json ? await request.json() : undefined
      calls.push({ call: `${request.method} /v1/${path}`, query: url.searchParams, body, key: request.headers.get('Idempotency-Key') })
      const answer: ProductAnswer | undefined = products.handle(request.method, path, url.searchParams, body, {
        companyAdmin: roleKind === 'company_admin',
        can: (module, action) => grants.some((grant) => grant.module === module && grant.actions.includes(action)),
      })
      if (!answer) return new HttpResponse(null, { status: 404 })
      if (answer.bytes) return new HttpResponse(answer.bytes as BodyInit, {
          headers: { 'Content-Type': answer.type ?? 'image/png', ...(answer.fileName && { 'Content-Disposition': `attachment; filename=${answer.fileName}` }) },
        })
      if (answer.status === 204) return new HttpResponse(null, { status: 204 })
      return HttpResponse.json(answer.body as Record<string, unknown>, {
        status: answer.status,
        headers: { 'Content-Type': answer.status >= 400 ? 'application/problem+json' : 'application/json' },
      })
    }),
  )
  const writes = () => calls.filter((entry) => !entry.call.startsWith('GET '))
  return { masters, products: products.state, calls, writes }
}
