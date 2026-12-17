// UI-033: one Zod schema per settings section, mirroring the contract. Field names are the request's, so server field
// errors land on their field.
import { z } from 'zod'
import { companySchema } from '@/features/platform-companies/schemas'

const { name, logoFileId, address, contactEmail, contactPhone } = companySchema.shape

export const profileSchema = z.object({ name, logoFileId, address, contactEmail, contactPhone })
export type ProfileValues = z.infer<typeof profileSchema>

const optional = (max: number) => z.string().trim().max(max, `Use at most ${max} characters.`)
/** Empty, or the pattern. */
const optionalPattern = (pattern: RegExp, message: string) => z.string().trim().refine((value) => value === '' || pattern.test(value), message)

export const bankSchema = z.object({
  bankName: optional(100),
  branch: optional(100),
  ifsc: z
    .string()
    .trim()
    .toUpperCase()
    .refine((value) => value === '' || /^[A-Z]{4}0[A-Z0-9]{6}$/.test(value), 'Enter an 11-character IFSC, for example ABCD0123456.'),
  accountHolder: optional(120),
  bankAccountNumber: optionalPattern(/^[0-9]{9,18}$/, 'Enter an account number of 9 to 18 digits.'),
})
export type BankValues = z.infer<typeof bankSchema>

export const invoiceSchema = z.object({
  invoicePrefix: z.string().trim().toUpperCase().regex(/^[A-Z0-9]{1,5}$/, 'Enter 1 to 5 capital letters or digits.'),
  invoiceTemplate: z.enum(['standard', 'thermal']),
  fssaiLicenceNumber: optionalPattern(/^[0-9]{14}$/, 'Enter the 14-digit FSSAI licence number.'),
  invoiceTerms: optional(1000),
  upiId: optionalPattern(/^[a-zA-Z0-9.\-_]{2,256}@[a-zA-Z]{2,64}$/, 'Enter a UPI ID such as name@bank.'),
  printBankOnInvoice: z.boolean(),
})
export type InvoiceValues = z.infer<typeof invoiceSchema>

export const MAX_ALERT_STEPS = 3

export const alertSchema = z.object({
  expiryAlertDays: z
    .array(z.object({ days: z.string().trim().refine((value) => /^[0-9]{1,3}$/.test(value) && Number(value) >= 1 && Number(value) <= 365, 'Enter a number of days from 1 to 365.') }))
    .min(1, 'Keep at least one number of days.')
    .max(MAX_ALERT_STEPS)
    .superRefine((rows, context) => {
      rows.forEach(({ days }, index) => {
        if (days !== '' && rows.findIndex((row) => Number(row.days) === Number(days)) < index) {
          context.addIssue({ code: 'custom', path: [index, 'days'], message: 'This number is already in the list.' })
        }
      })
    }),
  approvalValue: z
    .string()
    .trim()
    .refine((value) => /^[0-9]{1,8}(\.[0-9]{1,2})?$/.test(value) && Number(value) <= 99_999_999, 'Enter an amount from 0 to 99999999 with at most 2 decimals.'),
  poApprovalValue: z
    .string()
    .trim()
    .refine((value) => value === '' || (/^[0-9]{1,8}(\.[0-9]{1,2})?$/.test(value) && Number(value) <= 99_999_999), 'Enter an amount from 0 to 99999999, or leave it empty.'),
})
export type AlertValues = z.infer<typeof alertSchema>

export const sessionSchema = z.object({
  idleTimeoutMinutes: z
    .string()
    .trim()
    .refine((value) => value === '' || (/^[0-9]{1,3}$/.test(value) && Number(value) >= 5 && Number(value) <= 240), 'Enter 5 to 240 minutes, or leave it empty.'),
})
export type SessionValues = z.infer<typeof sessionSchema>

export const rmcSchema = z.object({ rmcPriceBasis: z.enum(['latest', 'average', 'batch_actual']) })
export type RmcValues = z.infer<typeof rmcSchema>
