// UI-069: the rules of the bill form, the tax estimate and the request body (TS-027). The server checks and computes everything again.
import { z } from 'zod'
import { formatQuantity } from '@/shared/lib/format'
import type { PurchaseBillCreate, PurchaseBillDraft } from './bill-api'
import { companyToday } from './receive-values'
import { estimateLine, round2 } from './values'

export const MAX_BILL_LINES = 100

/** What the form needs to know of a stock item of a direct line. */
export interface BillItem {
  id?: string
  holdingKind?: string
  unitDecimals?: number
}

const text = z.string().trim()

const lineSchema = z.object({
  /** Empty on a direct line. */
  goodsReceiptLineId: z.string(),
  itemName: z.string(),
  unitCode: z.string(),
  stockItemId: z.string(),
  quantity: text,
  rate: text,
  discount: text,
  igstRate: z.string(),
  number: text,
  manufacturedOn: z.string(),
  expiryDate: z.string(),
  mrp: text,
  sellingPrice: text,
})
type Line = z.infer<typeof lineSchema>

const AMOUNT = /^[0-9]{1,8}(\.[0-9]{1,2})?$/
const AMOUNT_MESSAGE = 'Enter an amount with at most 2 decimals.'
const amount = text.refine((value) => value === '' || AMOUNT.test(value), AMOUNT_MESSAGE)

export const emptyBillLine = (): Line => ({
  goodsReceiptLineId: '',
  itemName: '',
  unitCode: '',
  stockItemId: '',
  quantity: '',
  rate: '',
  discount: '',
  igstRate: '',
  number: '',
  manufacturedOn: '',
  expiryDate: '',
  mrp: '',
  sellingPrice: '',
})

export const draftLines = (draft: PurchaseBillDraft): Line[] =>
  draft.lines.map((line) => ({
    ...emptyBillLine(),
    goodsReceiptLineId: line.goodsReceiptLineId,
    itemName: line.itemName,
    unitCode: line.unitCode,
    quantity: String(line.unbilledQty),
    rate: String(line.poRate),
    igstRate: String(line.igstRate),
  }))

export const toBillValues = (draft?: PurchaseBillDraft): BillValues => ({
  supplierId: draft?.supplierId ?? '',
  supplierBillNumber: '',
  billDate: companyToday(),
  goodsReceiptId: draft?.goodsReceiptId ?? '',
  lines: draft ? draftLines(draft) : [emptyBillLine()],
  freight: '',
  freightIgstRate: '',
  otherCharges: '',
  otherChargesIgstRate: '',
  roundOff: '',
})

/** `context.isRetry`: these values were sent and their result is unknown, so the unbilled quantity may already count them. */
export function billSchema(context: { items: BillItem[]; draft: () => PurchaseBillDraft | undefined; isRetry: (values: unknown) => boolean }) {
  return z
    .object({
      supplierId: z.string().min(1, 'Choose a supplier.'),
      supplierBillNumber: text.min(1, 'Enter the supplier bill number.').max(40, 'Use up to 40 characters.'),
      billDate: z
        .string()
        .min(1, 'Enter the bill date.')
        .refine((value) => value <= companyToday(), 'The date cannot be in the future.'),
      goodsReceiptId: z.string(),
      lines: z.array(lineSchema).min(1).max(MAX_BILL_LINES),
      freight: amount,
      freightIgstRate: z.string(),
      otherCharges: amount,
      otherChargesIgstRate: z.string(),
      roundOff: text.refine((value) => /^(-?(0(\.[0-9]{1,2})?|\.[0-9]{1,2}))?$/.test(value), 'Enter an amount from -0.99 to 0.99.'),
    })
    .superRefine((values, ctx) => {
      const issue = (path: (string | number)[], message: string) => ctx.addIssue({ code: 'custom', path, message })
      for (const [charge, rate] of [
        ['freight', 'freightIgstRate'],
        ['otherCharges', 'otherChargesIgstRate'],
      ] as const) {
        if (Number(values[charge]) > 0 && !values[rate]) issue([rate], 'Choose the GST rate.')
      }
      const retry = context.isRetry(values)
      values.lines.forEach((line, index) => {
        const at = (field: keyof Line, message: string) => issue(['lines', index, field], message)
        const direct = !line.goodsReceiptLineId
        const item = direct ? context.items.find((i) => i.id === line.stockItemId) : undefined
        if (direct && !line.stockItemId) at('stockItemId', 'Choose an item.')
        const decimals = item?.unitDecimals ?? 3
        const pattern = new RegExp(decimals ? `^[0-9]{1,7}(\\.[0-9]{1,${decimals}})?$` : '^[0-9]{1,7}$')
        if (!pattern.test(line.quantity) || Number(line.quantity) <= 0) {
          at('quantity', decimals ? `Enter a quantity above 0 with at most ${decimals} decimals.` : 'Enter a whole quantity above 0.')
        } else if (!direct && !retry) {
          const unbilled = context.draft()?.lines.find((l) => l.goodsReceiptLineId === line.goodsReceiptLineId)?.unbilledQty ?? 0
          if (Number(line.quantity) > unbilled) at('quantity', `Only ${formatQuantity(unbilled)} ${line.unitCode} of this receipt line are not billed yet.`)
        }
        if (!/^[0-9]{1,8}(\.[0-9]{1,4})?$/.test(line.rate)) at('rate', 'Enter a rate with at most 4 decimals.')
        if (line.discount && !AMOUNT.test(line.discount)) at('discount', AMOUNT_MESSAGE)
        else if (Number(line.discount) > round2(Number(line.quantity) * Number(line.rate))) at('discount', 'The discount cannot be more than quantity × rate.')
        if (!line.igstRate) at('igstRate', 'Choose the GST rate.')
        if (!direct) return
        if (line.number && !/^[A-Za-z0-9._/-]{1,30}$/.test(line.number)) at('number', 'Use up to 30 letters, digits, dot, dash or slash.')
        const batch = item?.holdingKind === 'batch'
        if (batch && !line.expiryDate) at('expiryDate', 'Enter the expiry date.')
        if (batch && line.manufacturedOn && line.expiryDate && line.expiryDate < line.manufacturedOn) at('expiryDate', 'The expiry date cannot be before the manufacture date.')
        if (batch) {
          for (const field of ['mrp', 'sellingPrice'] as const) if (line[field] && !AMOUNT.test(line[field])) at(field, AMOUNT_MESSAGE)
          if (line.mrp && line.sellingPrice && Number(line.sellingPrice) > Number(line.mrp)) at('sellingPrice', 'The selling price cannot be above the MRP.')
        }
      })
    })
}
export type BillValues = z.infer<ReturnType<typeof billSchema>>

const numberOrNull = (value: string) => (value === '' ? null : Number(value))

export function toBillBody(values: BillValues, items: BillItem[], attachmentFileId: string | null): PurchaseBillCreate {
  return {
    supplierId: values.supplierId,
    supplierBillNumber: values.supplierBillNumber,
    billDate: values.billDate,
    goodsReceiptId: values.goodsReceiptId || null,
    attachmentFileId,
    ...(Number(values.freight) > 0 && { freight: Number(values.freight), freightIgstRate: Number(values.freightIgstRate) }),
    ...(Number(values.otherCharges) > 0 && { otherCharges: Number(values.otherCharges), otherChargesIgstRate: Number(values.otherChargesIgstRate) }),
    roundOff: Number(values.roundOff),
    lines: values.lines.map((line) => {
      const common = { quantity: Number(line.quantity), rate: Number(line.rate), discount: Number(line.discount), igstRate: Number(line.igstRate) }
      if (line.goodsReceiptLineId) return { ...common, goodsReceiptLineId: line.goodsReceiptLineId }
      const batch = items.find((i) => i.id === line.stockItemId)?.holdingKind === 'batch'
      return {
        ...common,
        stockItemId: line.stockItemId,
        holding: {
          number: line.number || null,
          expiryDate: line.expiryDate || null,
          ...(batch && { manufacturedOn: line.manufacturedOn || null, mrp: numberOrNull(line.mrp), sellingPrice: numberOrNull(line.sellingPrice) }),
        },
      }
    }),
  }
}

/** The figures before saving: each line after its discount, the two charges with their GST, and the round-off. */
export function estimateBill(values: Pick<BillValues, 'lines' | 'freight' | 'freightIgstRate' | 'otherCharges' | 'otherChargesIgstRate' | 'roundOff'>) {
  const taxed = (value: number, igstRate: string) => estimateLine({ quantity: '1', rate: String(value), igstRate })
  const rows = values.lines.map((line, index) => ({
    label: `Line ${index + 1}`,
    ...taxed(Math.max(0, round2((Number(line.quantity) || 0) * (Number(line.rate) || 0)) - (Number(line.discount) || 0)), line.igstRate),
  }))
  if (Number(values.freight) > 0) rows.push({ label: 'Freight', ...taxed(Number(values.freight), values.freightIgstRate) })
  if (Number(values.otherCharges) > 0) rows.push({ label: 'Other charges', ...taxed(Number(values.otherCharges), values.otherChargesIgstRate) })
  const sum = (key: 'taxable' | 'igst' | 'cgst' | 'sgst' | 'total') => round2(rows.reduce((total, row) => total + row[key], 0))
  return {
    rows,
    totals: { taxable: sum('taxable'), igst: sum('igst'), cgst: sum('cgst'), sgst: sum('sgst'), total: sum('total') },
    grandTotal: round2(sum('total') + (Number(values.roundOff) || 0)),
  }
}
