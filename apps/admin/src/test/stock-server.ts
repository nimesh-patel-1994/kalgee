// Serves the WB-1.4.2 operations to the unit tests through MSW, on the rules of `stock-fixtures.ts`, next to the masters of
// `masters-server.ts` (suppliers for the lot lines).
import { http, HttpResponse } from 'msw'
import type { components } from '@/api/schema'
import { serveMasters } from './masters-server'
import { server } from './server'
import { stockServer, type StockAnswer } from './stock-fixtures'

type Schemas = components['schemas']

const ACTIONS: Schemas['Action'][] = ['view', 'create', 'edit', 'delete']
export const stockGrants = (actions: Schemas['Action'][] = ACTIONS) => ['stock', 'suppliers', 'products'].map((module) => ({ module, actions }))

export interface StockCall {
  call: string
  query: URLSearchParams
  body?: unknown
  key: string | null
}

export function serveStock({
  roleKind = 'company_admin',
  grants = stockGrants(),
  impersonating = false,
  name = 'Asha Verma',
}: {
  roleKind?: Schemas['MyPermissions']['roleKind']
  grants?: Schemas['ModulePermission'][]
  impersonating?: boolean
  name?: string
} = {}) {
  const masters = serveMasters({ roleKind, grants, impersonating })
  const stock = stockServer()
  const calls: StockCall[] = []
  server.use(
    http.all(/\/v1\/(stock|approvals)(\/|\?|$)/, async ({ request }) => {
      const url = new URL(request.url)
      const path = url.pathname.split('/v1/')[1] ?? ''
      const body = request.headers.get('Content-Type')?.includes('application/json') ? await request.json() : undefined
      const key = request.headers.get('Idempotency-Key')
      calls.push({ call: `${request.method} /v1/${path}`, query: url.searchParams, body, key })
      const answer: StockAnswer | undefined = stock.handle(request.method, path, url.searchParams, body, {
        companyAdmin: roleKind === 'company_admin' || impersonating,
        can: (module, action) => grants.some((grant) => grant.module === module && grant.actions.includes(action)),
        name,
      }, key)
      if (!answer) return new HttpResponse(null, { status: 404 })
      return HttpResponse.json(answer.body as Record<string, unknown>, {
        status: answer.status,
        headers: { 'Content-Type': answer.status >= 400 ? 'application/problem+json' : 'application/json' },
      })
    }),
  )
  const writes = () => calls.filter((entry) => !entry.call.startsWith('GET '))
  return { stock: stock.state, masters: masters.state, calls, writes, /** Runs a request on the server directly, e.g. a staff member's adjustment. */ handle: stock.handle }
}
