// UI-065, UI-066: status words, the order form's rules and the live tax estimate (the server's figures replace it on save).
import { z } from 'zod'
import { todayIn } from '@/shared/lib/format'
import type { PurchaseOrder, PurchaseOrderStatus, PurchaseOrderSummary, PurchaseOrderWrite } from './api'

export const STATUSES: [PurchaseOrderStatus, string][] = [
  ['draft', 'Draft'],
  ['approved', 'Approved'],
  ['partly-received', 'Partly received'],
  ['closed', 'Closed'],
  ['cancelled', 'Cancelled'],
]

/** A draft that waits for, or was refused, approval says so. */
export function orderStatus({ status, approval }: Pick<PurchaseOrderSummary, 'status' | 'approval'>) {
  if (status === 'draft' && approval === 'pending') return { label: 'Waiting for approval', variant: 'outline' as const }
  if (status === 'draft' && approval === 'rejected') return { label: 'Rejected', variant: 'destructive' as const }
  const label = STATUSES.find(([code]) => code === status)?.[1] ?? status
  const variant = status === 'draft' ? ('outline' as const) : status === 'cancelled' ? ('destructive' as const) : status === 'closed' ? ('secondary' as const) : ('default' as const)
  return { label, variant }
}

export const MAX_ORDER_LINES = 100

const today = () => todayIn(Intl.DateTimeFormat().resolvedOptions().timeZone)

const decimal = (pattern: RegExp, max: number, message: string) =>
  z
    .string()
    .trim()
    .refine((value) => pattern.test(value) && Number(value) <= max, message)

const lineSchema = z.object({
  stockItemId: z.string().min(1, 'Choose an item.'),
  quantity: z
    .string()
    .trim()
    .refine((value) => /^[0-9]{1,7}(\.[0-9]{1,3})?$/.test(value) && Number(value) > 0 && Number(value) <= 9_999_999.999, 'Enter a quantity above 0.'),
  rate: decimal(/^[0-9]{1,8}(\.[0-9]{1,4})?$/, 99_999_999.9999, 'Enter a rate with at most 4 decimals.'),
  igstRate: z.string().min(1, 'Choose the GST rate.'),
})

export const orderSchema = z
  .object({
    supplierId: z.string().min(1, 'Choose a supplier.'),
    orderDate: z.string(),
    expectedDate: z.string(),
    notes: z.string().max(1000, 'Use up to 1000 characters.'),
    lines: z.array(lineSchema).min(1).max(MAX_ORDER_LINES),
  })
  .superRefine(({ orderDate, expectedDate, lines }, context) => {
    if (expectedDate && expectedDate < (orderDate || today())) {
      context.addIssue({ code: 'custom', path: ['expectedDate'], message: 'The expected date cannot be before the order date.' })
    }
    lines.forEach(({ stockItemId }, index) => {
      if (stockItemId && lines.findIndex((line) => line.stockItemId === stockItemId) < index) {
        context.addIssue({ code: 'custom', path: ['lines', index, 'stockItemId'], message: 'This item is already on another line.' })
      }
    })
  })
export type OrderValues = z.infer<typeof orderSchema>

export const emptyLine = () => ({ stockItemId: '', quantity: '', rate: '', igstRate: '' })

export const toOrderValues = (order?: PurchaseOrder): OrderValues => ({
  supplierId: order?.supplierId ?? '',
  orderDate: order?.orderDate ?? '',
  expectedDate: order?.expectedDate ?? '',
  notes: order?.notes ?? '',
  lines: order
    ? order.lines.map((line) => ({ stockItemId: line.stockItemId, quantity: String(line.quantity), rate: String(line.rate), igstRate: String(line.tax.igstRate + line.tax.cgstRate + line.tax.sgstRate) }))
    : [emptyLine()],
})

export const toOrderBody = (values: OrderValues): PurchaseOrderWrite => ({
  supplierId: values.supplierId,
  orderDate: values.orderDate || null,
  expectedDate: values.expectedDate || null,
  notes: values.notes.trim() || null,
  lines: values.lines.map((line) => ({ stockItemId: line.stockItemId, quantity: Number(line.quantity), rate: Number(line.rate), igstRate: Number(line.igstRate) })),
})

export const round2 = (value: number) => Math.round((value + Number.EPSILON) * 100) / 100

/** One line as the server rounds it: CGST takes the odd paisa of an intra-state line. */
export function estimateLine(line: { quantity: string; rate: string; igstRate: string }) {
  const taxable = round2((Number(line.quantity) || 0) * (Number(line.rate) || 0))
  const tax = round2((taxable * (Number(line.igstRate) || 0)) / 100)
  const cgst = round2(tax / 2)
  return { taxable, igst: tax, cgst, sgst: round2(tax - cgst), total: round2(taxable + tax) }
}
