// UI-082: the delivery challan form's values, rules and request body. The value of the lines is the server's, for information only.
import { z } from 'zod'
import type { SellableProduct } from './api'
import { isQuantity, MAX_LINES } from './invoice-values'
import type { ChallanPurpose, DeliveryChallanCreate } from './returns-api'

export const PURPOSES: [ChallanPurpose, string][] = [
  ['exhibition', 'Exhibition'],
  ['on-approval', 'On approval'],
  ['other', 'Other'],
]
export const purposeLabel = (code: string) => PURPOSES.find(([value]) => value === code)?.[1] ?? code

const lineSchema = z
  .object({ productId: z.string(), stockItemId: z.string(), name: z.string(), unitCode: z.string(), unitDecimals: z.number(), quantity: z.string().trim(), batchId: z.string() })
  .superRefine(({ quantity, unitDecimals }, context) => {
    if (!isQuantity(quantity, unitDecimals)) {
      context.addIssue({ code: 'custom', path: ['quantity'], message: unitDecimals > 0 ? `Enter a quantity above 0 with at most ${unitDecimals} decimals.` : 'Enter a whole quantity above 0.' })
    }
  })

export const challanSchema = (today: string) =>
  z
    .object({
      purpose: z.string().min(1, 'Choose the purpose.'),
      challanDate: z.string().min(1, 'Enter the date.').refine((value) => value <= today, 'The date cannot be in the future.'),
      customerId: z.string(),
      consigneeName: z.string().trim().max(120, 'Use up to 120 characters.'),
      consigneeAddress: z.string().trim().max(400, 'Use up to 400 characters.'),
      notes: z.string().trim().max(500, 'Use up to 500 characters.'),
      lines: z.array(lineSchema).min(1, 'Add at least one product.').max(MAX_LINES),
    })
    .superRefine((values, context) => {
      if (!values.customerId && !values.consigneeName) context.addIssue({ code: 'custom', path: ['consigneeName'], message: 'Enter the consignee name, or choose a customer.' })
    })
export type ChallanValues = z.infer<ReturnType<typeof challanSchema>>

export const emptyChallan = (today: string): ChallanValues => ({ purpose: 'on-approval', challanDate: today, customerId: '', consigneeName: '', consigneeAddress: '', notes: '', lines: [] })

export const challanLineOf = (product: SellableProduct): ChallanValues['lines'][number] => ({
  productId: product.productId,
  stockItemId: product.stockItemId,
  name: product.name,
  unitCode: product.unitCode,
  unitDecimals: product.unitDecimals,
  quantity: '1',
  batchId: '',
})

export function toChallanBody(values: ChallanValues, dateChosen: boolean): DeliveryChallanCreate {
  return {
    purpose: values.purpose as ChallanPurpose,
    // Not chosen: the server dates the challan with the company's today.
    challanDate: (dateChosen && values.challanDate) || null,
    ...(values.customerId ? { customerId: values.customerId } : { consigneeName: values.consigneeName.trim(), consigneeAddress: values.consigneeAddress.trim() || null }),
    notes: values.notes.trim() || null,
    lines: values.lines.map((line) => ({ productId: line.productId, quantity: Number(line.quantity), ...(line.batchId && { batchId: line.batchId }) })),
  }
}
