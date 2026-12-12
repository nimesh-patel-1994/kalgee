// UI-046, UI-047: the form values of stock lines and adjustments, the rules the server applies again (TS-017 MS-1.4 steps 2-5),
// and the request bodies. The UI never computes stock; it checks the input only.
import { z } from 'zod'
import type { components } from '@/api/schema'
import { addDays, formatDay, formatQuantity } from '@/shared/lib/format'

type Schemas = components['schemas']
export type HoldingKind = 'batch' | 'lot'

/** The unit of the item: its code and how many decimals a quantity may have (OQ-53). */
export interface UnitRule {
  code: string
  decimals: number
}

export interface LineValues {
  number: string
  manufacturedOn: string
  expiryDate: string
  quantity: string
  unitCost: string
  sellingPrice: string
  mrp: string
  supplierId: string
}

export const emptyLine = (): LineValues => ({ number: '', manufacturedOn: '', expiryDate: '', quantity: '', unitCost: '', sellingPrice: '', mrp: '', supplierId: '' })

export const MAX_LINES = 50
const MAX_QUANTITY = 9_999_999.999
const HOLDING_NUMBER = /^[A-Za-z0-9._/-]{1,30}$/
const DECIMAL = /^\d+(\.\d+)?$/
const COST = /^\d{1,8}(\.\d{1,4})?$/
const MONEY = /^\d{1,8}(\.\d{1,2})?$/

const decimalsOf = (text: string) => text.split('.')[1]?.length ?? 0

/** Why a typed quantity is refused, or undefined when it is valid for the unit. */
export function quantityIssue(text: string, unit: UnitRule): string | undefined {
  const value = text.trim()
  if (value === '') return 'Enter the quantity.'
  if (!DECIMAL.test(value) || Number(value) <= 0) return 'Enter a quantity above 0.'
  if (Number(value) > MAX_QUANTITY) return 'Enter at most 9,999,999.999.'
  if (decimalsOf(value) > unit.decimals) return unit.decimals === 0 ? `${unit.code} takes whole numbers only.` : `${unit.code} takes at most ${unit.decimals} decimals.`
  return undefined
}

type Issue = [path: (string | number)[], message: string]

/** The rules of one new batch (finished goods) or lot (others). */
export function lineIssues(line: LineValues, kind: HoldingKind, unit: UnitRule, prefix: (string | number)[] = []): Issue[] {
  const issues: Issue[] = []
  const add = (field: keyof LineValues, message: string) => issues.push([[...prefix, field], message])
  if (line.number.trim() !== '' && !HOLDING_NUMBER.test(line.number.trim())) add('number', 'Use letters, digits and . _ / - only, up to 30 characters.')
  const quantity = quantityIssue(line.quantity, unit)
  if (quantity) add('quantity', quantity)
  if (line.unitCost.trim() === '') add('unitCost', 'Enter the unit cost.')
  else if (!COST.test(line.unitCost.trim())) add('unitCost', 'Enter an amount with up to 4 decimals.')
  if (kind === 'batch' && !line.expiryDate) add('expiryDate', 'Enter the expiry date.')
  if (kind === 'batch' && line.manufacturedOn && line.expiryDate && line.expiryDate < line.manufacturedOn) add('expiryDate', 'The expiry date cannot be before the manufacturing date.')
  if (kind === 'batch') {
    for (const field of ['sellingPrice', 'mrp'] as const) if (line[field].trim() !== '' && !MONEY.test(line[field].trim())) add(field, 'Enter an amount with up to 2 decimals.')
    if (MONEY.test(line.sellingPrice.trim()) && MONEY.test(line.mrp.trim()) && Number(line.sellingPrice) > Number(line.mrp)) add('sellingPrice', 'Selling price cannot be above MRP.')
  }
  return issues
}

const optional = (text: string) => (text.trim() === '' ? null : text.trim())
const optionalNumber = (text: string) => (text.trim() === '' ? null : Number(text))

export function toHoldingInput(line: LineValues, kind: HoldingKind): Schemas['HoldingInput'] {
  const common = { number: optional(line.number), quantity: Number(line.quantity), unitCost: Number(line.unitCost), expiryDate: optional(line.expiryDate) }
  if (kind === 'lot') return { ...common, supplierId: optional(line.supplierId) }
  return { ...common, manufacturedOn: optional(line.manufacturedOn), sellingPrice: optionalNumber(line.sellingPrice), mrp: optionalNumber(line.mrp) }
}

const issuesSchema = <T>(check: (values: T) => Issue[]) =>
  z.custom<T>().superRefine((values, context) => {
    for (const [path, message] of check(values)) context.addIssue({ code: 'custom', path, message })
  })

export interface OpeningValues {
  lines: LineValues[]
}

export const openingSchema = (kind: HoldingKind, unit: UnitRule) =>
  issuesSchema<OpeningValues>((values) => values.lines.flatMap((line, index) => lineIssues(line, kind, unit, ['lines', index])))

/** `fefo`: reduce by FEFO; `new`: add as a new batch or lot; otherwise the id of the chosen holding. */
export const FEFO = 'fefo'
export const NEW_HOLDING = 'new'

export interface AdjustmentValues {
  direction: 'add' | 'reduce'
  quantity: string
  reason: string
  holding: string
  line: LineValues
}

export const adjustmentSchema = (kind: HoldingKind, unit: UnitRule) =>
  issuesSchema<AdjustmentValues>((values) => {
    const issues: Issue[] = []
    const quantity = quantityIssue(values.quantity, unit)
    if (quantity) issues.push([['quantity'], quantity])
    const reason = values.reason.trim()
    if (reason.length < 3) issues.push([['reason'], 'Enter a reason of at least 3 characters.'])
    else if (reason.length > 500) issues.push([['reason'], 'Use up to 500 characters.'])
    if (values.direction === 'add' && (!values.holding || values.holding === FEFO)) issues.push([['holding'], 'Choose a batch or lot, or a new one.'])
    // The quantity of a new holding is the adjustment's own.
    if (values.direction === 'add' && values.holding === NEW_HOLDING) {
      issues.push(...lineIssues({ ...values.line, quantity: values.quantity || '1' }, kind, unit, ['line']).filter(([path]) => path[1] !== 'quantity'))
    }
    return issues
  })

export function toAdjustmentBody(values: AdjustmentValues, stockItemId: string, kind: HoldingKind): Schemas['StockAdjustmentRequest'] {
  const base = { stockItemId, direction: values.direction, quantity: Number(values.quantity), reason: values.reason.trim() }
  if (values.direction === 'reduce') return { ...base, holdingId: values.holding === FEFO ? null : values.holding }
  if (values.holding === NEW_HOLDING) return { ...base, holdingId: null, newHolding: toHoldingInput({ ...values.line, quantity: values.quantity }, kind) }
  return { ...base, holdingId: values.holding }
}

export const ITEM_TYPES: [Schemas['StockItemType'], string][] = [
  ['finished-good', 'Finished goods'],
  ['raw-material', 'Raw material'],
  ['packing', 'Packing'],
  ['label', 'Labels'],
]

export const SOURCES: [Schemas['MovementSource'], string][] = [
  ['opening', 'Opening'],
  ['stock-in', 'Stock in'],
  ['adjustment', 'Adjustment'],
  ['wastage', 'Wastage'],
  ['purchase', 'Purchase'],
  ['sale', 'Sale'],
  ['production', 'Production'],
  ['return', 'Return'],
  ['issue', 'Issue'],
]

export const WASTAGE_REASONS: [Schemas['WastageReason'], string][] = [
  ['wastage', 'Wastage'],
  ['spoilage', 'Spoilage'],
  ['misprint', 'Misprint'],
  ['damage', 'Damage'],
]

export const wastageReasonLabel = (reason: Schemas['WastageReason']) => WASTAGE_REASONS.find(([code]) => code === reason)?.[1] ?? reason

/** A batch or lot in a choice list. */
export const holdingText = (holding: Schemas['StockHolding'], unitCode: string) =>
  `${holding.number}: ${formatQuantity(holding.quantity)} ${unitCode}${holding.expiryDate ? `, expires ${formatDay(holding.expiryDate)}` : ''}`

export const typeLabel = (type: Schemas['StockItemType']) => ITEM_TYPES.find(([code]) => code === type)?.[1] ?? type

export interface WastageValues {
  reason: string
  quantity: string
  holding: string
  note: string
}

export const wastageSchema = (unit: UnitRule) =>
  issuesSchema<WastageValues>((values) => {
    const issues: Issue[] = []
    if (!values.reason) issues.push([['reason'], 'Choose a reason.'])
    const quantity = quantityIssue(values.quantity, unit)
    if (quantity) issues.push([['quantity'], quantity])
    if (values.note.trim().length > 500) issues.push([['note'], 'Use up to 500 characters.'])
    return issues
  })

export const toWastageBody = (values: WastageValues, stockItemId: string): Schemas['WastageRequest'] => ({
  stockItemId,
  reason: values.reason as Schemas['WastageReason'],
  quantity: Number(values.quantity),
  note: optional(values.note),
  holdingId: values.holding === FEFO ? null : values.holding,
})

export interface ThresholdValues {
  minStockQty: string
  reorderQty: string
}

/** Like a quantity, but 0 switches the alert off. */
export const thresholdsSchema = (unit: UnitRule) =>
  issuesSchema<ThresholdValues>((values) =>
    (['minStockQty', 'reorderQty'] as const).flatMap((field): Issue[] => {
      const text = values[field].trim()
      const issue = text !== '' && Number(text) === 0 ? undefined : quantityIssue(text, unit)
      return issue ? [[[field], issue]] : []
    }),
  )

const MAX_RANGE_DAYS = 366

/** The start of a typed day in the browser's time zone, as the server wants it. */
export const startOfDay = (day: string) => new Date(`${day}T00:00:00`).toISOString()

export function rangeError(from: string, to: string) {
  if (!from || !to) return 'Enter both dates.'
  if (from > to) return 'The last day cannot be before the first day.'
  if (to >= addDays(from, MAX_RANGE_DAYS)) return `Choose at most ${MAX_RANGE_DAYS} days.`
  return undefined
}

export const sourceLabel = (source: Schemas['MovementSource']) => SOURCES.find(([code]) => code === source)?.[1] ?? source

/** "Only 3 pcs of Masala Mix available" (AC REQ-025 #2). */
export const shortageText = ({ itemName, available, unitCode }: { itemName: string; available: number; unitCode: string }, format: (n: number) => string) =>
  `Only ${format(available)} ${unitCode} of ${itemName} available.`
