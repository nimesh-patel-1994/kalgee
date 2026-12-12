// Serves the WB-1.4.3 operations (and the stock ones) to the unit tests through MSW, on the rules of `stock-masters-fixtures.ts`.
import { http, HttpResponse } from 'msw'
import type { components } from '@/api/schema'
import { page } from './access-fixtures'
import { units } from './company-setup-fixtures'
import { serveMasters } from './masters-server'
import { server } from './server'
import { stockMastersServer } from './stock-masters-fixtures'

type Schemas = components['schemas']

const ACTIONS: Schemas['Action'][] = ['view', 'create', 'edit', 'delete']
const MODULES = ['stock', 'suppliers', 'categories', 'units', 'products', 'raw_materials', 'packing_items', 'labels', 'alerts']
export const stockMasterGrants = (modules = MODULES, actions = ACTIONS) => modules.map((module) => ({ module, actions }))

export function serveStockMasters({
  roleKind = 'company_admin',
  grants = stockMasterGrants(),
}: { roleKind?: Schemas['MyPermissions']['roleKind']; grants?: Schemas['ModulePermission'][] } = {}) {
  serveMasters({ roleKind, grants })
  const mock = stockMastersServer()
  const calls: { call: string; query: URLSearchParams; body?: unknown; key: string | null }[] = []
  server.use(
    http.get('*/v1/units', () => HttpResponse.json(page(units()))),
    http.get('*/v1/products', () => HttpResponse.json(page([{ id: mock.state.labels[0].productId, name: mock.state.labels[0].productName }]))),
    http.post('*/v1/files', () => HttpResponse.json(mock.addFile('application/pdf', 'design.pdf').body as Record<string, unknown>, { status: 201 })),
    http.all(/\/v1\/(stock|approvals|alerts|raw-materials|packing-items|labels)(\/|\?|$)/, async ({ request }) => {
      const url = new URL(request.url)
      const path = url.pathname.split('/v1/')[1] ?? ''
      const body = request.headers.get('Content-Type')?.includes('application/json') ? await request.json() : undefined
      const key = request.headers.get('Idempotency-Key')
      calls.push({ call: `${request.method} /v1/${path}`, query: url.searchParams, body, key })
      const caller = {
        companyAdmin: roleKind === 'company_admin',
        can: (module: string, action: Schemas['Action']) => grants.some((grant) => grant.module === module && grant.actions.includes(action)),
        name: 'Asha Verma',
      }
      const answer = mock.handle(request.method, path, url.searchParams, body, caller, key)
      if (!answer) return new HttpResponse(null, { status: 404 })
      return HttpResponse.json(answer.body as Record<string, unknown>, {
        status: answer.status,
        headers: { 'Content-Type': answer.status >= 400 ? 'application/problem+json' : 'application/json' },
      })
    }),
  )
  const writes = () => calls.filter((entry) => !entry.call.startsWith('GET '))
  return { ...mock, calls, writes }
}
