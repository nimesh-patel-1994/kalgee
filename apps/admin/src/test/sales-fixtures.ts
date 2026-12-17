// Dummy data and a small stand-in of the WB-2.2.1 operations (customers, sellable products, invoice preview, create,
// reads and cancel), typed by the contract. Used by the unit tests (MSW) and by the mocked browser journeys.
import type { components } from '../api/schema.ts'

type Schemas = components['schemas']
type Line = Schemas['SalesInvoiceLine']

const uuid = (group: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f${String(group).padStart(2, '0')}${String(n).padStart(4, '0')}`
export const customerId = (n: number) => uuid(70, n)
export const productId = (n: number) => uuid(71, n)
export const invoiceId = (n: number) => uuid(74, n)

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
  const links: (Schemas['InvoiceShareLink'] & { salesInvoiceId: string })[] = []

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
      const product = sellableProducts.find((p) => p.productId === request.productId)!
      const batches = (batchesOf[product.productId] ?? []).filter((b) => !request.batchId || b.batchId === request.batchId)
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

  function create(body: Schemas['SalesInvoiceCreate']) {
    const { customer, gstin, problems, lines, charges, preview } = compute(body)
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
    }
    invoices.push(invoice)
    return { status: 201, body: invoice }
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
      return { status: 200, body: page(customers.filter((c) => c.active === active && (!type || c.customerType === type) && (c.name.toLowerCase().includes(q) || (c.mobile ?? '').includes(q))), query) }
    }
    if (call === 'POST customers') {
      const customer: Schemas['Customer'] = { ...(body as Schemas['CustomerWrite']), id: customerId(customers.length + 1), stateCode: (body as Schemas['CustomerWrite']).stateCode ?? COMPANY_STATE, active: true, version: 1 }
      customers.push(customer)
      return { status: 201, body: customer }
    }
    if (resource === 'customers' && id) {
      const customer = customers.find((c) => c.id === id)
      if (!customer) return refusal(404, 'not-found', 'Not found')
      if (method === 'PUT') Object.assign(customer, body as Schemas['CustomerUpdate'], { version: customer.version + 1 })
      return { status: 200, body: customer }
    }
    if (call === 'GET sales/products') {
      return { status: 200, body: page(sellableProducts.filter((p) => p.barcode === q || p.name.toLowerCase().includes(q) || (p.sku ?? '').toLowerCase().includes(q)), query) }
    }
    if (method === 'GET' && path.startsWith('sales/products/') && path.endsWith('/batches')) {
      const product = sellableProducts.find((p) => p.stockItemId === path.split('/')[2])
      return product ? { status: 200, body: page(batchesOf[product.productId] ?? [], query) } : refusal(404, 'not-found', 'Not found')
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
      const rows = invoices.filter(
        (i) => is('status', i.status) && is('billType', i.billType) && is('invoiceType', i.invoiceType) && is('customerId', i.customerId) && `${i.number} ${i.buyerName}`.toLowerCase().includes(q),
      )
      return { status: 200, body: page([...rows].reverse(), query) }
    }
    if (resource === 'sales-invoices' && id) {
      const invoice = invoices.find((i) => i.id === id)
      if (!invoice) return refusal(404, 'not-found', 'Not found')
      if (!action) return { status: 200, body: invoice }
      if (action !== 'cancel') return documents(method, invoice, action, linkId, query, body)
      const { reason, version } = body as Schemas['CancelSalesInvoice']
      if (version !== invoice.version) return refusal(409, 'conflict-version', 'Changed by someone else')
      if (invoice.status !== 'issued' || invoice.invoiceDate !== today()) return refusal(422, 'invoice-not-cancellable', 'Cannot cancel', { detail: 'An invoice can be cancelled only on its own date.' })
      Object.assign(invoice, { status: 'cancelled', cancelReason: reason, cancelledAt: new Date().toISOString(), version: version + 1 })
      return { status: 200, body: invoice }
    }
    return undefined
  }

  return { handle, customers, invoices }
}
