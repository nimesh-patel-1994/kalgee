// UI-068: the rules of the receive form and its request body (TS-026). The server checks everything again.
import { z } from 'zod'
import { formatQuantity, todayIn } from '@/shared/lib/format'
import type { GoodsReceiptCreate, PurchaseOrder } from './api'

export type OrderLine = PurchaseOrder['lines'][number]

export const MAX_RECEIPT_LINES = 50

export const companyToday = () => todayIn(Intl.DateTimeFormat().resolvedOptions().timeZone)

const price = z
  .string()
  .trim()
  .refine((value) => value === '' || /^[0-9]{1,8}(\.[0-9]{1,2})?$/.test(value), 'Enter an amount with at most 2 decimals.')

const splitSchema = z.object({
  quantity: z.string().trim(),
  number: z
    .string()
    .trim()
    .refine((value) => value === '' || /^[A-Za-z0-9._/-]{1,30}$/.test(value), 'Use up to 30 letters, digits, dot, dash or slash.'),
  manufacturedOn: z.string(),
  expiryDate: z.string(),
  mrp: price,
  sellingPrice: price,
})
type Split = z.infer<typeof splitSchema>

export const emptySplit = (): Split => ({ quantity: '', number: '', manufacturedOn: '', expiryDate: '', mrp: '', sellingPrice: '' })

/**
 * `orderLines`: the latest order, for the open quantity and the kind of each line. `isRetry`: these values were sent and their
 * result is unknown, so the open quantity may already count them; the server checks it.
 */
export function receiveSchema(orderLines: OrderLine[], isRetry: (values: unknown) => boolean = () => false) {
  return z
    .object({
      receivedOn: z.string().refine((value) => value <= companyToday(), 'The date cannot be in the future.'),
      challanNumber: z.string().max(40, 'Use up to 40 characters.'),
      notes: z.string().max(1000, 'Use up to 1000 characters.'),
      lines: z.array(z.object({ lineId: z.string(), splits: z.array(splitSchema) })),
    })
    .superRefine((values, context) => {
      const { lines } = values
      const retry = isRetry(values)
      lines.forEach(({ lineId, splits }, index) => {
        const line = orderLines.find((l) => l.id === lineId)
        if (!line) return
        const issue = (split: number, field: keyof Split, message: string) => context.addIssue({ code: 'custom', path: ['lines', index, 'splits', split, field], message })
        const decimals = line.unitDecimals ?? 0
        const pattern = new RegExp(decimals ? `^[0-9]{1,7}(\\.[0-9]{1,${decimals}})?$` : '^[0-9]{1,7}$')
        let total = 0
        let last = -1
        splits.forEach((split, position) => {
          const { quantity, expiryDate, mrp, sellingPrice } = split
          if (quantity === '') {
            if (Object.values(split).some((value) => value !== '')) issue(position, 'quantity', 'Enter the quantity of this entry, or clear it.')
            return
          }
          if (!pattern.test(quantity) || Number(quantity) <= 0) {
            issue(position, 'quantity', decimals ? `Enter a quantity above 0 with at most ${decimals} decimals.` : 'Enter a whole quantity above 0.')
            return
          }
          total += Number(quantity)
          last = position
          if (line.holdingKind === 'batch' && !expiryDate) issue(position, 'expiryDate', 'Enter the expiry date.')
          if (split.manufacturedOn && expiryDate && expiryDate < split.manufacturedOn) issue(position, 'expiryDate', 'The expiry date cannot be before the manufacture date.')
          if (mrp && sellingPrice && Number(sellingPrice) > Number(mrp)) issue(position, 'sellingPrice', 'The selling price cannot be above the MRP.')
        })
        if (!retry && Math.round(total * 1000) > Math.round(line.openQty * 1000)) issue(last, 'quantity', overMessage(line.openQty, line.unitCode))
      })
    })
}
export type ReceiveValues = z.infer<ReturnType<typeof receiveSchema>>

export const overMessage = (open: number, unitCode: string) => `Only ${formatQuantity(open)} ${unitCode} are open on this line.`

export const toReceiveValues = (order: PurchaseOrder): ReceiveValues => ({
  receivedOn: '',
  challanNumber: '',
  notes: '',
  lines: order.lines.filter((line) => line.openQty > 0).map((line) => ({ lineId: line.id, splits: [emptySplit()] })),
})

export function toReceiptBody(purchaseOrderId: string, values: ReceiveValues, orderLines: OrderLine[], photoFileIds: string[]): GoodsReceiptCreate {
  return {
    purchaseOrderId,
    receivedOn: values.receivedOn || null,
    challanNumber: values.challanNumber.trim() || null,
    notes: values.notes.trim() || null,
    photoFileIds,
    lines: values.lines.flatMap(({ lineId, splits }) => {
      const batch = orderLines.find((l) => l.id === lineId)?.holdingKind === 'batch'
      return splits
        .filter((split) => split.quantity !== '')
        .map((split) => ({
          purchaseOrderLineId: lineId,
          quantity: Number(split.quantity),
          holding: {
            number: split.number || null,
            expiryDate: split.expiryDate || null,
            ...(batch && {
              manufacturedOn: split.manufacturedOn || null,
              mrp: split.mrp === '' ? null : Number(split.mrp),
              sellingPrice: split.sellingPrice === '' ? null : Number(split.sellingPrice),
            }),
          },
        }))
    }),
  }
}

/** The line a scanned or typed barcode, SKU or code names. */
export function lineForCode(lines: OrderLine[], code: string) {
  const wanted = code.trim().toLowerCase()
  return lines.find((line) => [line.barcode, line.itemCode].some((value) => value?.toLowerCase() === wanted))
}
