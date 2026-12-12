// Dummy data and the server rules of the WB-1.4.3 masters and alerts, on top of the stock server of `stock-fixtures.ts`, typed by
// the contract. Used by the unit tests (MSW) and by the mocked browser journeys, so it imports types only.
import type { components } from '../api/schema.ts'
import { unitId } from './company-setup-fixtures.ts'
import { supplierId, suppliers } from './masters-fixtures.ts'
import { productId } from './products-fixtures.ts'
import { stockItemId, stockServer, type StockAnswer, type StockCaller } from './stock-fixtures.ts'

type Schemas = components['schemas']
type Alert = Schemas['StockAlert']

const id = (kind: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-${String(kind).padStart(4, '0')}${String(n).padStart(8, '0')}`
const KG = unitId(3)
const PCS = unitId(4)
/** The units of `company-setup-fixtures.ts` the stock masters use. */
const UNITS: Record<string, { code: string; decimals: number }> = { [KG]: { code: 'kg', decimals: 3 }, [PCS]: { code: 'pcs', decimals: 0 } }
const PRODUCT = { id: productId(1), name: 'Masala Mix 200 g' }
const HOUR = 3_600_000

export const rawMaterialId = (n: number) => id(60, n)
export const labelId = (n: number) => id(62, n)
export const alertId = (n: number) => id(63, n)

const rawMaterials = (): Schemas['RawMaterial'][] => [
  { id: rawMaterialId(1), code: 'RM-TUR', name: 'Turmeric powder', unitId: KG, unitCode: 'kg', categoryId: null, categoryName: null, defaultSupplierId: supplierId(1), defaultSupplierName: suppliers()[0].name, standardPrice: 220, active: true, stockItemId: stockItemId(10), onHandQty: 0, unitLocked: true, version: 1 },
]

const packingItems = (): Schemas['PackingItem'][] => [
  { id: id(61, 1), name: 'Pouch 200 g', kind: 'pouch', unitId: PCS, unitCode: 'pcs', price: 1.5, active: true, stockItemId: stockItemId(11), onHandQty: 0, unitLocked: true, version: 1 },
]

const labels = (): Schemas['Label'][] => [
  { id: labelId(1), name: 'Masala Mix front label', productId: PRODUCT.id, productName: PRODUCT.name, size: '50 x 25 mm', language: 'English', unitId: PCS, unitCode: 'pcs', price: 0.4, designFileId: null, designFile: null, active: true, stockItemId: stockItemId(12), onHandQty: 0, unitLocked: true, version: 1 },
]

type Master = { id: string; name: string; unitId: string; stockItemId: string; onHandQty: number; unitCode: string; version: number; code?: string; unitLocked?: boolean }

const refuse = (status: number, code: string, title: string, extra: Record<string, unknown> = {}): StockAnswer => ({
  status,
  body: { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-stock-2', ...extra },
})
const forbidden = () => refuse(403, 'forbidden', 'You do not have access.')
const notFound = () => refuse(404, 'not-found', 'Not found')

function pageOf<T>(query: URLSearchParams, items: T[]) {
  const page = Number(query.get('page') ?? 1)
  const pageSize = Number(query.get('pageSize') ?? 25)
  return { page, pageSize, totalCount: items.length, hasNextPage: page * pageSize < items.length, items: items.slice((page - 1) * pageSize, page * pageSize) }
}

export function stockMastersServer({ now = () => Date.now() }: { now?: () => number } = {}) {
  const stock = stockServer({ now })
  const state = {
    ...stock.state,
    rawMaterials: rawMaterials(),
    packingItems: packingItems(),
    labels: labels(),
    alerts: [] as Alert[],
    files: [] as Schemas['FileRef'][],
  }
  let sequence = 200

  /** The daily job of TS-019: one open low-stock alert per item, one expiry alert per batch and threshold, ever. */
  function runAlertJob() {
    const raise = (alert: Pick<Alert, 'kind' | 'stockItemId' | 'itemType' | 'itemName'> & Partial<Alert>) =>
      state.alerts.unshift({ id: alertId(state.alerts.length + 1), status: 'open', raisedAt: new Date(now()).toISOString(), acknowledgedAt: null, acknowledgedByName: null, resolvedAt: null, ...alert })
    for (const item of state.items) {
      const about = { stockItemId: item.id, itemType: item.itemType, itemName: item.name }
      const open = state.alerts.find((a) => a.kind === 'low-stock' && a.stockItemId === item.id && a.status !== 'resolved')
      const low = item.minStockQty > 0 && item.onHandQty < item.minStockQty
      if (low && !open) raise({ ...about, kind: 'low-stock', onHandQty: item.onHandQty, minStockQty: item.minStockQty })
      if (!low && open) Object.assign(open, { status: 'resolved', resolvedAt: new Date(now()).toISOString() })
      for (const holding of item.holdings) {
        if (!holding.expiryDate || holding.quantity <= 0) continue
        const days = Math.floor((Date.parse(holding.expiryDate) - now()) / (24 * HOUR)) + 1
        const threshold = days < 0 ? 0 : [7, 15, 30].find((limit) => days <= limit)
        if (threshold === undefined || state.alerts.some((a) => a.holdingId === holding.id && a.thresholdDays === threshold)) continue
        raise({ ...about, kind: 'expiry', holdingId: holding.id, holdingNumber: holding.number, expiryDate: holding.expiryDate, thresholdDays: threshold })
      }
    }
  }

  const stored = <T extends Master>(row: T): T => ({ ...row, onHandQty: state.items.find((s) => s.id === row.stockItemId)?.onHandQty ?? 0 })

  /** List, create and change of one master. */
  function master<T extends Master>(
    method: string,
    rows: T[],
    itemId: string | undefined,
    query: URLSearchParams,
    body: unknown,
    rules: { module: string; type: Schemas['StockItemType']; kind: number; taken: (a: T, b: T) => string | undefined; extra: (write: T) => Partial<T> },
    caller: StockCaller,
  ): StockAnswer {
    const action = method === 'GET' ? 'view' : method === 'POST' ? 'create' : 'edit'
    if (!caller.can(rules.module, action)) return forbidden()
    if (method === 'GET') {
      const q = (query.get('q') ?? '').toLowerCase()
      const found = rows.filter((row) => !q || row.name.toLowerCase().includes(q) || (row.code ?? '').toLowerCase().startsWith(q))
      found.sort((a, b) => (a.code ?? a.name).localeCompare(b.code ?? b.name))
      return { status: 200, body: pageOf(query, found.map(stored)) }
    }
    const current = rows.find((row) => row.id === itemId)
    if (itemId && !current) return notFound()
    const write = body as T
    if (current && write.version !== current.version) return refuse(409, 'conflict-version', 'The record was changed by someone else.')
    const unit = UNITS[write.unitId]
    if (!unit) return notFound()
    const draft = { ...write, id: current?.id ?? '' } as T
    for (const other of rows) {
      const code = other !== current && rules.taken(other, draft)
      if (code) return refuse(409, code, 'Taken')
    }
    const n = ++sequence
    const saved = {
      ...current,
      ...write,
      ...rules.extra(write),
      unitCode: unit.code,
      id: current?.id ?? id(rules.kind, n),
      stockItemId: current?.stockItemId ?? id(52, n),
      onHandQty: 0,
      unitLocked: current?.unitLocked ?? false,
      version: (current?.version ?? 0) + 1,
    } as T
    if (current) rows[rows.indexOf(current)] = saved
    else rows.push(saved)
    const item = state.items.find((s) => s.id === saved.stockItemId)
    if (item) item.name = saved.name
    else {
      state.items.push({ id: saved.stockItemId, itemType: rules.type, refId: saved.id, name: saved.name, code: saved.code ?? null, unitCode: unit.code, unitDecimals: unit.decimals, holdingKind: 'lot', onHandQty: 0, minStockQty: 0, reorderQty: 0, belowMinimum: false, nearestExpiry: null, holdingCount: 0, version: 1, holdings: [] })
    }
    return { status: current ? 200 : 201, body: stored(saved) }
  }

  function priceHistory(material: Schemas['RawMaterial'], query: URLSearchParams): Schemas['PriceHistory'] {
    const entries = state.receipts.filter((r) => r.stockItemId === material.stockItemId)
    const totalQuantity = entries.reduce((sum, e) => sum + e.quantity, 0)
    return {
      ...pageOf(query, entries.map(({ stockItemId: _, ...entry }) => (void _, entry))),
      latestPrice: entries[0]?.unitPrice ?? null,
      averagePrice: totalQuantity ? Math.round((entries.reduce((sum, e) => sum + e.unitPrice * e.quantity, 0) / totalQuantity) * 10_000) / 10_000 : null,
      totalQuantity,
    }
  }

  /** Records an uploaded design file (the transports read the multipart body, which this server does not). */
  function addFile(contentType: string, originalName: string): StockAnswer {
    const file = { id: id(64, ++sequence), purpose: 'label-design', contentType, sizeBytes: 2048, originalName }
    state.files.push(file)
    return { status: 201, body: file }
  }

  function handle(method: string, path: string, query: URLSearchParams, body: unknown, caller: StockCaller, key: string | null): StockAnswer | undefined {
    const [area, itemId, part] = path.split('/')
    if (area === 'raw-materials') {
      if (part === 'price-history') {
        const material = state.rawMaterials.find((m) => m.id === itemId)
        if (!caller.can('raw_materials', 'view')) return forbidden()
        return material ? { status: 200, body: priceHistory(material, query) } : notFound()
      }
      return master<Schemas['RawMaterial']>(method, state.rawMaterials, itemId, query, body, {
        module: 'raw_materials',
        type: 'raw-material',
        kind: 60,
        taken: (a, b) => (a.code.toLowerCase() === b.code.toLowerCase() ? 'code-taken' : undefined),
        extra: (write) => ({ defaultSupplierName: suppliers().find((s) => s.id === write.defaultSupplierId)?.name ?? null }),
      }, caller)
    }
    if (area === 'packing-items') {
      return master<Schemas['PackingItem']>(method, state.packingItems, itemId, query, body, {
        module: 'packing_items',
        type: 'packing',
        kind: 61,
        taken: (a, b) => (a.name.toLowerCase() === b.name.toLowerCase() ? 'name-taken' : undefined),
        extra: () => ({}),
      }, caller)
    }
    if (area === 'labels') {
      const same = (a: Schemas['Label'], b: Schemas['Label']) => a.productId === b.productId && a.size.toLowerCase() === b.size.toLowerCase() && a.language.toLowerCase() === b.language.toLowerCase()
      return master<Schemas['Label']>(method, state.labels, itemId, query, body, {
        module: 'labels',
        type: 'label',
        kind: 62,
        taken: (a, b) => (same(a, b) ? 'label-exists' : undefined),
        extra: (write) => ({ productName: write.productId === PRODUCT.id ? PRODUCT.name : 'Product', designFile: state.files.find((f) => f.id === write.designFileId) ?? null }),
      }, caller)
    }
    if (area === 'alerts') {
      if (!caller.can('alerts', method === 'GET' ? 'view' : 'edit')) return forbidden()
      if (method === 'POST') {
        const alert = state.alerts.find((a) => a.id === itemId)
        if (!alert) return notFound()
        alert.acknowledgedAt ??= new Date(now()).toISOString()
        alert.acknowledgedByName ??= caller.name
        if (alert.status === 'open') alert.status = 'acknowledged'
        return { status: 200, body: alert }
      }
      const status = query.get('status') ?? 'open'
      const found = state.alerts.filter(
        (a) =>
          (status === 'all' || (status === 'open' ? a.status !== 'resolved' : a.status === status)) &&
          (!query.get('kind') || a.kind === query.get('kind')) &&
          (!query.get('itemType') || a.itemType === query.get('itemType')),
      )
      return { status: 200, body: pageOf(query, found) }
    }
    return stock.handle(method, path, query, body, caller, key)
  }

  runAlertJob()
  return { state, handle, runAlertJob, addFile }
}
