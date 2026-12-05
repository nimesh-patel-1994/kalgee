// UI-024: one Zod schema per billing form. The rules mirror the contract (the server decides).
import { z } from 'zod'
import { gstinError } from '@/shared/lib/gstin'

const required = (message: string, max: number) => z.string().trim().min(1, message).max(max, `Use at most ${max} characters.`)
const AMOUNT = /^\d{1,12}(\.\d{1,2})?$/
const RATE = /^\d{1,3}(\.\d{1,2})?$/

export const billingSettingsSchema = z.object({
  legalName: required('Enter the legal name.', 200),
  gstin: z
    .string()
    .trim()
    .toUpperCase()
    .refine((value) => !gstinError(value), 'Enter a valid GSTIN (15 characters).'),
  address: required('Enter the address.', 500),
  sac: z.string().trim().regex(/^\d{4,8}$/, 'Enter the SAC code (4 to 8 digits).'),
  // Kept as text, so an empty field is not read as 0.
  taxRate: z
    .string()
    .trim()
    .refine((value) => RATE.test(value) && Number(value) <= 100, 'Enter a GST rate from 0 to 100, with at most two decimal places.'),
  invoicePrefix: z.string().trim().toUpperCase().min(1, 'Enter the invoice number prefix.').regex(/^[A-Z0-9]{1,5}$/, 'Use 1 to 5 letters or digits.'),
})
export type BillingSettingsValues = z.infer<typeof billingSettingsSchema>

export const issueInvoiceSchema = z.object({
  companyId: z.string().min(1, 'Choose a company.'),
  periodStart: z.string().min(1, 'Enter the first day of the period.'),
})
export type IssueInvoiceValues = z.infer<typeof issueInvoiceSchema>

export const paymentSchema = z.object({
  method: z.enum(['bank-transfer', 'upi', 'cheque', 'cash', 'other'], 'Choose how it was paid.'),
  reference: required('Enter the payment reference.', 100),
  paidOn: z.string().min(1, 'Enter the payment date.'),
  amount: z.string().trim().regex(AMOUNT, 'Enter an amount with at most two decimal places.'),
})
export type PaymentValues = z.infer<typeof paymentSchema>
