// Dummy data and a small stand-in of the WB-2.2.1 to WB-2.2.4 operations (customers, sellable products, invoice preview, create,
// reads and cancel, receipts, credit notes, delivery challans, tax summary), typed by the contract. Used by the unit tests (MSW) and by the mocked browser journeys.
import type { components } from '../api/schema.ts'

type Schemas = components['schemas']
type Line = Schemas['SalesInvoiceLine']

const uuid = (group: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f${String(group).padStart(2, '0')}${String(n).padStart(4, '0')}`
export const customerId = (n: number) => uuid(70, n)
export const productId = (n: number) => uuid(71, n)
export const invoiceId = (n: number) => uuid(74, n)
export const receiptId = (n: number) => uuid(77, n)
export const creditNoteId = (n: number) => uuid(78, n)
export const challanId = (n: number) => uuid(79, n)
const challanLineId = (n: number) => uuid(80, n)

export const salesStates: Record<string, string> = { '24': 'Gujarat', '27': 'Maharashtra' }
const COMPANY_STATE = '24'

export const MAHARASHTRA_GSTIN = '27AAPFU0939F1ZV'
export const MASALA_BARCODE = '8901234567890'

export const sellableProducts: Schemas['SellableProduct'][] = [
  {
    productId: productId(1),
    stockItemId: uuid(72, 1),
    name: 'Masala Mix 200 g',
    sku: 'MAS-200',
    barcode: MASALA_BARCODE,
    unitCode: 'pcs',
    unitDecimals: 0,
    hsnCode: '09109100',
    igstRate: 12,
    taxType: 'taxable',
    sellingPrice: 100,
    wholesalePrice: 90,
    mrp: 118,
    sellableQty: 15,
    firstBatch: { batchId: uuid(73, 1), batchNumber: 'MM-JAN10', expiryDate: '2099-01-10', quantity: 10, sellingPrice: 100, mrp: 118 },
  },
  {
    productId: productId(2),
    stockItemId: uuid(72, 2),
    name: 'Turmeric powder 1 kg',
    sku: 'TUR-1',
    barcode: null,
    unitCode: 'kg',
    unitDecimals: 3,
    hsnCode: '09103030',
    igstRate: 5,
    taxType: 'taxable',
    sellingPrice: 80,
    wholesalePrice: null,
    mrp: 90,
    sellableQty: 2,
    firstBatch: { batchId: uuid(73, 3), batchNumber: 'TP-7', expiryDate: '2099-03-31', quantity: 2, sellingPrice: 80, mrp: 90 },
  },
]

const batchesOf: Record<string, Schemas['SellableBatch'][]> = {
  [productId(1)]: [sellableProducts[0]!.firstBatch!, { batchId: uuid(73, 2), batchNumber: 'MM-JAN20', expiryDate: '2099-01-20', quantity: 5, sellingPrice: 100, mrp: 118 }],
  [productId(2)]: [sellableProducts[1]!.firstBatch!],
}

export const salesCustomers = (): Schemas['Customer'][] => [
  {
    id: customerId(1),
    name: 'Lakshmi Stores',
    mobile: '+919822200001',
    email: 'accounts@lakshmi.example.test',
    gstin: MAHARASHTRA_GSTIN,
    stateCode: '27',
    billingAddress: { line1: '12 Market Road', city: 'Pune', pincode: '411001' },
    shippingAddress: null,
    customerType: 'wholesale',
    paymentTermsDays: 30,
    active: true,
    balance: null,
    version: 2,
  },
  {
    id: customerId(2),
    name: 'Meena Rao',
    mobile: '+919822200002',
    email: null,
    gstin: null,
    stateCode: '24',
    billingAddress: {},
    shippingAddress: null,
    customerType: 'retail',
    paymentTermsDays: 0,
    active: true,
    balance: null,
    version: 1,
  },
]

const round2 = (value: number) => Math.round((value + Number.EPSILON) * 100) / 100
const round3 = (value: number) => Math.round((value + Number.EPSILON) * 1000) / 1000

function lineTax(taxable: number, rate: number, inter: boolean): Schemas['LineTax'] {
  const tax = round2((taxable * rate) / 100)
  const cgst = inter ? 0 : round2(tax / 2)
  return {
    igstRate: inter ? rate : 0,
    cgstRate: inter ? 0 : rate / 2,
    sgstRate: inter ? 0 : rate / 2,
    igstAmount: inter ? tax : 0,
    cgstAmount: cgst,
    sgstAmount: inter ? 0 : round2(tax - cgst),
  }
}
const taxOf = (tax: Schemas['LineTax']) => tax.cgstAmount + tax.sgstAmount + tax.igstAmount

export const today = () => new Intl.DateTimeFormat('en-CA').format(new Date())

const page = <T>(items: T[], query: URLSearchParams) => ({
  page: Number(query.get('page') ?? 1),
  pageSize: Number(query.get('pageSize') ?? 25),
  totalCount: items.length,
  hasNextPage: false,
  items,
})
const refusal = (status: number, code: string, title: string, extra: object = {}) => ({
  status,
  body: { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-sales-1', ...extra },
})

export function salesMock() {
  const customers = salesCustomers()
  const invoices: Schemas['SalesInvoice'][] = []
  const keys = new Map<string, string>()
  const receipts: Schemas['CustomerReceipt'][] = []
  const receiptKeys = new Map<string, string>()
  /** The order documents were made in, for the ledger of one day. */
  const order = new Map<string, number>()
  const stamp = (id: string) => order.set(id, order.size)
  const links: (Schemas['InvoiceShareLink'] & { salesInvoiceId: string })[] = []
  const creditNotes: Schemas['CreditNote'][] = []
  const challans: Schemas['DeliveryChallan'][] = []
  const noteKeys = new Map<string, string>()
  const challanKeys = new Map<string, string>()
  const returnKeys = new Map<string, string>()
  /** What is on hand per batch: a sale or a challan takes it, a return or a restocked credit note gives it back. */
  const onHand = new Map(Object.values(batchesOf).flat().map((batch) => [batch.batchId, batch.quantity]))
  const batchOf = (batchId: string) => Object.values(batchesOf).flat().find((batch) => batch.batchId === batchId)!
  const liveBatches = (productId: string) => (batchesOf[productId] ?? []).map((batch) => ({ ...batch, quantity: onHand.get(batch.batchId) ?? 0 })).filter((batch) => batch.quantity > 0)
  const move = (batchId: string, quantity: number) => onHand.set(batchId, round3((onHand.get(batchId) ?? 0) + quantity))
  const challanLineOf = (id: string | null | undefined) => challans.flatMap((c) => c.lines).find((l) => l.id === id)

  /** The invoice as the server would compute it, with a problem per line instead of a refusal. */
  function compute(body: Schemas['SalesInvoiceCreate']) {
    const customer = customers.find((c) => c.id === body.customerId)
    const gstin = body.buyerGstin || customer?.gstin || null
    const [state, source] = body.placeOfSupplyStateCode
      ? [body.placeOfSupplyStateCode, 'chosen' as const]
      : body.shipTo
        ? [body.shipTo.stateCode, 'ship-to' as const]
        : gstin
          ? [gstin.slice(0, 2), 'gstin' as const]
          : customer
            ? [customer.stateCode ?? COMPANY_STATE, 'billing' as const]
            : [COMPANY_STATE, 'company' as const]
    const inter = state !== COMPANY_STATE
    const problems: Schemas['SalesInvoicePreview']['problems'] = []
    const lines: (Line & { requestLineIndex: number })[] = []
    body.lines.forEach((request, requestLineIndex) => {
      // A challan line takes its own batch; the stock has already left with the challan.
      const challanLine = challanLineOf(request.deliveryChallanLineId)
      const product = sellableProducts.find((p) => p.productId === (challanLine?.productId ?? request.productId))!
      const batches = challanLine ? [{ ...batchOf(challanLine.batchId), quantity: challanLine.openQty, sellingPrice: challanLine.rate }] : liveBatches(product.productId).filter((b) => !request.batchId || b.batchId === request.batchId)
      const available = batches.reduce((sum, b) => sum + b.quantity, 0)
      if (request.quantity > available) problems.push({ requestLineIndex, code: 'insufficient-stock', message: 'Not enough stock.', available })
      let open = Math.min(request.quantity, available)
      for (const batch of batches) {
        if (open <= 0) break
        const quantity = Math.min(open, batch.quantity)
        open -= quantity
        const rate = request.rate ?? (body.billType === 'wholesale' ? (product.wholesalePrice ?? batch.sellingPrice) : batch.sellingPrice)
        if (round2(rate * (1 + product.igstRate / 100)) > batch.mrp && !problems.some((p) => p.requestLineIndex === requestLineIndex)) {
          problems.push({ requestLineIndex, code: 'price-above-mrp', message: 'The price is above the MRP.', mrp: batch.mrp })
        }
        const discount = round2(((request.discount ?? 0) * quantity) / request.quantity)
        const taxable = round2(quantity * rate - discount)
        const tax = lineTax(taxable, product.igstRate, inter)
        lines.push({
          id: uuid(75, lines.length + 1),
          requestLineIndex,
          productId: product.productId,
          itemName: product.name,
          hsnCode: product.hsnCode,
          unitCode: product.unitCode,
          batchId: batch.batchId,
          batchNumber: batch.batchNumber,
          expiryDate: batch.expiryDate,
          mrp: batch.mrp,
          quantity,
          rate,
          discount,
          taxType: product.taxType,
          taxable,
          tax,
          lineTotal: round2(taxable + taxOf(tax)),
          returnedQty: 0,
          ...(challanLine && { deliveryChallanLineId: challanLine.id }),
        })
      }
    })
    const charges = (body.charges ?? []).map((charge) => ({ label: charge.label, amount: charge.amount, tax: lineTax(charge.amount, charge.igstRate, inter) }))
    const parts = [...lines, ...charges.map((c) => ({ taxable: 0, tax: c.tax }))]
    const sum = (values: number[]) => round2(values.reduce((total, value) => total + value, 0))
    const totals = {
      taxableTotal: sum(lines.map((l) => l.taxable)),
      cgstTotal: sum(parts.map((p) => p.tax.cgstAmount)),
      sgstTotal: sum(parts.map((p) => p.tax.sgstAmount)),
      igstTotal: sum(parts.map((p) => p.tax.igstAmount)),
      chargesTotal: sum(charges.map((c) => c.amount)),
    }
    const exact = sum(Object.values(totals))
    const suggested: Schemas['InvoiceType'] = gstin ? 'b2b' : 'b2c'
    return {
      customer,
      gstin,
      problems,
      lines,
      charges,
      preview: {
        suggestedInvoiceType: suggested,
        invoiceType: body.invoiceType ?? suggested,
        placeOfSupplyStateCode: state,
        placeOfSupplySource: source,
        supplyType: inter ? ('inter-state' as const) : ('intra-state' as const),
        gstRates: [0, 5, 12, 18, 28],
        lines,
        problems,
        ...totals,
        roundOff: round2(Math.round(exact) - exact),
        grandTotal: Math.round(exact),
      } satisfies Schemas['SalesInvoicePreview'],
    }
  }

  /** A void receipt (the automatic one of a cancelled cash bill) is left out of every figure. */
  const live = () => receipts.filter((r) => r.status === 'active')
  const allocatedTo = (salesInvoiceId: string) =>
    round2(
      live()
        .flatMap((r) => r.allocations)
        .filter((a) => a.salesInvoiceId === salesInvoiceId)
        .reduce((sum, a) => sum + a.amount, 0),
    )
  const notesOf = (salesInvoiceId: string) => creditNotes.filter((n) => n.salesInvoiceId === salesInvoiceId)
  const returnedValue = (salesInvoiceId: string) => round2(notesOf(salesInvoiceId).reduce((sum, n) => sum + n.grandTotal, 0))
  /** A credit note reduces what is owed; what it takes beyond that is credit of the customer. */
  const outstandingOf = (invoice: Schemas['SalesInvoice']) => (invoice.status === 'cancelled' ? 0 : Math.max(0, round2(invoice.grandTotal - allocatedTo(invoice.id) - returnedValue(invoice.id))))
  const creditExcessOf = (invoice: Schemas['SalesInvoice']) => (invoice.status === 'cancelled' ? 0 : Math.max(0, round2(returnedValue(invoice.id) - Math.max(0, round2(invoice.grandTotal - allocatedTo(invoice.id))))))
  /** The invoice with what the receipts made of it (WB-2.2.3). */
  const view = (invoice: Schemas['SalesInvoice']): Schemas['SalesInvoice'] => ({
    ...invoice,
    paidAmount: allocatedTo(invoice.id),
    outstanding: outstandingOf(invoice),
    creditNotes: notesOf(invoice.id).map((n) => ({ creditNoteId: n.id, number: n.number, grandTotal: n.grandTotal })),
    receipts: live()
      .filter((r) => r.allocations.some((a) => a.salesInvoiceId === invoice.id))
      .map((r) => ({
        customerReceiptId: r.id,
        number: r.number,
        amount: r.allocations.filter((a) => a.salesInvoiceId === invoice.id).reduce((sum, a) => sum + a.amount, 0),
        mode: r.mode,
        receivedOn: r.receivedOn,
      })),
  })
  /** Receivable from the customer: issued invoices less receipts. */
  const balanceOf = (customerId: string) =>
    round2(
      invoices.filter((i) => i.customerId === customerId && i.status === 'issued').reduce((sum, i) => sum + i.grandTotal, 0) -
        live().filter((r) => r.customerId === customerId).reduce((sum, r) => sum + r.amount, 0) -
        creditNotes.filter((n) => n.customerId === customerId).reduce((sum, n) => sum + n.grandTotal, 0),
    )
  const withBalance = (customer: Schemas['Customer']): Schemas['Customer'] => ({ ...customer, balance: balanceOf(customer.id) })

  type ReceiptBase = Pick<Schemas['CustomerReceipt'], 'customerId' | 'customerName' | 'salesInvoiceId' | 'receivedOn' | 'amount' | 'mode' | 'reference' | 'note'>
  const toAllocations = (allocations: Schemas['ReceiptAllocationWrite'][]): Schemas['CustomerReceipt']['allocations'] => {
    const now = new Date().toISOString()
    return allocations.map((a) => ({ salesInvoiceId: a.salesInvoiceId, salesInvoiceNumber: invoices.find((i) => i.id === a.salesInvoiceId)!.number, amount: a.amount, allocatedAt: now }))
  }
  function addReceipt(base: ReceiptBase, allocations: Schemas['ReceiptAllocationWrite'][]) {
    const allocated = round2(allocations.reduce((sum, a) => sum + a.amount, 0))
    const receipt: Schemas['CustomerReceipt'] = {
      ...base,
      id: receiptId(receipts.length + 1),
      status: 'active',
      number: `RCT/2627/${String(receipts.length + 1).padStart(5, '0')}`,
      allocatedAmount: allocated,
      unallocatedAmount: round2(base.amount - allocated),
      allocations: toAllocations(allocations),
    }
    receipts.push(receipt)
    stamp(receipt.id)
    return receipt
  }

  /** The checks of a receipt and of a settlement from an advance; the first problem is the answer. */
  function checkAllocations(customerId: string, allocations: Schemas['ReceiptAllocationWrite'][], available: number) {
    for (const { salesInvoiceId, amount } of allocations) {
      const invoice = invoices.find((i) => i.id === salesInvoiceId)
      if (!invoice || invoice.customerId !== customerId) return refusal(422, 'allocation-customer-mismatch', 'The invoice belongs to another customer.')
      if (invoice.status === 'cancelled') return refusal(422, 'invoice-cancelled', 'The invoice is cancelled.')
      if (amount > outstandingOf(invoice)) return refusal(422, 'allocation-exceeds-outstanding', 'More than the invoice still owes.')
    }
    if (round2(allocations.reduce((sum, a) => sum + a.amount, 0)) > available) return refusal(422, 'allocation-exceeds-receipt', 'More than the payment.')
    return undefined
  }

  function createReceipt(body: Schemas['CustomerReceiptCreate']) {
    const customer = customers.find((c) => c.id === body.customerId)
    if (!customer) return refusal(404, 'not-found', 'Not found')
    if (!customer.active) return refusal(422, 'customer-inactive', 'The customer is inactive.')
    const allocations = body.allocations ?? []
    const refused = checkAllocations(customer.id, allocations, body.amount)
    if (refused) return refused
    const base = { customerId: customer.id, customerName: customer.name, salesInvoiceId: null, receivedOn: body.receivedOn ?? today(), amount: body.amount, mode: body.mode, reference: body.reference ?? null, note: body.note ?? null }
    return { status: 201, body: addReceipt(base, allocations) }
  }

  function allocateReceipt(receipt: Schemas['CustomerReceipt'], allocations: Schemas['ReceiptAllocationWrite'][]) {
    const refused = receipt.customerId ? checkAllocations(receipt.customerId, allocations, receipt.unallocatedAmount) : refusal(422, 'allocation-customer-mismatch', 'A walk-in receipt has no customer.')
    if (refused) return refused
    const added = toAllocations(allocations)
    const sum = round2(allocations.reduce((total, a) => total + a.amount, 0))
    receipt.allocations.push(...added)
    receipt.allocatedAmount = round2(receipt.allocatedAmount + sum)
    receipt.unallocatedAmount = round2(receipt.unallocatedAmount - sum)
    return { status: 200, body: receipt }
  }

  const shiftDays = (day: string, days: number) => new Date(Date.parse(day) + days * 86_400_000).toISOString().slice(0, 10)

  function ledger(customer: Schemas['Customer'], query: URLSearchParams) {
    const to = query.get('toDate') ?? today()
    const from = query.get('fromDate') ?? shiftDays(to, -30)
    if ((Date.parse(to) - Date.parse(from)) / 86_400_000 > 365 || from > to) return refusal(400, 'validation-failed', 'The range is not valid.')
    const rows = [
      ...invoices
        .filter((i) => i.customerId === customer.id)
        .map((i) => ({ id: i.id, date: i.invoiceDate, documentType: 'invoice' as const, number: i.number, mode: null, status: i.status === 'cancelled' ? 'cancelled' : null, debit: i.status === 'cancelled' ? 0 : i.grandTotal, credit: 0 })),
      ...live()
        .filter((r) => r.customerId === customer.id)
        .map((r) => ({ id: r.id, date: r.receivedOn, documentType: 'receipt' as const, number: r.number, mode: r.mode, status: null, debit: 0, credit: r.amount })),
      ...creditNotes
        .filter((n) => n.customerId === customer.id)
        .map((n) => ({ id: n.id, date: n.noteDate, documentType: 'credit-note' as const, number: n.number, mode: null, status: null, debit: 0, credit: n.grandTotal })),
    ].sort((a, b) => a.date.localeCompare(b.date) || (order.get(a.id) ?? 0) - (order.get(b.id) ?? 0))
    const opening = round2(rows.filter((r) => r.date < from).reduce((sum, r) => sum + r.debit - r.credit, 0))
    let balance = opening
    const items: Schemas['CustomerLedger']['items'] = rows
      .filter((r) => r.date >= from && r.date <= to)
      .map(({ id, ...row }) => ({ ...row, documentId: id, balance: (balance = round2(balance + row.debit - row.credit)) }))
    return { status: 200, body: { ...page(items, query), customerId: customer.id, customerName: customer.name, openingBalance: opening, closingBalance: balance } satisfies Schemas['CustomerLedger'] }
  }

  type Buckets = Pick<Schemas['ReceivableAgeingRow'], 'notDue' | 'days1To30' | 'days31To60' | 'days61To90' | 'over90' | 'unallocatedCredit' | 'net'>
  const noBuckets = (): Buckets => ({ notDue: 0, days1To30: 0, days31To60: 0, days61To90: 0, over90: 0, unallocatedCredit: 0, net: 0 })
  function ageing(query: URLSearchParams) {
    const asOf = query.get('asOf') ?? today()
    const rows = customers
      .map((customer) => {
        const row: Buckets = noBuckets()
        for (const invoice of invoices.filter((i) => i.customerId === customer.id && i.invoiceDate <= asOf)) {
          const late = Math.floor((Date.parse(asOf) - Date.parse(invoice.dueDate ?? invoice.invoiceDate)) / 86_400_000)
          const bucket = late <= 0 ? 'notDue' : late <= 30 ? 'days1To30' : late <= 60 ? 'days31To60' : late <= 90 ? 'days61To90' : 'over90'
          row[bucket] = round2(row[bucket] + outstandingOf(invoice))
        }
        row.unallocatedCredit = round2(live().filter((r) => r.customerId === customer.id).reduce((sum, r) => sum + r.unallocatedAmount, 0) + invoices.filter((i) => i.customerId === customer.id).reduce((sum, i) => sum + creditExcessOf(i), 0))
        row.net = round2(row.notDue + row.days1To30 + row.days31To60 + row.days61To90 + row.over90 - row.unallocatedCredit)
        return { ...row, customerId: customer.id, customerName: customer.name }
      })
      .filter((row) => row.net !== 0 || row.unallocatedCredit !== 0)
      .sort((a, b) => a.customerName.localeCompare(b.customerName))
    const totals: Buckets = noBuckets()
    for (const row of rows) for (const key of Object.keys(totals) as (keyof Buckets)[]) totals[key] = round2(totals[key] + row[key])
    return { status: 200, body: { ...page(rows, query), asOf, totals: { ...totals, customerId: null, customerName: null }, items: rows } satisfies Schemas['ReceivableAgeing'] }
  }

  function turnover() {
    const [year, month] = today().split('-').map(Number) as [number, number]
    const start = month >= 4 ? year : year - 1
    const inYear = (day: string) => day >= `${start}-04-01` && day <= `${start + 1}-03-31`
    const none = (): Schemas['TurnoverAmounts'] => ({ b2b: 0, b2c: 0, total: 0 })
    const add = (sum: Schemas['TurnoverAmounts'], type: string, taxable: number) => {
      const part = type === 'b2b' ? 'b2b' : 'b2c'
      sum[part] = round2(sum[part] + taxable)
      sum.total = round2(sum.total + taxable)
    }
    const sold = none()
    const returned = none()
    const net = none()
    const byMonth = new Map<string, Schemas['TurnoverAmounts']>()
    const month_ = (day: string) => byMonth.get(day.slice(0, 7)) ?? byMonth.set(day.slice(0, 7), none()).get(day.slice(0, 7))!
    for (const invoice of invoices.filter((i) => i.status === 'issued' && inYear(i.invoiceDate))) {
      add(sold, invoice.invoiceType, invoice.taxableTotal)
      add(net, invoice.invoiceType, invoice.taxableTotal)
      add(month_(invoice.invoiceDate), invoice.invoiceType, invoice.taxableTotal)
    }
    // A credit note lowers the turnover of the month it is dated in.
    for (const note of creditNotes.filter((n) => inYear(n.noteDate))) {
      add(returned, note.invoiceType, note.taxableTotal)
      add(net, note.invoiceType, -note.taxableTotal)
      add(month_(note.noteDate), note.invoiceType, -note.taxableTotal)
    }
    const months = [...byMonth].sort(([a], [b]) => a.localeCompare(b)).map(([monthKey, amounts]) => ({ month: monthKey, net: amounts }))
    return { status: 200, body: { financialYear: `${String(start).slice(2)}${String(start + 1).slice(2)}`, invoices: sold, creditNotes: returned, net, months } satisfies Schemas['SalesTurnover'] }
  }

  function create(body: Schemas['SalesInvoiceCreate']) {
    const { customer, gstin, problems, lines, charges, preview } = compute(body)
    if (body.payment && body.billType !== 'cash') return refusal(400, 'payment-not-allowed', 'Only a cash bill takes a payment.')
    const challan = body.deliveryChallanId ? challans.find((c) => c.id === body.deliveryChallanId) : undefined
    if (body.deliveryChallanId && !challan) return refusal(404, 'not-found', 'Not found')
    if (challan) {
      if (challan.customerId && challan.customerId !== body.customerId) return refusal(422, 'challan-customer-mismatch', 'The challan was sent to another customer.')
      const wrong = body.lines.findIndex((line) => !challan.lines.some((l) => l.id === line.deliveryChallanLineId))
      if (wrong >= 0) return refusal(422, 'challan-line-mismatch', 'The line is not on the challan.', { lineIndex: wrong })
      const over = body.lines.findIndex((line) => line.quantity > (challanLineOf(line.deliveryChallanLineId)?.openQty ?? 0))
      if (over >= 0) return refusal(422, 'challan-quantity-exceeded', 'More than is still open on the challan.', { lineIndex: over, detail: `Only ${challanLineOf(body.lines[over]?.deliveryChallanLineId)?.openQty} are still open.` })
    }
    const problem = problems[0]
    if (problem) {
      const product = sellableProducts.find((p) => p.productId === body.lines[problem.requestLineIndex]?.productId)!
      return refusal(422, problem.code, 'The invoice was refused.', {
        lineIndex: problem.requestLineIndex,
        ...(problem.code === 'insufficient-stock'
          ? { itemName: product.name, available: problem.available, requested: body.lines[problem.requestLineIndex]?.quantity, unitCode: product.unitCode }
          : { mrp: problem.mrp }),
      })
    }
    const number = `INV/2627/${String(invoices.length + 1).padStart(5, '0')}`
    const buyerState = customer?.stateCode ?? COMPANY_STATE
    const invoice: Schemas['SalesInvoice'] = {
      id: invoiceId(invoices.length + 1),
      number,
      invoiceDate: body.invoiceDate ?? today(),
      billType: body.billType,
      invoiceType: preview.invoiceType,
      status: 'issued',
      customerId: customer?.id ?? null,
      buyerName: customer?.name ?? body.walkIn?.name ?? 'Cash customer',
      grandTotal: preview.grandTotal,
      dueDate: body.invoiceDate ?? today(),
      source: 'web',
      version: 1,
      seller: { name: 'Sunrise Foods', gstin: '24AAACC1206D1ZM', address: '7 Mill Road, Rajkot', stateCode: COMPANY_STATE, stateName: salesStates[COMPANY_STATE] },
      buyer: {
        name: customer?.name ?? body.walkIn?.name ?? 'Cash customer',
        gstin,
        mobile: customer?.mobile ?? body.walkIn?.mobile ?? null,
        email: customer?.email ?? null,
        stateCode: buyerState,
        stateName: salesStates[buyerState],
      },
      shipTo: body.shipTo ? { name: customer?.name ?? 'Cash customer', address: body.shipTo.address, stateCode: body.shipTo.stateCode, stateName: salesStates[body.shipTo.stateCode] } : null,
      placeOfSupplyStateCode: preview.placeOfSupplyStateCode,
      placeOfSupplyStateName: salesStates[preview.placeOfSupplyStateCode],
      supplyType: preview.supplyType,
      pricesIncludeTax: false,
      lines,
      charges,
      taxableTotal: preview.taxableTotal,
      cgstTotal: preview.cgstTotal,
      sgstTotal: preview.sgstTotal,
      igstTotal: preview.igstTotal,
      chargesTotal: preview.chargesTotal,
      roundOff: preview.roundOff,
      amountInWords: `Rupees ${preview.grandTotal} Only`,
      createdAt: new Date().toISOString(),
      ...(challan && { deliveryChallanId: challan.id }),
    }
    invoices.push(invoice)
    stamp(invoice.id)
    if (challan) {
      // The stock left with the challan: only the challan's counts move.
      for (const line of lines) {
        const sold = challanLineOf(line.deliveryChallanLineId)!
        sold.invoicedQty = round3(sold.invoicedQty + line.quantity)
      }
      challan.invoices.push({ salesInvoiceId: invoice.id, number })
      settle(challan)
    } else for (const line of lines) move(line.batchId, -line.quantity)
    // A cash bill is paid in full when it is made (OQ-80).
    if (body.billType === 'cash') {
      addReceipt(
        { customerId: customer?.id ?? null, customerName: customer?.name ?? null, salesInvoiceId: invoice.id, receivedOn: invoice.invoiceDate, amount: invoice.grandTotal, mode: body.payment?.mode ?? 'cash', reference: body.payment?.reference ?? null, note: null },
        [{ salesInvoiceId: invoice.id, amount: invoice.grandTotal }],
      )
    }
    return { status: 201, body: view(invoice) }
  }

  /** A challan is open until every sent unit is invoiced or returned. */
  function settle(challan: Schemas['DeliveryChallan']) {
    for (const line of challan.lines) line.openQty = round3(line.quantity - line.invoicedQty - line.returnedQty)
    challan.status = challan.lines.every((line) => line.openQty === 0) ? 'closed' : 'open'
    challan.version += 1
  }

  /** What an earlier credit note has already taken of one invoice line, so that the last return takes the remainder. */
  const reversedOf = (invoiceLineId: string) => {
    const sum = { taxable: 0, cgst: 0, sgst: 0, igst: 0 }
    for (const line of creditNotes.flatMap((n) => n.lines).filter((l) => l.salesInvoiceLineId === invoiceLineId)) {
      sum.taxable += line.taxable
      sum.cgst += line.tax.cgstAmount
      sum.sgst += line.tax.sgstAmount
      sum.igst += line.tax.igstAmount
    }
    return sum
  }

  function createCreditNote(body: Schemas['CreditNoteCreate']) {
    const invoice = invoices.find((i) => i.id === body.salesInvoiceId)
    if (!invoice) return refusal(404, 'not-found', 'Not found')
    if (invoice.status === 'cancelled') return refusal(422, 'invoice-cancelled', 'The invoice is cancelled.')
    if (body.noteDate && body.noteDate < invoice.invoiceDate) return refusal(400, 'validation-failed', 'Not valid', { errors: { noteDate: ['The date cannot be before the invoice date.'] } })
    const lines: Schemas['CreditNote']['lines'] = []
    for (const [lineIndex, request] of body.lines.entries()) {
      const sold = invoice.lines.find((l) => l.id === request.salesInvoiceLineId)
      if (!sold) return refusal(404, 'not-found', 'Not found')
      if (request.quantity > round3(sold.quantity - sold.returnedQty)) return refusal(422, 'return-exceeds-sold', 'More than was sold and not yet returned.', { lineIndex, detail: `Only ${round3(sold.quantity - sold.returnedQty)} can still be returned.` })
      // Pro rata of the stored amounts; the return of the last units takes what is left, so the notes add up to the line.
      const last = request.quantity === round3(sold.quantity - sold.returnedQty)
      const done = reversedOf(sold.id)
      const part = (whole: number, taken: number) => (last ? round2(whole - taken) : round2((whole * request.quantity) / sold.quantity))
      lines.push({
        salesInvoiceLineId: sold.id,
        itemName: sold.itemName,
        batchNumber: sold.batchNumber,
        quantity: request.quantity,
        restocked: request.restock ?? true,
        taxable: part(sold.taxable, done.taxable),
        tax: { ...sold.tax, cgstAmount: part(sold.tax.cgstAmount, done.cgst), sgstAmount: part(sold.tax.sgstAmount, done.sgst), igstAmount: part(sold.tax.igstAmount, done.igst) },
      })
    }
    const sum = (values: number[]) => round2(values.reduce((total, value) => total + value, 0))
    const totals = { taxableTotal: sum(lines.map((l) => l.taxable)), cgstTotal: sum(lines.map((l) => l.tax.cgstAmount)), sgstTotal: sum(lines.map((l) => l.tax.sgstAmount)), igstTotal: sum(lines.map((l) => l.tax.igstAmount)) }
    const exact = sum(Object.values(totals))
    const note: Schemas['CreditNote'] = {
      id: creditNoteId(creditNotes.length + 1),
      number: `CN/2627/${String(creditNotes.length + 1).padStart(5, '0')}`,
      salesInvoiceId: invoice.id,
      salesInvoiceNumber: invoice.number,
      customerId: invoice.customerId,
      buyerName: invoice.buyerName,
      invoiceType: invoice.invoiceType,
      noteDate: body.noteDate ?? today(),
      reason: body.reason,
      supplyType: invoice.supplyType,
      ...totals,
      roundOff: round2(Math.round(exact) - exact),
      grandTotal: Math.round(exact),
      lines,
    }
    creditNotes.push(note)
    stamp(note.id)
    for (const line of lines) {
      const sold = invoice.lines.find((l) => l.id === line.salesInvoiceLineId)!
      sold.returnedQty = round3(sold.returnedQty + line.quantity)
      // The same batch it was sold from.
      if (line.restocked) move(sold.batchId, line.quantity)
    }
    return { status: 201, body: note }
  }

  function createChallan(body: Schemas['DeliveryChallanCreate']) {
    const customer = body.customerId ? customers.find((c) => c.id === body.customerId) : undefined
    if (body.customerId && !customer) return refusal(404, 'not-found', 'Not found')
    if (customer && !customer.active) return refusal(422, 'customer-inactive', 'The customer is inactive.')
    if (!customer && !body.consigneeName?.trim()) return refusal(400, 'validation-failed', 'Not valid', { errors: { consigneeName: ['Enter the consignee name, or choose a customer.'] } })
    const number = `DC/2627/${String(challans.length + 1).padStart(5, '0')}`
    const taken: { batchId: string; quantity: number }[] = []
    const lines: Schemas['DeliveryChallanLine'][] = []
    for (const [lineIndex, request] of body.lines.entries()) {
      const product = sellableProducts.find((p) => p.productId === request.productId)
      if (!product) return refusal(404, 'not-found', 'Not found')
      // What earlier lines of this request already take is not there for this one.
      const batches = liveBatches(product.productId)
        .map((b) => ({ ...b, quantity: round3(b.quantity - taken.filter((t) => t.batchId === b.batchId).reduce((total, t) => total + t.quantity, 0)) }))
        .filter((b) => b.quantity > 0 && (!request.batchId || b.batchId === request.batchId))
      const available = round3(batches.reduce((total, b) => total + b.quantity, 0))
      if (request.quantity > available) return refusal(422, 'insufficient-stock', 'Not enough stock.', { lineIndex, itemName: product.name, available, requested: request.quantity, unitCode: product.unitCode })
      let left = request.quantity
      for (const batch of batches) {
        if (left <= 0) break
        const quantity = Math.min(left, batch.quantity)
        left = round3(left - quantity)
        taken.push({ batchId: batch.batchId, quantity })
        lines.push({
          id: challanLineId(challans.flatMap((c) => c.lines).length + lines.length + 1),
          productId: product.productId,
          itemName: product.name,
          unitCode: product.unitCode,
          batchId: batch.batchId,
          batchNumber: batch.batchNumber,
          expiryDate: batch.expiryDate,
          quantity,
          rate: batch.sellingPrice,
          invoicedQty: 0,
          returnedQty: 0,
          openQty: quantity,
        })
      }
    }
    for (const t of taken) move(t.batchId, -t.quantity)
    const address = customer && [customer.billingAddress?.line1, customer.billingAddress?.city, customer.billingAddress?.pincode].filter(Boolean).join(', ')
    const challan: Schemas['DeliveryChallan'] = {
      id: challanId(challans.length + 1),
      number,
      challanDate: body.challanDate ?? today(),
      purpose: body.purpose,
      customerId: customer?.id ?? null,
      consigneeName: customer?.name ?? body.consigneeName!.trim(),
      consigneeAddress: customer ? address || null : (body.consigneeAddress ?? null),
      status: 'open',
      valueTotal: round2(lines.reduce((total, l) => total + l.quantity * l.rate, 0)),
      notes: body.notes ?? null,
      lines,
      invoices: [],
      version: 1,
    }
    challans.push(challan)
    return { status: 201, body: challan }
  }

  function returnChallan(challan: Schemas['DeliveryChallan'], body: Schemas['ChallanReturnRequest']) {
    if (challan.status === 'closed') return refusal(422, 'challan-closed', 'The challan is closed.')
    for (const [lineIndex, request] of body.lines.entries()) {
      const line = challan.lines.find((l) => l.id === request.deliveryChallanLineId)
      if (!line) return refusal(404, 'not-found', 'Not found')
      if (request.quantity > line.openQty) return refusal(422, 'challan-quantity-exceeded', 'More than is still open.', { lineIndex, detail: `Only ${line.openQty} are still open.` })
    }
    for (const request of body.lines) {
      const line = challan.lines.find((l) => l.id === request.deliveryChallanLineId)!
      line.returnedQty = round3(line.returnedQty + request.quantity)
      // Back to the batch it left.
      move(line.batchId, request.quantity)
    }
    settle(challan)
    return { status: 200, body: challan }
  }

  function taxSummary(query: URLSearchParams) {
    const from = query.get('fromDate')
    const to = query.get('toDate')
    if (!from || !to) return refusal(400, 'validation-failed', 'Not valid', { errors: { fromDate: ['Enter both dates.'] } })
    if (from > to || (Date.parse(to) - Date.parse(from)) / 86_400_000 > 365) return refusal(400, 'validation-failed', 'The range is longer than 366 days.', { errors: { toDate: ['Choose a range of at most 366 days.'] } })
    type Amounts = Schemas['SalesTaxAmounts']
    type Net = Schemas['SalesTaxNet']
    const none = (): Amounts => ({ count: 0, taxable: 0, cgst: 0, sgst: 0, igst: 0, total: 0 })
    const noNet = (): Net => ({ taxable: 0, cgst: 0, sgst: 0, igst: 0, total: 0 })
    const add = (sum: Net & { count?: number }, taxable: number, cgst: number, sgst: number, igst: number, sign = 1) => {
      if (sum.count !== undefined) sum.count += sign
      sum.taxable = round2(sum.taxable + sign * taxable)
      sum.cgst = round2(sum.cgst + sign * cgst)
      sum.sgst = round2(sum.sgst + sign * sgst)
      sum.igst = round2(sum.igst + sign * igst)
      sum.total = round2(sum.total + sign * (taxable + cgst + sgst + igst))
    }
    const total = noNet()
    const rows = (['b2b', 'b2c'] as const).map((invoiceType) => {
      const row: Schemas['SalesTaxRow'] = { invoiceType, invoices: none(), creditNotes: none(), net: noNet() }
      for (const i of invoices.filter((x) => x.status === 'issued' && x.invoiceType === invoiceType && x.invoiceDate >= from && x.invoiceDate <= to)) {
        add(row.invoices, i.taxableTotal, i.cgstTotal, i.sgstTotal, i.igstTotal)
        add(row.net, i.taxableTotal, i.cgstTotal, i.sgstTotal, i.igstTotal)
        add(total, i.taxableTotal, i.cgstTotal, i.sgstTotal, i.igstTotal)
      }
      for (const n of creditNotes.filter((x) => x.invoiceType === invoiceType && x.noteDate >= from && x.noteDate <= to)) {
        add(row.creditNotes, n.taxableTotal, n.cgstTotal, n.sgstTotal, n.igstTotal)
        add(row.net, n.taxableTotal, n.cgstTotal, n.sgstTotal, n.igstTotal, -1)
        add(total, n.taxableTotal, n.cgstTotal, n.sgstTotal, n.igstTotal, -1)
      }
      return row
    })
    const cancelledCount = invoices.filter((i) => i.status === 'cancelled' && i.invoiceDate >= from && i.invoiceDate <= to).length
    return { status: 200, body: { fromDate: from, toDate: to, rows, total, cancelledCount } satisfies Schemas['SalesTaxSummary'] }
  }

  /** A new link of an invoice; its token is answered once and not kept. */
  function share(salesInvoiceId: string, channel: Schemas['InvoiceShareLink']['channel'], recipient: string | null, days = 30) {
    const id = uuid(76, links.length + 1)
    const createdAt = new Date()
    const link = { id, channel, recipient, createdAt: createdAt.toISOString(), expiresAt: new Date(createdAt.getTime() + days * 86_400_000).toISOString(), openCount: 0 }
    links.unshift({ ...link, salesInvoiceId })
    return link
  }

  /** PDF, share links and email of one invoice (TS-031). */
  function documents(method: string, invoice: Schemas['SalesInvoice'], action: string, linkId: string | undefined, query: URLSearchParams, body: unknown) {
    if (action === 'pdf') return { status: 200, body: `%PDF-1.4 ${query.get('format') ?? 'company'}`, contentType: 'application/pdf' }
    if (action === 'share-links') {
      if (method === 'GET') return { status: 200, body: page(links.filter((l) => l.salesInvoiceId === invoice.id), query) }
      if (method === 'DELETE') {
        const link = links.find((l) => l.id === linkId && l.salesInvoiceId === invoice.id)
        if (!link) return refusal(404, 'not-found', 'Not found')
        link.revokedAt ??= new Date().toISOString()
        return { status: 204, body: undefined }
      }
      const { channel, mobile, expiresInDays } = body as Schemas['InvoiceShareLinkCreate']
      const digits = (mobile ?? invoice.buyer.mobile ?? '').replace(/^\+91/, '')
      const link = share(invoice.id, channel, channel !== 'link' && digits ? `******${digits.slice(-4)}` : null, expiresInDays)
      const url = `https://api.example.test/v1/shared/invoices/${'t'.repeat(40)}${String(links.length).padStart(3, '0')}`
      const message = `Invoice ${invoice.number} from ${invoice.seller.name}. View or download: ${url}`
      const created: Schemas['InvoiceShareLinkCreated'] = {
        ...link,
        url,
        message,
        whatsappUrl: `https://wa.me/${digits && `91${digits}`}?text=${encodeURIComponent(message)}`,
        smsUri: `sms:${digits && `+91${digits}`}?body=${encodeURIComponent(message)}`,
      }
      return { status: 201, body: created }
    }
    const { to } = body as Schemas['InvoiceEmailRequest']
    const link = share(invoice.id, 'email', `${(to ?? '').slice(0, 1)}***@${(to ?? '').split('@')[1] ?? ''}`)
    return { status: 202, body: { shareLink: link, sent: true } satisfies Schemas['InvoiceEmailResult'] }
  }

  /** `path` is what follows `/v1/`; undefined when the mock does not serve it. */
  function handle(method: string, path: string, query: URLSearchParams, body: unknown, key: string | null): { status: number; body: unknown; contentType?: string } | undefined {
    const call = `${method} ${path}`
    const [resource, id, action, linkId] = path.split('/')
    const q = query.get('q')?.toLowerCase() ?? ''
    if (call === 'GET customers') {
      const type = query.get('customerType')
      const active = query.get('active') !== 'false'
      return { status: 200, body: page(customers.filter((c) => c.active === active && (!type || c.customerType === type) && (c.name.toLowerCase().includes(q) || (c.mobile ?? '').includes(q))).map(withBalance), query) }
    }
    if (call === 'POST customers') {
      const customer: Schemas['Customer'] = { ...(body as Schemas['CustomerWrite']), id: customerId(customers.length + 1), stateCode: (body as Schemas['CustomerWrite']).stateCode ?? COMPANY_STATE, active: true, version: 1 }
      customers.push(customer)
      return { status: 201, body: customer }
    }
    if (resource === 'customers' && id) {
      const customer = customers.find((c) => c.id === id)
      if (!customer) return refusal(404, 'not-found', 'Not found')
      if (action === 'ledger') return ledger(customer, query)
      if (method === 'PUT') Object.assign(customer, body as Schemas['CustomerUpdate'], { version: customer.version + 1 })
      return { status: 200, body: withBalance(customer) }
    }
    if (call === 'GET sales/tax-summary') return taxSummary(query)
    if (call === 'GET credit-notes') {
      const rows = creditNotes.filter((n) => (!query.get('salesInvoiceId') || n.salesInvoiceId === query.get('salesInvoiceId')) && (!query.get('customerId') || n.customerId === query.get('customerId')) && (!query.get('invoiceType') || n.invoiceType === query.get('invoiceType')))
      return { status: 200, body: page([...rows].reverse(), query) }
    }
    if (call === 'POST credit-notes') {
      const saved = key ? creditNotes.find((n) => n.id === noteKeys.get(key)) : undefined
      if (saved) return { status: 201, body: saved }
      const answer = createCreditNote(body as Schemas['CreditNoteCreate'])
      if (key && answer.status === 201) noteKeys.set(key, (answer.body as Schemas['CreditNote']).id)
      return answer
    }
    if (resource === 'credit-notes' && id) {
      const note = creditNotes.find((n) => n.id === id)
      if (!note) return refusal(404, 'not-found', 'Not found')
      if (action === 'pdf') return { status: 200, body: `%PDF-1.4 credit note ${query.get('format') ?? 'company'}`, contentType: 'application/pdf' }
      return { status: 200, body: note }
    }
    if (call === 'GET delivery-challans') {
      const state = query.get('status')
      const rows = challans.filter((c) => (!state || state === 'all' || c.status === state) && (!query.get('purpose') || c.purpose === query.get('purpose')) && `${c.number} ${c.consigneeName}`.toLowerCase().includes(q))
      return { status: 200, body: page([...rows].reverse(), query) }
    }
    if (call === 'POST delivery-challans') {
      const saved = key ? challans.find((c) => c.id === challanKeys.get(key)) : undefined
      if (saved) return { status: 201, body: saved }
      const answer = createChallan(body as Schemas['DeliveryChallanCreate'])
      if (key && answer.status === 201) challanKeys.set(key, (answer.body as Schemas['DeliveryChallan']).id)
      return answer
    }
    if (resource === 'delivery-challans' && id) {
      const challan = challans.find((c) => c.id === id)
      if (!challan) return refusal(404, 'not-found', 'Not found')
      if (action === 'pdf') return { status: 200, body: `%PDF-1.4 delivery challan ${query.get('format') ?? 'company'}`, contentType: 'application/pdf' }
      if (action === 'returns') {
        const saved = key ? returnKeys.get(key) : undefined
        if (saved) return { status: 200, body: challan }
        const answer = returnChallan(challan, body as Schemas['ChallanReturnRequest'])
        if (key && answer.status === 200) returnKeys.set(key, challan.id)
        return answer
      }
      return { status: 200, body: challan }
    }
    if (call === 'GET sales/turnover') return turnover()
    if (call === 'GET receivables/ageing') return ageing(query)
    if (call === 'GET customer-receipts') {
      const unallocatedOnly = query.get('unallocatedOnly') === 'true'
      const rows = receipts.filter((r) => (!query.get('customerId') || r.customerId === query.get('customerId')) && (!query.get('salesInvoiceId') || r.allocations.some((a) => a.salesInvoiceId === query.get('salesInvoiceId'))) && (!unallocatedOnly || r.unallocatedAmount > 0))
      return { status: 200, body: page([...rows].reverse(), query) }
    }
    if (call === 'POST customer-receipts') {
      const saved = key ? receipts.find((r) => r.id === receiptKeys.get(key)) : undefined
      if (saved) return { status: 201, body: saved }
      const answer = createReceipt(body as Schemas['CustomerReceiptCreate'])
      if (key && answer.status === 201) receiptKeys.set(key, (answer.body as Schemas['CustomerReceipt']).id)
      return answer
    }
    if (resource === 'customer-receipts' && id) {
      const receipt = receipts.find((r) => r.id === id)
      if (!receipt) return refusal(404, 'not-found', 'Not found')
      if (action === 'allocations') return allocateReceipt(receipt, (body as Schemas['ReceiptAllocationRequest']).allocations)
      return { status: 200, body: receipt }
    }
    if (call === 'GET sales/products') {
      const live_ = sellableProducts.map((p) => {
        const batches = liveBatches(p.productId)
        return { ...p, sellableQty: round3(batches.reduce((sum, b) => sum + b.quantity, 0)), firstBatch: batches[0] ?? null }
      })
      return { status: 200, body: page(live_.filter((p) => p.barcode === q || p.name.toLowerCase().includes(q) || (p.sku ?? '').toLowerCase().includes(q)), query) }
    }
    if (method === 'GET' && path.startsWith('sales/products/') && path.endsWith('/batches')) {
      const product = sellableProducts.find((p) => p.stockItemId === path.split('/')[2])
      return product ? { status: 200, body: page(liveBatches(product.productId), query) } : refusal(404, 'not-found', 'Not found')
    }
    if (call === 'POST sales-invoices/preview') return { status: 200, body: compute(body as Schemas['SalesInvoiceCreate']).preview }
    if (call === 'POST sales-invoices') {
      const saved = key ? invoices.find((invoice) => invoice.id === keys.get(key)) : undefined
      if (saved) return { status: 201, body: saved }
      const answer = create(body as Schemas['SalesInvoiceCreate'])
      if (key && answer.status === 201) keys.set(key, (answer.body as Schemas['SalesInvoice']).id)
      return answer
    }
    if (call === 'GET sales-invoices') {
      const is = (name: 'status' | 'billType' | 'invoiceType' | 'customerId', value: unknown) => !query.get(name) || query.get(name) === 'all' || query.get(name) === value
      const state = query.get('status')
      const rows = invoices.filter(
        (i) => (state === 'open' ? i.status === 'issued' && outstandingOf(i) > 0 : state === 'paid' ? i.status === 'issued' && outstandingOf(i) === 0 : is('status', i.status)) && is('billType', i.billType) && is('invoiceType', i.invoiceType) && is('customerId', i.customerId) && `${i.number} ${i.buyerName}`.toLowerCase().includes(q),
      )
      return { status: 200, body: page([...rows].reverse().map(view), query) }
    }
    if (resource === 'sales-invoices' && id) {
      const invoice = invoices.find((i) => i.id === id)
      if (!invoice) return refusal(404, 'not-found', 'Not found')
      if (!action) return { status: 200, body: view(invoice) }
      if (action !== 'cancel') return documents(method, invoice, action, linkId, query, body)
      const { reason, version } = body as Schemas['CancelSalesInvoice']
      if (version !== invoice.version) return refusal(409, 'conflict-version', 'Changed by someone else')
      // The automatic receipt of a cash bill does not count: cancelling the bill voids it.
      const own = live().filter((r) => r.salesInvoiceId === invoice.id)
      if (allocatedTo(invoice.id) > own.reduce((sum, r) => sum + r.amount, 0)) return refusal(422, 'invoice-not-cancellable', 'Cannot cancel', { detail: 'A payment is set against it.' })
      if (invoice.deliveryChallanId) return refusal(422, 'invoice-not-cancellable', 'Cannot cancel', { detail: 'An invoice from a delivery challan cannot be cancelled; raise a credit note.' })
      if (notesOf(invoice.id).length > 0) return refusal(422, 'invoice-not-cancellable', 'Cannot cancel', { detail: 'Goods were returned against it.' })
      if (invoice.status !== 'issued' || invoice.invoiceDate !== today()) return refusal(422, 'invoice-not-cancellable', 'Cannot cancel', { detail: 'An invoice can be cancelled only on its own date.' })
      for (const r of own) r.status = 'void'
      if (!invoice.deliveryChallanId) for (const line of invoice.lines) move(line.batchId, line.quantity)
      Object.assign(invoice, { status: 'cancelled', cancelReason: reason, cancelledAt: new Date().toISOString(), version: version + 1 })
      return { status: 200, body: view(invoice) }
    }
    return undefined
  }

  return { handle, customers, invoices, receipts, creditNotes, challans, onHand }
}
