// Dummy server rules of the WB-2.1.1 purchasing operations (TS-025), on the items and alerts of `stock-masters-fixtures.ts`,
// typed by the contract. Used by the unit tests (MSW) and the browser journeys.
import type { components } from '../api/schema.ts'
import { suppliers } from './masters-fixtures.ts'
import type { StockAnswer, StockCaller } from './stock-fixtures.ts'
import type { stockMastersServer } from './stock-masters-fixtures.ts'

type Schemas = components['schemas']
type Order = Schemas['PurchaseOrder']

export const COMPANY_STATE = '24'
export const PO_APPROVAL_VALUE = 1000
export const orderId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f70${String(n).padStart(2, '0')}`

const refuse = (status: number, code: string, title: string, extra: Record<string, unknown> = {}): StockAnswer => ({
  status,
  body: { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-po-1', ...extra },
})
const forbidden = () => refuse(403, 'forbidden', 'You do not have access.')
const notFound = () => refuse(404, 'not-found', 'Not found')
const round2 = (value: number) => Math.round((value + Number.EPSILON) * 100) / 100

export function purchasingServer(stock: ReturnType<typeof stockMastersServer>) {
  const state = { orders: [] as Order[], replies: new Map<string, StockAnswer>() }

  function build(write: Schemas['PurchaseOrderWrite'], existing?: Order, over: Partial<Order> = {}): Order {
    const supplier = suppliers().find((s) => s.id === write.supplierId) ?? suppliers()[0]
    const inter = supplier.stateCode !== COMPANY_STATE
    const lines = write.lines.map((line, index): Schemas['PurchaseOrderLine'] => {
      const item = stock.state.items.find((i) => i.id === line.stockItemId)!
      const taxable = round2(line.quantity * line.rate)
      const tax = round2((taxable * line.igstRate) / 100)
      const cgst = inter ? 0 : round2(tax / 2)
      return {
        id: orderId(50 + index),
        stockItemId: item.id,
        itemType: item.itemType,
        itemName: item.name,
        itemCode: item.code ?? null,
        unitCode: item.unitCode,
        unitDecimals: item.unitDecimals,
        quantity: line.quantity,
        rate: line.rate,
        taxable,
        tax: {
          igstRate: inter ? line.igstRate : 0,
          cgstRate: inter ? 0 : line.igstRate / 2,
          sgstRate: inter ? 0 : line.igstRate / 2,
          cgstAmount: cgst,
          sgstAmount: inter ? 0 : round2(tax - cgst),
          igstAmount: inter ? tax : 0,
        },
        receivedQty: 0,
        billedQty: 0,
        openQty: line.quantity,
      }
    })
    const subtotal = round2(lines.reduce((sum, l) => sum + l.taxable, 0))
    const taxTotal = round2(lines.reduce((sum, l) => sum + l.tax.cgstAmount + l.tax.sgstAmount + l.tax.igstAmount, 0))
    const n = existing ? undefined : state.orders.length + 1
    return {
      id: existing?.id ?? orderId(n!),
      number: existing?.number ?? `PO/2627/${String(n).padStart(5, '0')}`,
      supplierId: supplier.id,
      supplierName: supplier.name,
      orderDate: write.orderDate ?? '2026-12-13',
      expectedDate: write.expectedDate ?? null,
      notes: write.notes ?? null,
      status: 'draft',
      approval: 'none',
      rejectionNote: null,
      requestedByName: null,
      sourceAlertId: existing?.sourceAlertId ?? null,
      supplyType: inter ? 'inter-state' : 'intra-state',
      subtotal,
      taxTotal,
      grandTotal: round2(subtotal + taxTotal),
      lines,
      version: (existing?.version ?? 0) + 1,
      ...over,
    }
  }

  /** Puts an order in the store, e.g. one of each status for the list. */
  function add(write: Schemas['PurchaseOrderWrite'], over: Partial<Order> = {}) {
    const order = build(write, undefined, over)
    state.orders.unshift(order)
    return order
  }

  function change(order: Order, over: Partial<Order>): StockAnswer {
    Object.assign(order, over, { version: order.version + 1 })
    return { status: 200, body: order }
  }

  function fromAlert(alertId: string, supplierId: string | null | undefined): StockAnswer {
    const draft = state.orders.find((o) => o.sourceAlertId === alertId && o.status === 'draft')
    if (draft) return { status: 200, body: draft }
    const alert = stock.state.alerts.find((a) => a.id === alertId)
    if (!alert) return notFound()
    if (alert.kind !== 'low-stock' || alert.status === 'resolved') return refuse(422, 'alert-not-open', 'The alert is not open.')
    const item = stock.state.items.find((i) => i.id === alert.stockItemId)!
    const last = item.holdings.find((h) => h.supplierId)
    const chosen = supplierId ?? (item.itemType === 'raw-material' ? last?.supplierId : null)
    if (!chosen) return refuse(422, 'supplier-required', 'Choose the supplier: the item has no default supplier.')
    const quantity = item.reorderQty || Math.max((item.minStockQty ?? 0) - item.onHandQty, 1)
    const rate = item.holdings[0]?.unitCost ?? 0
    return { status: 201, body: add({ supplierId: chosen, lines: [{ stockItemId: item.id, quantity, rate, igstRate: 5 }] }, { sourceAlertId: alertId }) }
  }

  function handle(method: string, path: string, query: URLSearchParams, body: unknown, caller: StockCaller, key: string | null): StockAnswer | undefined {
    const [area, id, action] = path.split('/')
    if (method === 'POST' && path === 'tax/place-of-supply') {
      const buyer = (body as Schemas['PlaceOfSupplyRequest']).buyerStateCode!
      const supplyType = buyer === COMPANY_STATE ? 'intra-state' : 'inter-state'
      return { status: 200, body: { sellerStateCode: COMPANY_STATE, buyerStateCode: buyer, placeOfSupply: buyer, supplyType, components: [] } }
    }
    const alertOrder = area === 'alerts' && action === 'purchase-order'
    if (area !== 'purchase-orders' && !alertOrder) return undefined
    const replayed = key ? state.replies.get(key) : undefined
    if (replayed) return replayed
    const answer = run()
    if (key && answer.status < 400) state.replies.set(key, structuredClone(answer))
    return answer

    function run(): StockAnswer {
      if (alertOrder) {
        return caller.can('purchase_orders', 'create') ? fromAlert(id, (body as Schemas['PurchaseOrderFromAlert'] | undefined)?.supplierId) : forbidden()
      }
      const needed = method === 'GET' ? 'view' : method === 'POST' && !id ? 'create' : 'edit'
      if (!caller.can('purchase_orders', needed)) return forbidden()
      if (!id) {
        if (method === 'POST') return { status: 201, body: add(body as Schemas['PurchaseOrderWrite']) }
        const q = query.get('q')?.toLowerCase()
        const found = state.orders.filter(
          (o) =>
            (!query.get('status') || o.status === query.get('status')) &&
            (!query.get('approval') || o.approval === query.get('approval')) &&
            (!query.get('supplierId') || o.supplierId === query.get('supplierId')) &&
            (!q || o.number.toLowerCase().includes(q)),
        )
        const page = Number(query.get('page') ?? 1)
        const pageSize = Number(query.get('pageSize') ?? 25)
        return { status: 200, body: { page, pageSize, totalCount: found.length, hasNextPage: page * pageSize < found.length, items: found.slice((page - 1) * pageSize, page * pageSize) } }
      }
      const order = state.orders.find((o) => o.id === id)
      if (!order) return notFound()
      if (method === 'GET') return { status: 200, body: order }
      const write = body as Schemas['PurchaseOrderUpdate'] & Schemas['ApprovalDecision']
      if ((action === 'approve' || action === 'reject') && !caller.companyAdmin) return forbidden()
      if ((action === 'approve' || action === 'reject') && order.approval !== 'pending') return refuse(409, 'approval-already-decided', 'Already decided.')
      if (write.version !== order.version) return refuse(409, 'conflict-version', 'Changed by someone else.')
      if (action === 'approve') return change(order, { status: 'approved', approval: 'none' })
      if (action === 'reject') return change(order, { approval: 'rejected', rejectionNote: write.note })
      if (action === 'cancel') {
        if (order.approval === 'pending' || !['draft', 'approved'].includes(order.status)) return refuse(422, 'po-not-cancellable', 'This order can no longer be cancelled.')
        return change(order, { status: 'cancelled', approval: 'none' })
      }
      if (order.status !== 'draft' || order.approval === 'pending') return refuse(422, 'po-not-editable', 'This order can no longer be changed.')
      if (action === 'submit') {
        if (caller.companyAdmin || order.grandTotal <= PO_APPROVAL_VALUE) return change(order, { status: 'approved', approval: 'none' })
        return { ...change(order, { approval: 'pending', rejectionNote: null, requestedByName: caller.name }), status: 202 }
      }
      Object.assign(order, build(write, order))
      return { status: 200, body: order }
    }
  }

  return { state, handle, add }
}
