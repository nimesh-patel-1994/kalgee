// Dummy data and the server rules of the WB-1.4.2 operations (stock on hand, ledger, FEFO preview, opening stock, adjustments,
// approvals) and the WB-1.4.3 stock postings and reads (stock-in, wastage, thresholds), typed by the contract. Used by the unit tests (MSW) and by the mocked browser journeys, so it imports types only.
import type { components } from '../api/schema.ts'
import { supplierId, suppliers } from './masters-fixtures.ts'

type Schemas = components['schemas']
/** The fields every item of the mock has. */
type StockItem = Schemas['StockItemDetail'] & Required<Pick<Schemas['StockItemSummary'], 'itemType' | 'name' | 'unitCode' | 'unitDecimals' | 'holdingKind' | 'onHandQty' | 'minStockQty' | 'version'>>
type Holding = Schemas['StockHolding']
type Movement = Schemas['StockMovement']
type Adjustment = Schemas['StockAdjustment']
type Approval = Schemas['ApprovalRequest']

/** The ids the product fixtures give their stock items (`stockItemId` of product n). */
export const stockItemId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f52${String(n).padStart(2, '0')}`
const id = (kind: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-${String(kind).padStart(4, '0')}${String(n).padStart(8, '0')}`
export const holdingId = (n: number) => id(53, n)
export const approvalId = (n: number) => id(56, n)

/** Above this value an adjustment by staff waits for the Company Admin (the server's default, OQ-47). */
export const APPROVAL_VALUE = 5000
const HOUR = 3_600_000

const item = (n: number, over: Partial<StockItem>): StockItem => ({
  id: stockItemId(n),
  itemType: 'finished-good',
  refId: id(50, n),
  name: 'Item',
  code: null,
  unitCode: 'pcs',
  unitDecimals: 0,
  holdingKind: 'batch',
  onHandQty: 0,
  minStockQty: 0,
  reorderQty: 0,
  belowMinimum: false,
  nearestExpiry: null,
  holdingCount: 0,
  version: 1,
  holdings: [],
  ...over,
})

const batch = (n: number, over: Partial<Holding>): Holding => ({
  id: holdingId(n),
  kind: 'batch',
  number: `B-${n}`,
  quantity: 0,
  unitCost: 0,
  sellingPrice: null,
  mrp: null,
  manufacturedOn: null,
  expiryDate: null,
  receivedAt: '2026-11-01T08:00:00Z',
  supplierId: null,
  supplierName: null,
  status: 'available',
  ...over,
})

/**
 * Masala Mix with two batches (10 Jan before 20 Jan, AC REQ-033) and an empty one; the hamper without stock (opening allowed);
 * turmeric in kg (3 decimals) below its minimum with lots from a supplier; a pouch and a label with one lot each.
 */
export function stockItems(): StockItem[] {
  return [
    item(1, {
      name: 'Masala Mix 200 g',
      code: 'MM-200',
      onHandQty: 120,
      minStockQty: 20,
      holdings: [
        batch(2, { number: 'B-261115-1', quantity: 80, unitCost: 62, sellingPrice: 95, mrp: 100, manufacturedOn: '2026-11-15', expiryDate: '2027-01-20', receivedAt: '2026-11-15T08:00:00Z' }),
        batch(1, { number: 'B-261101-1', quantity: 40, unitCost: 60, sellingPrice: 95, mrp: 100, manufacturedOn: '2026-11-01', expiryDate: '2027-01-10', receivedAt: '2026-11-01T08:00:00Z' }),
        batch(3, { number: 'B-261020-1', quantity: 0, unitCost: 58, sellingPrice: 90, mrp: 100, manufacturedOn: '2026-10-20', expiryDate: '2026-12-31', receivedAt: '2026-10-20T08:00:00Z' }),
      ],
    }),
    item(2, { name: 'Festive hamper of assorted dry fruits and sweets in a large gift box', code: 'FH-LARGE' }),
    item(10, {
      itemType: 'raw-material',
      name: 'Turmeric powder',
      code: 'RM-TUR',
      unitCode: 'kg',
      unitDecimals: 3,
      holdingKind: 'lot',
      onHandQty: 4.5,
      minStockQty: 10,
      holdings: [
        batch(10, { kind: 'lot', number: 'L-261120-1', quantity: 4.5, unitCost: 210.5, expiryDate: '2027-06-30', supplierId: supplierId(1), supplierName: suppliers()[0].name, receivedAt: '2026-11-20T08:00:00Z' }),
      ],
    }),
    item(11, { itemType: 'packing', name: 'Pouch 200 g', unitCode: 'pcs', holdingKind: 'lot', onHandQty: 500, holdings: [batch(11, { kind: 'lot', number: 'L-261110-1', quantity: 500, unitCost: 1.2 })] }),
    item(12, { itemType: 'label', name: 'Masala Mix front label', unitCode: 'pcs', holdingKind: 'lot', onHandQty: 1000, holdings: [batch(12, { kind: 'lot', number: 'L-261110-2', quantity: 1000, unitCost: 0.4 })] }),
  ]
}

/** The ledger of Masala Mix: two opening movements, then 28 adjustments over the last days, newest first when listed. */
function startMovements(items: StockItem[], now: number): Movement[] {
  const masala = items[0]
  const list: Movement[] = []
  let balance = 0
  const add = (hours: number, source: Schemas['MovementSource'], quantity: number, holding: Holding, reason: string | null) => {
    balance += quantity
    list.push({
      id: id(54, list.length + 1),
      occurredAt: new Date(now - hours * HOUR).toISOString(),
      source,
      quantity,
      balanceAfter: balance,
      holdingId: holding.id,
      holdingNumber: holding.number,
      unitCost: holding.unitCost,
      reason,
      sourceType: source === 'adjustment' ? 'stock-adjustment' : null,
      sourceId: null,
      createdByName: 'Asha Verma',
    })
  }
  const [later, earlier] = masala.holdings
  add(240, 'opening', 40, earlier, null)
  add(239, 'opening', 80, later, null)
  for (let n = 0; n < 28; n++) add(200 - n * 6, 'adjustment', n % 2 === 0 ? -1 : 1, later, n % 2 === 0 ? 'Damaged pouch' : 'Found in store room')
  // A movement older than the default 30 days, outside the first view.
  list.push({ ...list[0], id: id(54, 99), occurredAt: new Date(now - 45 * 24 * HOUR).toISOString(), reason: 'Old count' })
  return list.map((movement) => ({ ...movement, stockItemId: masala.id }) as Movement & { stockItemId: string })
}

export interface StockCaller {
  can: (module: string, action: Schemas['Action']) => boolean
  /** The Company Admin, or the Super Admin acting as the company: may decide approvals and posts at any value. */
  companyAdmin: boolean
  name: string
}

export interface StockAnswer {
  status: number
  body?: unknown
}

const refuse = (status: number, code: string, title: string, extra: Record<string, unknown> = {}): StockAnswer => ({
  status,
  body: { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-stock-1', ...extra },
})
const invalid = (errors: Record<string, string[]>) => refuse(400, 'validation-failed', 'Not valid', { errors })
const forbidden = () => refuse(403, 'forbidden', 'You do not have access.')
const notFound = () => refuse(404, 'not-found', 'Not found')

function pageOf<T>(query: URLSearchParams, items: T[]) {
  const page = Number(query.get('page') ?? 1)
  const pageSize = Number(query.get('pageSize') ?? 25)
  return { page, pageSize, totalCount: items.length, hasNextPage: page * pageSize < items.length, items: items.slice((page - 1) * pageSize, page * pageSize) }
}

/** FEFO order: expiry first (none last), then received, then id (TS-017). */
const fefo = (a: Holding, b: Holding) =>
  (a.expiryDate ?? '9999').localeCompare(b.expiryDate ?? '9999') || a.receivedAt.localeCompare(b.receivedAt) || a.id.localeCompare(b.id)

const daysTo = (date: string | null | undefined, now: number) => (date ? Math.floor((Date.parse(date) - Date.parse(new Date(now).toISOString().slice(0, 10))) / (24 * HOUR)) : null)

/** The FefoAllocator of TS-017: the lines, or a shortfall with what is available. */
function allocate(holdings: Holding[], quantity: number, pinned?: string | null) {
  const candidates = holdings.filter((h) => h.status === 'available' && h.quantity > 0 && (!pinned || h.id === pinned)).sort(fefo)
  const available = candidates.reduce((sum, h) => sum + h.quantity, 0)
  if (available < quantity) return { available, lines: undefined }
  const lines: { holding: Holding; quantity: number }[] = []
  let remaining = quantity
  for (const h of candidates) {
    if (remaining <= 0) break
    const take = Math.min(h.quantity, remaining)
    lines.push({ holding: h, quantity: take })
    remaining -= take
  }
  return { available, lines }
}

const round = (value: number, decimals: number) => Math.round(value * 10 ** decimals) / 10 ** decimals

/** An in-memory stand-in for the server of these operations. `path` is the part after `/v1/`; undefined: not one of them. */
export function stockServer({ start = stockItems(), now = () => Date.now() }: { start?: StockItem[]; now?: () => number } = {}) {
  const state = {
    items: start,
    movements: startMovements(start, now()) as (Movement & { stockItemId: string })[],
    adjustments: [] as Adjustment[],
    approvals: [] as Approval[],
    wastage: [] as (Schemas['WastageEntry'] & { stockItemId: string })[],
    /** One entry per stock-in line (the price history of WB-1.4.3). */
    receipts: [] as (Schemas['PriceHistoryEntry'] & { stockItemId: string })[],
    /** Idempotency-Key -> the first answer (replayed for a retry). */
    replies: new Map<string, StockAnswer>(),
  }
  let sequence = 100

  const shortage = (stock: StockItem, available: number, requested: number) =>
    refuse(422, 'insufficient-stock', 'Not enough stock', { itemName: stock.name, available, requested, unitCode: stock.unitCode })

  function post(stock: StockItem, holding: Holding, quantity: number, source: Schemas['MovementSource'], reason: string | null, by: string) {
    holding.quantity = round(holding.quantity + quantity, 3)
    stock.onHandQty = round(stock.onHandQty + quantity, 3)
    stock.version++
    const movement = {
      id: id(54, ++sequence),
      stockItemId: stock.id,
      occurredAt: new Date(now()).toISOString(),
      source,
      quantity,
      balanceAfter: stock.onHandQty,
      holdingId: holding.id,
      holdingNumber: holding.number,
      unitCost: holding.unitCost,
      reason,
      sourceType: source === 'adjustment' ? 'stock-adjustment' : null,
      sourceId: null,
      createdByName: by,
    }
    state.movements.push(movement)
    return movement
  }

  function lineErrors(stock: StockItem, line: Schemas['HoldingInput'], prefix: string, errors: Record<string, string[]>) {
    if (!(line.quantity > 0) || round(line.quantity, stock.unitDecimals) !== line.quantity) errors[`${prefix}quantity`] = ['Not a valid quantity for this unit.']
    if (stock.holdingKind === 'batch' && !line.expiryDate) errors[`${prefix}expiryDate`] = ['Enter the expiry date.']
    if (line.manufacturedOn && line.expiryDate && line.expiryDate < line.manufacturedOn) errors[`${prefix}expiryDate`] = ['The expiry date cannot be before the manufacturing date.']
  }

  function newHolding(stock: StockItem, line: Schemas['HoldingInput']): Holding {
    const n = ++sequence
    const holding = batch(n, {
      kind: stock.holdingKind,
      number: line.number || `${stock.holdingKind === 'batch' ? 'B' : 'L'}-${new Date(now()).toISOString().slice(2, 10).replaceAll('-', '')}-${n}`,
      unitCost: line.unitCost,
      sellingPrice: line.sellingPrice ?? null,
      mrp: line.mrp ?? (stock.holdingKind === 'batch' ? 100 : null),
      manufacturedOn: line.manufacturedOn ?? null,
      expiryDate: line.expiryDate ?? null,
      supplierId: line.supplierId ?? null,
      supplierName: suppliers().find((s) => s.id === line.supplierId)?.name ?? null,
      receivedAt: new Date(now()).toISOString(),
    })
    stock.holdings.push(holding)
    return holding
  }

  const summary = (stock: StockItem): Schemas['StockItemSummary'] => {
    const live = stock.holdings.filter((h) => h.quantity > 0)
    const { holdings: _, ...rest } = stock
    void _
    return {
      ...rest,
      belowMinimum: stock.onHandQty < stock.minStockQty,
      nearestExpiry: live.map((h) => h.expiryDate).filter(Boolean).sort()[0] ?? null,
      holdingCount: live.length,
    }
  }

  function detail(stock: StockItem, includeEmpty: boolean): Schemas['StockItemDetail'] {
    const holdings = stock.holdings.filter((h) => includeEmpty || h.quantity > 0).sort(fefo).map((h) => ({ ...h, daysToExpiry: daysTo(h.expiryDate, now()) }))
    return { ...summary(stock), holdings }
  }

  function apply(adjustment: Adjustment, stock: StockItem, by: string): StockAnswer | undefined {
    if (adjustment.direction === 'reduce') {
      const found = allocate(stock.holdings, adjustment.quantity, adjustment.holdingId)
      if (!found.lines) return shortage(stock, found.available, adjustment.quantity)
      for (const line of found.lines) {
        const source = adjustment.kind === 'wastage' ? 'wastage' : 'adjustment'
        const movement = post(stock, line.holding, -line.quantity, source, adjustment.reason ?? null, by)
        if (adjustment.wastageReason) {
          state.wastage.unshift({
            movementId: movement.id,
            adjustmentId: adjustment.id,
            stockItemId: stock.id,
            occurredAt: movement.occurredAt,
            itemType: stock.itemType,
            itemName: stock.name,
            reason: adjustment.wastageReason,
            quantity: line.quantity,
            unitCode: stock.unitCode,
            unitCost: line.holding.unitCost,
            value: round(line.quantity * line.holding.unitCost, 2),
            holdingNumber: line.holding.number,
            note: adjustment.reason ?? null,
            recordedByName: by,
          })
        }
      }
    } else {
      const holding = stock.holdings.find((h) => h.id === adjustment.holdingId)
      if (!holding) return notFound()
      post(stock, holding, adjustment.quantity, 'adjustment', adjustment.reason ?? null, by)
    }
    return undefined
  }

  function adjust(write: Schemas['StockAdjustmentRequest'], caller: StockCaller): StockAnswer {
    if (!caller.can('stock', 'edit')) return forbidden()
    const stock = state.items.find((s) => s.id === write.stockItemId)
    if (!stock) return notFound()
    const errors: Record<string, string[]> = {}
    if ((write.reason ?? '').trim().length < 3) errors.reason = ['Enter a reason of at least 3 characters.']
    if (!(write.quantity > 0) || round(write.quantity, stock.unitDecimals) !== write.quantity) errors.quantity = ['Not a valid quantity for this unit.']
    if (write.direction === 'add' && !write.holdingId && !write.newHolding) errors.holdingId = ['Choose a batch or lot, or enter a new one.']
    if (write.newHolding) lineErrors(stock, write.newHolding, 'newHolding.', errors)
    if (Object.keys(errors).length > 0) return invalid(errors)
    let holdingId = write.holdingId ?? null
    let value: number
    if (write.direction === 'reduce') {
      const found = allocate(stock.holdings, write.quantity, holdingId)
      if (!found.lines) return shortage(stock, found.available, write.quantity)
      value = found.lines.reduce((sum, line) => sum + line.quantity * line.holding.unitCost, 0)
    } else if (write.newHolding) {
      value = write.quantity * write.newHolding.unitCost
    } else {
      const holding = stock.holdings.find((h) => h.id === holdingId)
      if (!holding) return notFound()
      value = write.quantity * holding.unitCost
    }
    const adjustment: Adjustment = {
      id: id(55, ++sequence),
      kind: 'adjustment',
      stockItemId: stock.id,
      itemType: stock.itemType,
      itemName: stock.name,
      unitCode: stock.unitCode,
      direction: write.direction,
      quantity: write.quantity,
      value: round(value, 2),
      reason: write.reason,
      wastageReason: null,
      holdingId,
      status: 'applied',
      approvalRequestId: null,
      failureReason: null,
      requestedByName: caller.name,
      requestedAt: new Date(now()).toISOString(),
      decidedAt: null,
      version: 1,
    }
    if (!caller.companyAdmin && adjustment.value > APPROVAL_VALUE) {
      // shortcut(UI-047): a new holding of a waiting addition is made only on approval in the real engine; the mock makes it now with no stock.
      if (write.newHolding) adjustment.holdingId = holdingId = newHolding(stock, { ...write.newHolding, quantity: 0 }).id
      return waitForApproval(adjustment, caller)
    }
    if (write.newHolding) adjustment.holdingId = newHolding(stock, { ...write.newHolding, quantity: 0 }).id
    const refused = apply(adjustment, stock, caller.name)
    if (refused) return refused
    state.adjustments.unshift(adjustment)
    return { status: 201, body: adjustment }
  }

  /** The approval request of a posting above the value a staff member may post (202). */
  function waitForApproval(adjustment: Adjustment, caller: StockCaller): StockAnswer {
    const approval: Approval = {
      id: approvalId(state.approvals.length + 1),
      requestType: 'stock-adjustment',
      status: 'pending',
      amount: adjustment.value,
      adjustment: { ...adjustment, status: 'pending-approval' },
      requestedByName: caller.name,
      requestedAt: adjustment.requestedAt,
      decidedByName: null,
      decidedAt: null,
      viaImpersonation: false,
      note: null,
      version: 1,
    }
    adjustment.status = 'pending-approval'
    adjustment.approvalRequestId = approval.id
    state.adjustments.unshift(adjustment)
    state.approvals.unshift(approval)
    return { status: 202, body: adjustment }
  }

  function wastage(write: Schemas['WastageRequest'], caller: StockCaller): StockAnswer {
    if (!caller.can('stock', 'edit')) return forbidden()
    const stock = state.items.find((s) => s.id === write.stockItemId)
    if (!stock) return notFound()
    if (write.reason === 'misprint' && stock.itemType !== 'label') return invalid({ reason: ['Only labels can be misprinted.'] })
    if (!(write.quantity > 0) || round(write.quantity, stock.unitDecimals) !== write.quantity) return invalid({ quantity: ['Not a valid quantity for this unit.'] })
    const found = allocate(stock.holdings, write.quantity, write.holdingId)
    if (!found.lines) return shortage(stock, found.available, write.quantity)
    const adjustment: Adjustment = {
      id: id(55, ++sequence),
      kind: 'wastage',
      stockItemId: stock.id,
      itemType: stock.itemType,
      itemName: stock.name,
      unitCode: stock.unitCode,
      direction: 'reduce',
      quantity: write.quantity,
      value: round(found.lines.reduce((sum, line) => sum + line.quantity * line.holding.unitCost, 0), 2),
      reason: write.note ?? null,
      wastageReason: write.reason,
      holdingId: write.holdingId ?? null,
      status: 'applied',
      approvalRequestId: null,
      failureReason: null,
      requestedByName: caller.name,
      requestedAt: new Date(now()).toISOString(),
      decidedAt: null,
      version: 1,
    }
    if (!caller.companyAdmin && adjustment.value > APPROVAL_VALUE) return waitForApproval(adjustment, caller)
    apply(adjustment, stock, caller.name)
    state.adjustments.unshift(adjustment)
    return { status: 201, body: adjustment }
  }

  /** `source` opening or stock-in: new lots, and their price kept. */
  function addLots(stock: StockItem, lines: Schemas['HoldingInput'][], source: 'opening' | 'stock-in', by: string): StockAnswer {
    const movements = lines.map((line) => {
      const holding = newHolding(stock, { ...line, quantity: 0 })
      const movement = post(stock, holding, line.quantity, source, null, by)
      state.receipts.unshift({ id: movement.id, stockItemId: stock.id, effectiveAt: movement.occurredAt, source, unitPrice: line.unitCost, quantity: line.quantity, lotNumber: holding.number, supplierName: holding.supplierName })
      return movement
    })
    return { status: 201, body: { stockItemId: stock.id, onHandQty: stock.onHandQty, movements } satisfies Schemas['StockPostingResult'] }
  }

  function receipt(write: Schemas['StockReceiptRequest'], caller: StockCaller): StockAnswer {
    if (!caller.can('stock', 'create')) return forbidden()
    const stock = state.items.find((s) => s.id === write.stockItemId)
    if (!stock) return notFound()
    if (stock.itemType === 'finished-good') return refuse(422, 'item-type-not-allowed', 'Finished goods have no stock-in.')
    const errors: Record<string, string[]> = {}
    if (!write.lines?.length || write.lines.length > 50) errors.lines = ['Enter 1 to 50 lines.']
    write.lines?.forEach((line, index) => lineErrors(stock, line, `lines[${index}].`, errors))
    if (Object.keys(errors).length > 0) return invalid(errors)
    return addLots(stock, write.lines, 'stock-in', caller.name)
  }

  function thresholds(stock: StockItem, write: Schemas['StockThresholdsUpdate'], caller: StockCaller): StockAnswer {
    if (!caller.can('stock', 'edit')) return forbidden()
    if (write.version !== stock.version) return refuse(409, 'conflict-version', 'The record was changed by someone else.')
    Object.assign(stock, { minStockQty: write.minStockQty, reorderQty: write.reorderQty, version: stock.version + 1 })
    return { status: 200, body: summary(stock) }
  }

  function opening(write: Schemas['OpeningStockRequest'], caller: StockCaller): StockAnswer {
    if (!caller.can('stock', 'create')) return forbidden()
    const stock = state.items.find((s) => s.id === write.stockItemId)
    if (!stock) return notFound()
    const errors: Record<string, string[]> = {}
    if (!write.lines?.length || write.lines.length > 50) errors.lines = ['Enter 1 to 50 lines.']
    write.lines?.forEach((line, index) => lineErrors(stock, line, `lines[${index}].`, errors))
    if (Object.keys(errors).length > 0) return invalid(errors)
    if (state.movements.some((m) => m.stockItemId === stock.id && m.source !== 'opening')) return refuse(422, 'opening-stock-closed', 'Opening stock is closed for this item.')
    if (write.lines.some((line) => line.sellingPrice != null && line.mrp != null && line.sellingPrice > line.mrp)) return refuse(422, 'price-above-mrp', 'The selling price is above the MRP.')
    return addLots(stock, write.lines, 'opening', caller.name)
  }

  function decide(approval: Approval, decision: 'approve' | 'reject', write: Schemas['ApprovalDecision'], caller: StockCaller): StockAnswer {
    if (approval.status !== 'pending') return refuse(409, 'approval-already-decided', 'This request has been decided already.')
    if (write.version !== approval.version) return refuse(409, 'conflict-version', 'The record was changed by someone else.')
    const adjustment = state.adjustments.find((a) => a.id === approval.adjustment.id)!
    const stock = state.items.find((s) => s.id === adjustment.stockItemId)!
    const at = new Date(now()).toISOString()
    const done = (status: Approval['status'], adjustmentStatus: Adjustment['status'], failureReason: string | null = null) => {
      Object.assign(adjustment, { status: adjustmentStatus, decidedAt: at, failureReason, version: adjustment.version + 1 })
      Object.assign(approval, { status, decidedAt: at, decidedByName: caller.name, note: write.note ?? null, version: approval.version + 1, adjustment: { ...adjustment } })
    }
    if (decision === 'reject') {
      done('rejected', 'rejected')
      return { status: 200, body: approval }
    }
    const refused = apply(adjustment, stock, caller.name)
    if (refused) {
      done('failed', 'failed', 'Not enough stock at approval.')
      return refused
    }
    done('approved', 'applied')
    return { status: 200, body: approval }
  }

  function valuation(query: URLSearchParams): Schemas['StockValuation'] {
    const sum = (values: number[]) => round(values.reduce((total, value) => total + value, 0), 2)
    const all = state.items.map((s) => ({
      stockItemId: s.id,
      itemType: s.itemType,
      name: s.name,
      onHandQty: s.onHandQty,
      unitCode: s.unitCode,
      valueAtCost: sum(s.holdings.map((h) => h.quantity * h.unitCost)),
      // shortcut(UI-054): a batch without a selling price counts as 0; the server takes the product's selling price.
      valueAtSelling: s.itemType === 'finished-good' ? sum(s.holdings.map((h) => h.quantity * (h.sellingPrice ?? 0))) : null,
    }))
    const totals = (['finished-good', 'raw-material', 'packing', 'label'] as const).map((itemType) => {
      const rows = all.filter((row) => row.itemType === itemType)
      return { itemType, valueAtCost: sum(rows.map((r) => r.valueAtCost)), valueAtSelling: itemType === 'finished-good' ? sum(rows.map((r) => r.valueAtSelling ?? 0)) : null }
    })
    const type = query.get('itemType')
    const found = all.filter((row) => !type || row.itemType === type).sort((a, b) => a.itemType.localeCompare(b.itemType) || a.name.localeCompare(b.name))
    return { ...pageOf(query, found), totals, totalAtCost: sum(totals.map((t) => t.valueAtCost)), totalAtSelling: sum(totals.map((t) => t.valueAtSelling ?? 0)) }
  }

  function handle(method: string, path: string, query: URLSearchParams, body: unknown, caller: StockCaller, key: string | null): StockAnswer | undefined {
    const [area, sub, itemId, part] = path.split('/')
    if (area === 'approvals') {
      if (!caller.companyAdmin) return forbidden()
      if (method === 'GET' && !sub) {
        const status = query.get('status') ?? 'pending'
        const found = state.approvals.filter((a) => status === 'all' || a.status === status)
        found.sort((a, b) => Number(b.status === 'pending') - Number(a.status === 'pending') || b.requestedAt.localeCompare(a.requestedAt))
        return { status: 200, body: { ...pageOf(query, found), pendingCount: state.approvals.filter((a) => a.status === 'pending').length } }
      }
      const approval = state.approvals.find((a) => a.id === sub)
      if (!approval) return notFound()
      const write = body as Schemas['ApprovalDecision']
      if (itemId === 'reject') {
        if ((write.note ?? '').trim().length < 3) return invalid({ note: ['Enter a note of at least 3 characters.'] })
        return decide(approval, 'reject', write, caller)
      }
      if (!key) return invalid({ 'Idempotency-Key': ['The Idempotency-Key header is required.'] })
      return replay(key, () => decide(approval, 'approve', write, caller))
    }
    if (area !== 'stock') return undefined
    if (method === 'PUT' && sub === 'items' && part === 'thresholds') {
      const target = state.items.find((s) => s.id === itemId)
      return target ? thresholds(target, body as Schemas['StockThresholdsUpdate'], caller) : notFound()
    }
    if (method === 'POST') {
      if (!key) return invalid({ 'Idempotency-Key': ['The Idempotency-Key header is required.'] })
      if (sub === 'opening') return replay(key, () => opening(body as Schemas['OpeningStockRequest'], caller))
      if (sub === 'adjustments') return replay(key, () => adjust(body as Schemas['StockAdjustmentRequest'], caller))
      if (sub === 'receipts') return replay(key, () => receipt(body as Schemas['StockReceiptRequest'], caller))
      if (sub === 'wastage') return replay(key, () => wastage(body as Schemas['WastageRequest'], caller))
      return undefined
    }
    if (!caller.can('stock', 'view')) return forbidden()
    if (sub === 'wastage') {
      const found = state.wastage.filter(
        (w) =>
          (!query.get('itemType') || w.itemType === query.get('itemType')) &&
          (!query.get('reason') || w.reason === query.get('reason')) &&
          w.occurredAt >= (query.get('from') ?? '') &&
          w.occurredAt < (query.get('to') ?? '9999'),
      )
      return { status: 200, body: pageOf(query, found.map(({ stockItemId: _, ...entry }) => (void _, entry))) }
    }
    if (sub === 'expiry') {
      const within = Number(query.get('withinDays') ?? 30)
      const found = state.items
        .filter((s) => !query.get('itemType') || s.itemType === query.get('itemType'))
        .flatMap((s) =>
          s.holdings
            .filter((h) => h.quantity > 0 && h.expiryDate && (daysTo(h.expiryDate, now()) ?? 0) <= within)
            .map((h): Schemas['ExpiryEntry'] => ({ holdingId: h.id, stockItemId: s.id, itemType: s.itemType, itemName: s.name, number: h.number, quantity: h.quantity, unitCode: s.unitCode, expiryDate: h.expiryDate ?? '', daysToExpiry: daysTo(h.expiryDate, now()) ?? 0 })),
        )
        .sort((a, b) => a.expiryDate.localeCompare(b.expiryDate) || a.itemName.localeCompare(b.itemName))
      return { status: 200, body: pageOf(query, found) }
    }
    if (sub === 'valuation') return { status: 200, body: valuation(query) }
    if (sub === 'adjustments') {
      const status = query.get('status')
      const kind = query.get('kind')
      const itemFilter = query.get('stockItemId')
      return { status: 200, body: pageOf(query, state.adjustments.filter((a) => (!kind || a.kind === kind) && (!status || a.status === status) && (!itemFilter || a.stockItemId === itemFilter))) }
    }
    if (sub !== 'items') return undefined
    if (!itemId) {
      const type = query.get('itemType')
      if (!type) return invalid({ itemType: ['Choose a stock type.'] })
      const q = (query.get('q') ?? '').toLowerCase()
      const found = state.items
        .filter((s) => s.itemType === type && (!q || s.name.toLowerCase().includes(q) || (s.code ?? '').toLowerCase().startsWith(q)))
        .filter((s) => query.get('belowMinimum') !== 'true' || s.onHandQty < s.minStockQty)
        .sort((a, b) => a.name.localeCompare(b.name))
      const result = pageOf(query, found)
      return { status: 200, body: { ...result, items: result.items.map(summary) } }
    }
    const stock = state.items.find((s) => s.id === itemId)
    if (!stock) return notFound()
    if (!part) return { status: 200, body: detail(stock, query.get('includeEmpty') === 'true') }
    if (part === 'allocation-preview') {
      const quantity = Number(query.get('quantity'))
      if (!(quantity > 0)) return invalid({ quantity: ['Enter a quantity above 0.'] })
      const found = allocate(stock.holdings, quantity, query.get('holdingId'))
      const lines = (found.lines ?? []).map(({ holding, quantity: taken }) => ({ holdingId: holding.id, number: holding.number, expiryDate: holding.expiryDate, quantity: taken, unitCost: holding.unitCost }))
      const value = found.lines ? round(lines.reduce((sum, line) => sum + line.quantity * line.unitCost, 0), 2) : null
      return { status: 200, body: { stockItemId: stock.id, requested: quantity, available: found.available, sufficient: Boolean(found.lines), value, lines } satisfies Schemas['AllocationPreview'] }
    }
    if (part === 'movements') {
      const from = query.get('from') ?? new Date(now() - 30 * 24 * HOUR).toISOString()
      const to = query.get('to') ?? new Date(now()).toISOString()
      if (Date.parse(to) - Date.parse(from) > 366 * 24 * HOUR) return invalid({ to: ['Choose at most 366 days.'] })
      const source = query.get('source')
      const found = state.movements
        .filter((m) => m.stockItemId === stock.id && m.occurredAt >= from && m.occurredAt < to && (!source || m.source === source))
        .sort((a, b) => b.occurredAt.localeCompare(a.occurredAt))
        .map(({ stockItemId: _, ...movement }) => (void _, movement))
      return { status: 200, body: pageOf(query, found) }
    }
    return undefined
  }

  /** A retry with the same key gets the first result again, without a second posting; a refusal is not kept (TS-017 MS-1.4 step 8). */
  function replay(key: string, run: () => StockAnswer): StockAnswer {
    const known = state.replies.get(key)
    if (known) return known
    const answer = run()
    if (answer.status < 300) state.replies.set(key, answer)
    return answer
  }

  return { state, handle }
}
