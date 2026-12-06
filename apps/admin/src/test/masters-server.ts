// Serves the WB-1.3.2 operations to the unit tests through MSW, on the rules of `masters-fixtures.ts`.
import { http, HttpResponse } from 'msw'
import type { components } from '@/api/schema'
import { gstStates } from './company-fixtures'
import { me } from './handlers'
import { mastersServer } from './masters-fixtures'
import { server } from './server'

type Schemas = components['schemas']

const MODULES = ['categories', 'brands', 'suppliers', 'tax']
const ACTIONS: Schemas['Action'][] = ['view', 'create', 'edit', 'delete']

export function serveMasters({
  roleKind = 'company_admin',
  grants = MODULES.map((module) => ({ module, actions: ACTIONS })),
  impersonating = false,
}: { roleKind?: Schemas['MyPermissions']['roleKind']; grants?: Schemas['ModulePermission'][]; impersonating?: boolean } = {}) {
  const masters = mastersServer()
  const calls: { call: string; query: URLSearchParams; body?: unknown; key: string | null }[] = []
  const mine: Schemas['MyPermissions'] = { roleKind, impersonating, permissions: grants, enabledModules: MODULES }
  server.use(
    http.get('*/v1/me', () => HttpResponse.json({ ...me, roleKind })),
    http.get('*/v1/me/permissions', () => HttpResponse.json(mine)),
    http.get('*/v1/reference/gst-states', () => HttpResponse.json(gstStates)),
    http.all(/\/v1\/(categories|brands|suppliers|tax|company\/tax-defaults|reference\/compliance-profiles)(\/|\?|$)/, async ({ request }) => {
      const url = new URL(request.url)
      const path = url.pathname.split('/v1/')[1] ?? ''
      const body = request.method === 'POST' || request.method === 'PUT' ? await request.json() : undefined
      if (request.method !== 'GET') calls.push({ call: `${request.method} /v1/${path}`, query: url.searchParams, body, key: request.headers.get('Idempotency-Key') })
      else calls.push({ call: `GET /v1/${path}`, query: url.searchParams, key: null })
      const answer = masters.handle(request.method, path, url.searchParams, body, {
        companyAdmin: roleKind === 'company_admin' && !impersonating,
        can: (module, action) => grants.some((grant) => grant.module === module && grant.actions.includes(action)),
      })
      if (!answer) return new HttpResponse(null, { status: 404 })
      if (answer.status === 204) return new HttpResponse(null, { status: 204 })
      return HttpResponse.json(answer.body as Record<string, unknown>, {
        status: answer.status,
        headers: { 'Content-Type': answer.status >= 400 ? 'application/problem+json' : 'application/json' },
      })
    }),
  )
  const writes = () => calls.filter((entry) => !entry.call.startsWith('GET '))
  return { state: masters.state, calls, writes }
}
