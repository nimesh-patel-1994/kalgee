// Dummy server rules of the WB-2.1.4 operations (TS-028): debit notes, supplier payments with allocation, the supplier ledger and payable
// ageing, typed by the contract. They work on the bills of `purchasing-fixtures.ts`; used by the unit tests (MSW) and the browser journeys.
import type { components } from '../api/schema.ts'
import { suppliers } from './masters-fixtures.ts'
import type { StockAnswer, StockCaller } from './stock-fixtures.ts'

type Schemas = components['schemas']
type Bill = Schemas['PurchaseBill']
type Note = Schemas['DebitNote']
type Payment = Schemas['SupplierPayment']

export const noteId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f74${String(n).padStart(2, '0')}`
export const paymentId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f75${String(n).padStart(2, '0')}`

const round2 = (value: number) => Math.round((value + Number.EPSILON) * 100) / 100
const round3 = (value: number) => Math.round(value * 1000) / 1000
const today = () => new Date().toISOString().slice(0, 10)
const refuse = (status: number, code: string, title: string, extra: Record<string, unknown> = {}): StockAnswer => ({
  status,
  body: { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-payables-1', ...extra },
})
const forbidden = () => refuse(403, 'forbidden', 'You do not have access.')
const notFound = () => refuse(404, 'not-found', 'Not found')
const days = (from: string, to: string) => Math.round((Date.parse(to) - Date.parse(from)) / 86_400_000)

function paged(found: unknown[], query: URLSearchParams, extra: Record<string, unknown> = {}): StockAnswer {
  const page = Number(query.get('page') ?? 1)
  const pageSize = Number(query.get('pageSize') ?? 25)
  return { status: 200, body: { page, pageSize, totalCount: found.length, hasNextPage: page * pageSize < found.length, ...extra, items: found.slice((page - 1) * pageSize, page * pageSize) } }
}

export function payablesServer(bills: Bill[]) {
  const state = { notes: [] as Note[], payments: [] as Payment[] }

  /** The bill's own figures from its notes and allocations, as the real server keeps them. */
  function refresh(bill: Bill) {
    const notes = state.notes.filter((n) => n.purchaseBillId === bill.id)
    const paid = state.payments.flatMap((p) => p.allocations).filter((a) => a.purchaseBillId === bill.id)
    bill.debitNoteTotal = round2(notes.reduce((sum, n) => sum + n.grandTotal, 0))
    bill.paidAmount = round2(paid.reduce((sum, a) => sum + a.amount, 0))
    bill.outstanding = round2(bill.grandTotal - bill.debitNoteTotal - bill.paidAmount)
  }

  function createNote(write: Schemas['DebitNoteCreate']): StockAnswer {
    const bill = bills.find((b) => b.id === write.purchaseBillId)
    if (!bill) return notFound()
    for (const entry of write.lines) {
      const line = bill.lines.find((l) => l.id === entry.purchaseBillLineId)
      if (!line) return notFound()
      if (entry.quantity > round3(line.quantity - line.returnedQty)) return refuse(422, 'return-exceeds-billed', 'More than the billed quantity that is not returned yet.')
    }
    const lines = write.lines.map((entry): Note['lines'][number] => {
      const line = bill.lines.find((l) => l.id === entry.purchaseBillLineId)!
      line.returnedQty = round3(line.returnedQty + entry.quantity)
      const taxable = round2(entry.quantity * line.netRate)
      const part = (rate: number) => round2((taxable * rate) / 100)
      const tax = { ...line.tax, cgstAmount: part(line.tax.cgstRate), sgstAmount: part(line.tax.sgstRate), igstAmount: part(line.tax.igstRate) }
      return { purchaseBillLineId: line.id, itemName: line.itemName, holdingNumber: line.holdingNumber ?? '', quantity: entry.quantity, netRate: line.netRate, taxable, tax }
    })
    const sum = (pick: (line: Note['lines'][number]) => number) => round2(lines.reduce((total, line) => total + pick(line), 0))
    const [taxableTotal, cgstTotal, sgstTotal, igstTotal] = [sum((l) => l.taxable), sum((l) => l.tax.cgstAmount), sum((l) => l.tax.sgstAmount), sum((l) => l.tax.igstAmount)]
    const n = state.notes.length + 1
    const note: Note = {
      id: noteId(n),
      number: `DN/2627/${String(n).padStart(5, '0')}`,
      purchaseBillId: bill.id,
      purchaseBillNumber: bill.number,
      supplierId: bill.supplierId,
      supplierName: bill.supplierName,
      noteDate: write.noteDate ?? today(),
      reason: write.reason,
      taxableTotal,
      cgstTotal,
      sgstTotal,
      igstTotal,
      grandTotal: round2(taxableTotal + cgstTotal + sgstTotal + igstTotal),
      lines,
    }
    state.notes.unshift(note)
    refresh(bill)
    return { status: 201, body: note }
  }

  /** Sets the amounts against the bills; the payment keeps what is left as advance. */
  function allocate(payment: Payment, allocations: Schemas['AllocationWrite'][]): StockAnswer | undefined {
    const total = round2(allocations.reduce((sum, a) => sum + a.amount, 0))
    if (total > payment.unallocatedAmount) return refuse(422, 'allocation-exceeds-payment', 'The allocations are more than the unallocated amount of the payment.')
    const targets = allocations.map((a) => bills.find((b) => b.id === a.purchaseBillId))
    if (targets.some((bill) => !bill)) return notFound()
    if (targets.some((bill) => bill!.supplierId !== payment.supplierId)) return refuse(422, 'allocation-supplier-mismatch', 'A bill belongs to another supplier.')
    if (allocations.some((a, index) => a.amount > targets[index]!.outstanding)) return refuse(422, 'allocation-exceeds-outstanding', 'More than the bill still owes.')
    for (const a of allocations) {
      payment.allocations.push({ purchaseBillId: a.purchaseBillId, purchaseBillNumber: bills.find((b) => b.id === a.purchaseBillId)!.number, amount: a.amount, allocatedAt: new Date().toISOString() })
    }
    payment.allocatedAmount = round2(payment.allocatedAmount + total)
    payment.unallocatedAmount = round2(payment.amount - payment.allocatedAmount)
    for (const bill of targets) refresh(bill!)
    return undefined
  }

  function createPayment(write: Schemas['SupplierPaymentCreate']): StockAnswer {
    const supplier = suppliers().find((s) => s.id === write.supplierId)
    if (!supplier) return notFound()
    const n = state.payments.length + 1
    const payment: Payment = {
      id: paymentId(n),
      number: `PAY/2627/${String(n).padStart(5, '0')}`,
      supplierId: supplier.id,
      supplierName: supplier.name,
      paidOn: write.paidOn ?? today(),
      amount: write.amount,
      mode: write.mode,
      reference: write.reference ?? null,
      note: write.note ?? null,
      allocatedAmount: 0,
      unallocatedAmount: write.amount,
      allocations: [],
    }
    state.payments.unshift(payment)
    const refused = allocate(payment, write.allocations ?? [])
    if (refused) {
      state.payments.shift()
      return refused
    }
    return { status: 201, body: payment }
  }

  /** Bills credit the supplier, payments and debit notes debit it; `balance` is what is owed after the row. */
  function ledger(supplierId: string, query: URLSearchParams): StockAnswer {
    const supplier = suppliers().find((s) => s.id === supplierId)
    if (!supplier) return notFound()
    const toDate = query.get('toDate') ?? today()
    const fromDate = query.get('fromDate') ?? new Date(Date.parse(toDate) - 30 * 86_400_000).toISOString().slice(0, 10)
    if (days(fromDate, toDate) > 365) return refuse(400, 'validation-failed', 'The range is longer than 366 days.', { errors: { fromDate: ['Choose a range of at most 366 days.'] } })
    type Row = Schemas['SupplierLedger']['items'][number]
    const all: Row[] = [
      ...bills.filter((b) => b.supplierId === supplierId).map((b): Row => ({ date: b.billDate, documentType: 'bill', documentId: b.id, number: b.number, reference: b.supplierBillNumber, debit: 0, credit: b.grandTotal, balance: 0 })),
      ...state.payments.filter((p) => p.supplierId === supplierId).map((p): Row => ({ date: p.paidOn, documentType: 'payment', documentId: p.id, number: p.number, reference: p.reference, debit: p.amount, credit: 0, balance: 0 })),
      ...state.notes.filter((d) => d.supplierId === supplierId).map((d): Row => ({ date: d.noteDate, documentType: 'debit-note', documentId: d.id, number: d.number, reference: null, debit: d.grandTotal, credit: 0, balance: 0 })),
    ].sort((a, b) => a.date.localeCompare(b.date) || a.number.localeCompare(b.number))
    let balance = round2(all.filter((r) => r.date < fromDate).reduce((sum, r) => sum + r.credit - r.debit, 0))
    const openingBalance = balance
    const inRange = all.filter((r) => r.date >= fromDate && r.date <= toDate).map((r) => ({ ...r, balance: (balance = round2(balance + r.credit - r.debit)) }))
    return paged(inRange, query, { supplierId, supplierName: supplier.name, openingBalance, closingBalance: balance })
  }

  function ageing(query: URLSearchParams): StockAnswer {
    const asOf = query.get('asOf') ?? today()
    type Row = Schemas['AgeingRow']
    const empty = (): Row => ({ notDue: 0, days1To30: 0, days31To60: 0, days61To90: 0, over90: 0, unallocatedCredit: 0, net: 0 })
    const rows = new Map<string, Row>()
    const row = (id: string, name: string) => rows.get(id) ?? (rows.set(id, { ...empty(), supplierId: id, supplierName: name }), rows.get(id)!)
    for (const bill of bills.filter((b) => b.outstanding > 0)) {
      const late = days(bill.dueDate, asOf)
      const key = late <= 0 ? 'notDue' : late <= 30 ? 'days1To30' : late <= 60 ? 'days31To60' : late <= 90 ? 'days61To90' : 'over90'
      row(bill.supplierId, bill.supplierName)[key] += bill.outstanding
    }
    for (const payment of state.payments.filter((p) => p.unallocatedAmount > 0)) row(payment.supplierId, payment.supplierName).unallocatedCredit += payment.unallocatedAmount
    const items = [...rows.values()].map((r) => {
      const buckets = round2(r.notDue + r.days1To30 + r.days31To60 + r.days61To90 + r.over90)
      return { ...r, notDue: round2(r.notDue), days1To30: round2(r.days1To30), days31To60: round2(r.days31To60), days61To90: round2(r.days61To90), over90: round2(r.over90), net: round2(buckets - r.unallocatedCredit) }
    })
    const total = (key: keyof Row) => round2(items.reduce((sum, r) => sum + (r[key] as number), 0))
    const totals: Row = { notDue: total('notDue'), days1To30: total('days1To30'), days31To60: total('days31To60'), days61To90: total('days61To90'), over90: total('over90'), unallocatedCredit: total('unallocatedCredit'), net: total('net') }
    return paged(items, query, { asOf, totals })
  }

  function handle(method: string, path: string, query: URLSearchParams, body: unknown, caller: StockCaller): StockAnswer {
    const [area, id, action] = path.split('/')
    const read = method === 'GET'
    if (area === 'debit-notes') {
      if (!caller.can('purchase_returns', read ? 'view' : 'create')) return forbidden()
      if (!id) {
        if (!read) return createNote(body as Schemas['DebitNoteCreate'])
        return paged(state.notes.filter((n) => (!query.get('purchaseBillId') || n.purchaseBillId === query.get('purchaseBillId')) && (!query.get('supplierId') || n.supplierId === query.get('supplierId'))), query)
      }
      const note = state.notes.find((n) => n.id === id)
      return note ? { status: 200, body: note } : notFound()
    }
    if (!caller.can('supplier_payments', read ? 'view' : 'create')) return forbidden()
    if (area === 'payables') return ageing(query)
    if (area === 'suppliers') return ledger(id, query)
    if (!id) {
      if (!read) return createPayment(body as Schemas['SupplierPaymentCreate'])
      const supplier = query.get('supplierId')
      return paged(state.payments.filter((p) => (!supplier || p.supplierId === supplier) && (query.get('unallocatedOnly') !== 'true' || p.unallocatedAmount > 0)), query)
    }
    const payment = state.payments.find((p) => p.id === id)
    if (!payment) return notFound()
    if (action === 'allocations') return allocate(payment, (body as Schemas['AllocationRequest']).allocations) ?? { status: 200, body: payment }
    return { status: 200, body: payment }
  }

  return { state, handle, refresh }
}
