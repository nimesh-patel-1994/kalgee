// Dummy server rules of the WB-2.1.1 to WB-2.1.3 purchasing operations (TS-025 to TS-027), on the items and alerts of `stock-masters-fixtures.ts`,
// typed by the contract. Used by the unit tests (MSW) and the browser journeys.
import type { components } from '../api/schema.ts'
import { suppliers } from './masters-fixtures.ts'
import { payablesServer } from './payables-fixtures.ts'
import type { StockAnswer, StockCaller } from './stock-fixtures.ts'
import type { stockMastersServer } from './stock-masters-fixtures.ts'

type Schemas = components['schemas']
type Order = Schemas['PurchaseOrder']

export const COMPANY_STATE = '24'
export const PO_APPROVAL_VALUE = 1000
export const orderId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f70${String(n).padStart(2, '0')}`

export const receiptId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f71${String(n).padStart(2, '0')}`
export const billId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f73${String(n).padStart(2, '0')}`
export const photoId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f72${String(n).padStart(2, '0')}`
/** Dummy barcodes of the finished goods. */
export const BARCODES: Record<string, string> = { 'MM-200': '8900000000017', 'FH-LARGE': '8900000000024' }
type Receipt = Schemas['GoodsReceipt']
const photo = (id: string): Schemas['FileRef'] => ({ id, purpose: 'delivery-photo', contentType: 'image/png', sizeBytes: 2048 })
const round3 = (value: number) => Math.round(value * 1000) / 1000

const refuse = (status: number, code: string, title: string, extra: Record<string, unknown> = {}): StockAnswer => ({
  status,
  body: { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-po-1', ...extra },
})
const forbidden = () => refuse(403, 'forbidden', 'You do not have access.')
const notFound = () => refuse(404, 'not-found', 'Not found')
const round2 = (value: number) => Math.round((value + Number.EPSILON) * 100) / 100

export function purchasingServer(stock: ReturnType<typeof stockMastersServer>) {
  const state = { orders: [] as Order[], receipts: [] as Receipt[], bills: [] as Schemas['PurchaseBill'][], replies: new Map<string, StockAnswer>() }
  // WB-2.1.4: debit notes, payments, ledger and ageing work on the same bills.
  const payables = payablesServer(state.bills)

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
        barcode: BARCODES[item.code ?? ''] ?? null,
        holdingKind: item.holdingKind,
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

  function receive(write: Schemas['GoodsReceiptCreate']): StockAnswer {
    const order = state.orders.find((o) => o.id === write.purchaseOrderId)
    if (!order) return notFound()
    if (order.status !== 'approved' && order.status !== 'partly-received') return refuse(422, 'po-not-receivable', 'This order cannot be received.')
    for (const line of order.lines) {
      const requested = round3(write.lines.filter((l) => l.purchaseOrderLineId === line.id).reduce((sum, l) => sum + l.quantity, 0))
      if (requested > line.openQty) return refuse(422, 'receipt-exceeds-open-quantity', 'More than the open quantity.', { purchaseOrderLineId: line.id, open: line.openQty, requested })
    }
    const n = state.receipts.length + 1
    const lines = write.lines.map((entry, index): Schemas['GoodsReceiptLine'] => {
      const line = order.lines.find((l) => l.id === entry.purchaseOrderLineId)!
      line.receivedQty = round3(line.receivedQty + entry.quantity)
      line.openQty = round3(line.quantity - line.receivedQty)
      return {
        id: receiptId(50 + index),
        purchaseOrderLineId: line.id,
        stockItemId: line.stockItemId,
        itemName: line.itemName,
        unitCode: line.unitCode,
        quantity: entry.quantity,
        unitCost: line.rate,
        holdingId: receiptId(70 + index),
        holdingKind: line.holdingKind,
        holdingNumber: entry.holding?.number || `${line.holdingKind === 'batch' ? 'B' : 'L'}-261213-${n}${index + 1}`,
        expiryDate: entry.holding?.expiryDate ?? null,
        billedQty: 0,
      }
    })
    const receipt: Receipt = {
      id: receiptId(n),
      number: `GRN/2627/${String(n).padStart(5, '0')}`,
      purchaseOrderId: order.id,
      purchaseOrderNumber: order.number,
      supplierName: order.supplierName,
      receivedOn: write.receivedOn ?? '2026-12-13',
      fullyBilled: false,
      challanNumber: write.challanNumber ?? null,
      notes: write.notes ?? null,
      receivedByName: 'Asha Verma',
      photos: (write.photoFileIds ?? []).map(photo),
      lines,
    }
    state.receipts.unshift(receipt)
    Object.assign(order, { status: order.lines.every((l) => l.openQty === 0) ? 'closed' : 'partly-received', version: order.version + 1 })
    return { status: 201, body: receipt }
  }

  /** The order line a receipt line was received against: its rate and tax rate. */
  function billDraft(receipt: Receipt): Schemas['PurchaseBillDraft'] {
    const order = state.orders.find((o) => o.id === receipt.purchaseOrderId)!
    return {
      goodsReceiptId: receipt.id,
      supplierId: order.supplierId,
      supplyType: order.supplyType,
      lines: receipt.lines
        .filter((line) => line.billedQty < line.quantity)
        .map((line) => {
          const ordered = order.lines.find((l) => l.id === line.purchaseOrderLineId)!
          return {
            goodsReceiptLineId: line.id,
            itemName: line.itemName,
            unitCode: line.unitCode,
            unbilledQty: round3(line.quantity - line.billedQty),
            poRate: ordered.rate,
            igstRate: ordered.tax.igstRate + ordered.tax.cgstRate + ordered.tax.sgstRate,
          }
        }),
    }
  }

  const billFile = (id: string): Schemas['FileRef'] => ({ id, purpose: 'purchase-bill', contentType: 'application/pdf', sizeBytes: 2048 })

  function attach(bill: Schemas['PurchaseBill'], { fileId, version }: Schemas['BillAttachment']): StockAnswer {
    if (version !== bill.version) return refuse(409, 'conflict-version', 'Changed by someone else.')
    if (state.bills.some((other) => other !== bill && other.attachment?.id === fileId)) return refuse(409, 'image-in-use', 'This file is already used.')
    Object.assign(bill, { attachment: billFile(fileId), version: bill.version + 1 })
    return { status: 200, body: structuredClone(bill) }
  }

  function createBill(write: Schemas['PurchaseBillCreate']): StockAnswer {
    const supplier = suppliers().find((s) => s.id === write.supplierId)
    if (!supplier) return notFound()
    const number = write.supplierBillNumber.toLowerCase()
    if (state.bills.some((b) => b.supplierId === supplier.id && b.supplierBillNumber.toLowerCase() === number)) return refuse(409, 'bill-number-taken', 'This supplier bill number is taken.')
    const receipt = state.receipts.find((r) => r.id === write.goodsReceiptId)
    const inter = supplier.stateCode !== COMPANY_STATE
    const taxOf = (value: number, rate: number): Schemas['LineTax'] => {
      const tax = round2((value * rate) / 100)
      const cgst = inter ? 0 : round2(tax / 2)
      return { igstRate: inter ? rate : 0, cgstRate: inter ? 0 : rate / 2, sgstRate: inter ? 0 : rate / 2, cgstAmount: cgst, sgstAmount: inter ? 0 : round2(tax - cgst), igstAmount: inter ? tax : 0 }
    }
    for (const line of write.lines) {
      const received = receipt?.lines.find((l) => l.id === line.goodsReceiptLineId)
      if (line.goodsReceiptLineId && (!received || line.quantity > round3(received.quantity - received.billedQty))) return refuse(422, 'bill-exceeds-received', 'More than was received and not yet billed.')
    }
    const n = state.bills.length + 1
    const lines = write.lines.map((line, index): Schemas['PurchaseBillLine'] => {
      const received = receipt?.lines.find((l) => l.id === line.goodsReceiptLineId)
      if (received) {
        received.billedQty = round3(received.billedQty + line.quantity)
        // The order shows what is billed too.
        const ordered = state.orders.find((o) => o.id === receipt!.purchaseOrderId)?.lines.find((l) => l.id === received.purchaseOrderLineId)
        if (ordered) ordered.billedQty = round3(ordered.billedQty + line.quantity)
      }
      const item = stock.state.items.find((i) => i.id === (received?.stockItemId ?? line.stockItemId))!
      const taxable = round2(line.quantity * line.rate - (line.discount ?? 0))
      return {
        id: billId(50 + index),
        stockItemId: item.id,
        itemName: item.name,
        hsnCode: null,
        unitCode: item.unitCode,
        goodsReceiptLineId: line.goodsReceiptLineId ?? null,
        holdingId: received?.holdingId ?? billId(70 + index),
        holdingNumber: received?.holdingNumber ?? (line.holding?.number || `${item.holdingKind === 'batch' ? 'B' : 'L'}-261214-${n}${index + 1}`),
        quantity: line.quantity,
        rate: line.rate,
        discount: line.discount ?? 0,
        netRate: Math.round((taxable / line.quantity) * 10000) / 10000,
        taxable,
        tax: taxOf(taxable, line.igstRate),
        returnedQty: 0,
      }
    })
    if (receipt) receipt.fullyBilled = receipt.lines.every((l) => l.billedQty >= l.quantity)
    const freightTax = taxOf(write.freight ?? 0, write.freightIgstRate ?? 0)
    const otherChargesTax = taxOf(write.otherCharges ?? 0, write.otherChargesIgstRate ?? 0)
    const taxes = [...lines.map((l) => l.tax), freightTax, otherChargesTax]
    const total = (key: 'cgstAmount' | 'sgstAmount' | 'igstAmount') => round2(taxes.reduce((sum, t) => sum + t[key], 0))
    const subtotal = round2(lines.reduce((sum, l) => sum + l.taxable, 0))
    const [cgstTotal, sgstTotal, igstTotal] = [total('cgstAmount'), total('sgstAmount'), total('igstAmount')]
    const grandTotal = round2(subtotal + (write.freight ?? 0) + (write.otherCharges ?? 0) + cgstTotal + sgstTotal + igstTotal + (write.roundOff ?? 0))
    const bill: Schemas['PurchaseBill'] = {
      id: billId(n),
      number: `PB/2627/${String(n).padStart(5, '0')}`,
      supplierId: supplier.id,
      supplierName: supplier.name,
      supplierBillNumber: write.supplierBillNumber,
      billDate: write.billDate,
      dueDate: new Date(Date.parse(write.billDate) + 30 * 86_400_000).toISOString().slice(0, 10),
      goodsReceiptId: receipt?.id ?? null,
      goodsReceiptNumber: receipt?.number ?? null,
      supplierGstin: supplier.gstin ?? null,
      supplierStateCode: supplier.stateCode ?? undefined,
      supplyType: inter ? 'inter-state' : 'intra-state',
      subtotal,
      freight: write.freight ?? 0,
      freightTax,
      otherCharges: write.otherCharges ?? 0,
      otherChargesTax,
      cgstTotal,
      sgstTotal,
      igstTotal,
      roundOff: write.roundOff ?? 0,
      grandTotal,
      paidAmount: 0,
      debitNoteTotal: 0,
      version: 1,
      outstanding: grandTotal,
      // The mock keeps no upload, so every attached file is a PDF.
      attachment: write.attachmentFileId ? billFile(write.attachmentFileId) : null,
      lines,
    }
    state.bills.unshift(bill)
    return { status: 201, body: bill }
  }

  function bills(method: string, id: string | undefined, query: URLSearchParams, body: unknown, caller: StockCaller): StockAnswer {
    if (!caller.can('purchase_bills', method === 'GET' ? 'view' : 'create')) return forbidden()
    if (!id) {
      if (method === 'POST') return createBill(body as Schemas['PurchaseBillCreate'])
      const status = query.get('status')
      return paged(state.bills.filter((b) => (!status || status === 'all' || (status === 'open') === b.outstanding > 0) && (!query.get('supplierId') || b.supplierId === query.get('supplierId'))), query)
    }
    const bill = state.bills.find((b) => b.id === id)
    if (!bill) return notFound()
    return method === 'PUT' ? attach(bill, body as Schemas['BillAttachment']) : { status: 200, body: bill }
  }

  function paged(found: unknown[], query: URLSearchParams): StockAnswer {
    const page = Number(query.get('page') ?? 1)
    const pageSize = Number(query.get('pageSize') ?? 25)
    return { status: 200, body: { page, pageSize, totalCount: found.length, hasNextPage: page * pageSize < found.length, items: found.slice((page - 1) * pageSize, page * pageSize) } }
  }

  function receipts(method: string, id: string | undefined, action: string | undefined, query: URLSearchParams, body: unknown, caller: StockCaller): StockAnswer {
    if (action === 'bill-draft') {
      if (!caller.can('purchase_bills', 'create')) return forbidden()
      const received = state.receipts.find((r) => r.id === id)
      return received ? { status: 200, body: billDraft(received) } : notFound()
    }
    if (!caller.can('goods_receipts', method === 'GET' ? 'view' : 'create')) return forbidden()
    if (!id) {
      if (method === 'POST') return receive(body as Schemas['GoodsReceiptCreate'])
      const supplierOf = (r: Receipt) => state.orders.find((o) => o.id === r.purchaseOrderId)?.supplierId
      const found = state.receipts.filter(
        (r) => (!query.get('purchaseOrderId') || r.purchaseOrderId === query.get('purchaseOrderId')) && (!query.get('supplierId') || supplierOf(r) === query.get('supplierId')),
      )
      return paged(found, query)
    }
    const receipt = state.receipts.find((r) => r.id === id)
    if (!receipt) return notFound()
    if (action === 'photos') {
      const { fileIds } = body as Schemas['FileIdList']
      if (receipt.photos.length + fileIds.length > 10) return refuse(422, 'too-many-photos', 'A goods receipt has at most 10 photos.')
      receipt.photos.push(...fileIds.map(photo))
    }
    return { status: 200, body: receipt }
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
    const payable = ['debit-notes', 'supplier-payments', 'payables'].includes(area) || (area === 'suppliers' && action === 'ledger')
    if (area !== 'purchase-orders' && area !== 'goods-receipts' && area !== 'purchase-bills' && !alertOrder && !payable) return undefined
    const replayed = key ? state.replies.get(key) : undefined
    if (replayed) return replayed
    const answer = run()
    if (key && answer.status < 400) state.replies.set(key, structuredClone(answer))
    return answer

    function run(): StockAnswer {
      if (payable) return payables.handle(method, path, query, body, caller)
      if (area === 'goods-receipts') return receipts(method, id, action, query, body, caller)
      if (area === 'purchase-bills') return bills(method, id, query, body, caller)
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

  return { state, payables: payables.state, handle, add }
}
