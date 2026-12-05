// UI-016..UI-018: one Zod schema per form. The company and Admin rules mirror the API validators (the server decides).
import { z } from 'zod'
import { MOBILE } from '@/features/auth/schemas'
import { fullNameSchema } from '@/features/staff/schemas'
import { gstinError, PAN_FORMAT, panOfGstin, type GstinError } from '@/shared/lib/gstin'

const GSTIN_MESSAGES: Record<GstinError, string> = {
  format: 'Enter a 15-character GSTIN.',
  'state-code': 'The first two characters of the GSTIN are not a GST state code.',
  'check-character': 'The check character of the GSTIN is wrong. Check the number.',
}

const required = (message: string, max: number) => z.string().trim().min(1, message).max(max, `Use at most ${max} characters.`)

const email = z.string().trim().min(1, 'Enter the email address.').max(254, 'Use at most 254 characters.').pipe(z.email('Enter a valid email address.'))

function isTimeZone(value: string) {
  try {
    new Intl.DateTimeFormat('en-IN', { timeZone: value })
    return true
  } catch {
    return false
  }
}

export const companySchema = z
  .object({
    name: required('Enter the company name.', 200),
    logoFileId: z.string().nullable(),
    gstin: z
      .string()
      .trim()
      .toUpperCase()
      .check((context) => {
        const error = gstinError(context.value)
        if (error) context.issues.push({ code: 'custom', message: GSTIN_MESSAGES[error], input: context.value })
      }),
    pan: z.string().trim().toUpperCase().regex(PAN_FORMAT, 'Enter a 10-character PAN, for example AAAAA0000A.'),
    address: z.object({
      line1: required('Enter the first address line.', 200),
      line2: z.string().trim().max(200, 'Use at most 200 characters.'),
      city: required('Enter the city.', 100),
      pincode: z.string().trim().regex(/^[1-9][0-9]{5}$/, 'Enter a 6-digit pincode.'),
    }),
    contactEmail: email,
    contactPhone: z
      .string()
      .trim()
      .regex(/^(?=.*[0-9])[0-9+ ()-]{6,16}$/, 'Enter a phone number of 6 to 16 characters: digits, spaces, + ( ) -.'),
    currency: z.string().trim().toUpperCase().regex(/^[A-Z]{3}$/, 'Enter a three-letter currency code.'),
    timezone: z.string().trim().max(64, 'Use at most 64 characters.').refine(isTimeZone, 'Enter a time zone name, for example Asia/Kolkata.'),
    fyStartMonth: z.string(),
    initialStatus: z.enum(['trial', 'active']),
  })
  .refine((value) => gstinError(value.gstin) !== null || !PAN_FORMAT.test(value.pan) || panOfGstin(value.gstin) === value.pan, {
    path: ['pan'],
    message: 'The PAN must equal characters 3 to 12 of the GSTIN.',
    // Checked also while other fields are still wrong.
    when: () => true,
  })
export type CompanyValues = z.infer<typeof companySchema>

export const companyAdminSchema = z.object({
  fullName: fullNameSchema,
  email,
  mobile: z
    .string()
    .trim()
    .refine((value) => value === '' || MOBILE.test(value), 'Enter a 10-digit mobile number.'),
  adminRoleId: z.string().min(1, 'Choose an admin role.'),
})
export type CompanyAdminValues = z.infer<typeof companyAdminSchema>

export const REASON_MIN = 3

export const reasonSchema = z.object({
  reason: z.string().trim().min(REASON_MIN, `Enter at least ${REASON_MIN} characters.`).max(500, 'Use at most 500 characters.'),
})
export type ReasonValues = z.infer<typeof reasonSchema>
