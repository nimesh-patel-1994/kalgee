// Serves the WB-2.2.1 to WB-2.2.4 operations to the unit tests through MSW and records what was asked.
import { http, HttpResponse } from 'msw'
import type { components } from '@/api/schema'
import { salesMock, salesStates } from './sales-fixtures'
import { server } from './server'

type Schemas = components['schemas']

export const salesGrants = (invoices: Schemas['Action'][] = ['view', 'create', 'edit'], customers: Schemas['Action'][] = ['view', 'create', 'edit'], receipts: Schemas['Action'][] = ['view', 'create'], returns: Schemas['Action'][] = ['view', 'create'], challanActions: Schemas['Action'][] = ['view', 'create', 'edit']): Schemas['ModulePermission'][] => [
  { module: 'sales_invoices', actions: invoices },
  { module: 'customers', actions: customers },
  { module: 'customer_receipts', actions: receipts },
  { module: 'sales_returns', actions: returns },
  { module: 'delivery_challans', actions: challanActions },
]

export function serveSales({ grants = salesGrants() }: { grants?: Schemas['ModulePermission'][] } = {}) {
  const mock = salesMock()
  const calls: { call: string; query: URLSearchParams; body?: unknown; key: string | null }[] = []
  server.use(
    http.get('*/v1/me/permissions', () => HttpResponse.json({ roleKind: 'staff', impersonating: false, permissions: grants, enabledModules: grants.map((g) => g.module) } satisfies Schemas['MyPermissions'])),
    http.get('*/v1/reference/gst-states', () =>
      HttpResponse.json({ page: 1, pageSize: 100, totalCount: 2, hasNextPage: false, items: Object.entries(salesStates).map(([code, name]) => ({ code, name })) } satisfies Schemas['PageGstState']),
    ),
    http.all(/\/v1\/(customers|sales|sales-invoices|customer-receipts|receivables|credit-notes|delivery-challans)(\/|\?|$)/, async ({ request }) => {
      const url = new URL(request.url)
      const path = url.pathname.split('/v1/')[1] ?? ''
      const text = await request.text()
      const body: unknown = text ? JSON.parse(text) : undefined
      const key = request.headers.get('Idempotency-Key')
      calls.push({ call: `${request.method} /v1/${path}`, query: url.searchParams, body, key })
      const answer = mock.handle(request.method, path, url.searchParams, body, key)
      if (!answer) return new HttpResponse(null, { status: 404 })
      if (answer.status === 204) return new HttpResponse(null, { status: 204 })
      if (answer.contentType) return new HttpResponse(answer.body as string, { headers: { 'Content-Type': answer.contentType } })
      return HttpResponse.json(answer.body as Record<string, unknown>, {
        status: answer.status,
        headers: { 'Content-Type': answer.status >= 400 ? 'application/problem+json' : 'application/json' },
      })
    }),
  )
  /** A write made directly in the mock, to set a test up. */
  // The stored invoice itself, so that a test may change it (a status, a date); a read adds what the receipts made of it.
  const seed = (body: Schemas['SalesInvoiceCreate']) => {
    const saved = mock.handle('POST', 'sales-invoices', new URLSearchParams(), body, null)!.body as Schemas['SalesInvoice']
    return mock.invoices.find((invoice) => invoice.id === saved.id)!
  }
  const receipt = (body: Schemas['CustomerReceiptCreate']) => mock.handle('POST', 'customer-receipts', new URLSearchParams(), body, null)!.body as Schemas['CustomerReceipt']
  const posts = (call = 'POST /v1/sales-invoices') => calls.filter((c) => c.call === call)
  return { ...mock, calls, seed, receipt, posts }
}
