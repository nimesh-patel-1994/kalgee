// Serves the WB-2.1.1 to WB-2.1.4 operations to the unit tests through MSW, on top of the masters, stock and alerts of `stock-masters-server.ts`.
import { http, HttpResponse } from 'msw'
import type { components } from '@/api/schema'
import { photoId, purchasingServer } from './purchasing-fixtures'
import { server } from './server'
import { stockMasterGrants, serveStockMasters } from './stock-masters-server'

type Schemas = components['schemas']

const ACTIONS: Schemas['Action'][] = ['view', 'create', 'edit', 'delete']
export const purchasingGrants = (orders: Schemas['Action'][] = ACTIONS) => [
  ...stockMasterGrants(['stock', 'suppliers', 'products', 'alerts', 'tax']),
  { module: 'purchase_orders', actions: orders },
  { module: 'goods_receipts', actions: ACTIONS },
  { module: 'purchase_bills', actions: ACTIONS },
  { module: 'purchase_returns', actions: ACTIONS },
  { module: 'supplier_payments', actions: ACTIONS },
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
  let uploads = 0
  server.use(
    // The body of an upload is not read: only that one was sent, with its key.
    http.post('*/v1/files', ({ request }) => {
      calls.push({ call: 'POST /v1/files', query: new URL(request.url).searchParams, key: request.headers.get('Idempotency-Key') })
      return HttpResponse.json({ id: photoId(++uploads), purpose: 'delivery-photo', contentType: 'image/png', sizeBytes: 2048 }, { status: 201 })
    }),
    // The printable bill: a few bytes under the number of the bill.
    http.get('*/v1/purchase-bills/:id/pdf', () => new HttpResponse(new Uint8Array([37, 80, 68, 70]), { headers: { 'Content-Type': 'application/pdf' } })),
    http.get('*/v1/files/:fileId', () => new HttpResponse(new Uint8Array([137, 80, 78, 71]), { headers: { 'Content-Type': 'image/png' } })),
    http.get('*/v1/products/:productId', ({ params }) => HttpResponse.json({ id: params.productId, taxType: 'taxable', rates: { cgstRate: 6, sgstRate: 6, igstRate: PRODUCT_RATE } })),
    http.all(/\/v1\/(purchase-orders|goods-receipts|purchase-bills|debit-notes|supplier-payments|payables|suppliers\/[^/]+\/ledger|tax\/place-of-supply|alerts\/[^/]+\/purchase-order)(\/|\?|$)/, async ({ request }) => {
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
  /** A write made directly in the mock, to set a test up. */
  const seed = <T>(path: string, body: unknown) => purchasing.handle('POST', path, new URLSearchParams(), body, caller, null)!.body as T
  const receive = (body: Schemas['GoodsReceiptCreate']) => seed<Schemas['GoodsReceipt']>('goods-receipts', body)
  const bill = (body: Schemas['PurchaseBillCreate']) => seed<Schemas['PurchaseBill']>('purchase-bills', body)
  const payment = (body: Schemas['SupplierPaymentCreate']) => seed<Schemas['SupplierPayment']>('supplier-payments', body)
  const debitNote = (body: Schemas['DebitNoteCreate']) => seed<Schemas['DebitNote']>('debit-notes', body)
  return { stock: base.state, runAlertJob: base.runAlertJob, orders: purchasing.state.orders, receipts: purchasing.state.receipts, bills: purchasing.state.bills, notes: purchasing.payables.notes, payments: purchasing.payables.payments, add: purchasing.add, receive, bill, payment, debitNote, calls }
}
