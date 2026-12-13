// Serves the WB-2.1.1 operations to the unit tests through MSW, on top of the masters, stock and alerts of `stock-masters-server.ts`.
import { http, HttpResponse } from 'msw'
import type { components } from '@/api/schema'
import { purchasingServer } from './purchasing-fixtures'
import { server } from './server'
import { stockMasterGrants, serveStockMasters } from './stock-masters-server'

type Schemas = components['schemas']

const ACTIONS: Schemas['Action'][] = ['view', 'create', 'edit', 'delete']
export const purchasingGrants = (orders: Schemas['Action'][] = ACTIONS) => [
  ...stockMasterGrants(['stock', 'suppliers', 'products', 'alerts', 'tax']),
  { module: 'purchase_orders', actions: orders },
]

/** The product every finished good of the tests reads: 12 % GST. */
export const PRODUCT_RATE = 12

export function servePurchasing({
  roleKind = 'company_admin',
  grants = purchasingGrants(),
}: { roleKind?: Schemas['MyPermissions']['roleKind']; grants?: Schemas['ModulePermission'][] } = {}) {
  const base = serveStockMasters({ roleKind, grants })
  const purchasing = purchasingServer(base)
  const calls: { call: string; query: URLSearchParams; body?: unknown; key: string | null }[] = []
  const caller = {
    companyAdmin: roleKind === 'company_admin',
    can: (module: string, action: Schemas['Action']) => grants.some((grant) => grant.module === module && grant.actions.includes(action)),
    name: 'Asha Verma',
  }
  server.use(
    http.get('*/v1/products/:productId', ({ params }) => HttpResponse.json({ id: params.productId, taxType: 'taxable', rates: { cgstRate: 6, sgstRate: 6, igstRate: PRODUCT_RATE } })),
    http.all(/\/v1\/(purchase-orders|tax\/place-of-supply|alerts\/[^/]+\/purchase-order)(\/|\?|$)/, async ({ request }) => {
      const url = new URL(request.url)
      const path = url.pathname.split('/v1/')[1] ?? ''
      const text = await request.text()
      const body: unknown = text ? JSON.parse(text) : undefined
      const key = request.headers.get('Idempotency-Key')
      calls.push({ call: `${request.method} /v1/${path}`, query: url.searchParams, body, key })
      const answer = purchasing.handle(request.method, path, url.searchParams, body, caller, key)
      if (!answer) return new HttpResponse(null, { status: 404 })
      return HttpResponse.json(answer.body as Record<string, unknown>, {
        status: answer.status,
        headers: { 'Content-Type': answer.status >= 400 ? 'application/problem+json' : 'application/json' },
      })
    }),
  )
  return { stock: base.state, runAlertJob: base.runAlertJob, orders: purchasing.state.orders, add: purchasing.add, calls }
}
