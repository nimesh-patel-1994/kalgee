// UI-036 to UI-039: the forms of the catalogue masters and the conversion check, mirroring the contract.
import { z } from 'zod'
import { gstinError, type GstinError } from '@/shared/lib/gstin'

export const NO_CONVERSION = 'none'
const MAX_FACTOR = 1_000_000
const MAX_QUANTITY = 1_000_000_000_000

/** Digits with up to six decimals, above zero and at most a million. */
const isFactor = (value: string) => /^[0-9]{1,7}(\.[0-9]{1,6})?$/.test(value) && Number(value) > 0 && Number(value) <= MAX_FACTOR

export const unitSchema = z
  .object({
    code: z.string().trim().regex(/^[A-Za-z0-9._-]{1,10}$/, 'Enter a code of up to 10 letters, digits, dots, dashes or underscores.'),
    name: z.string().trim().min(1, 'Enter a name.').max(50, 'Use at most 50 characters.'),
    decimals: z.enum(['0', '1', '2', '3']),
    toUnitId: z.string(),
    factor: z.string().trim(),
  })
  .superRefine(({ toUnitId, factor }, context) => {
    if (toUnitId !== NO_CONVERSION && !isFactor(factor)) {
      context.addIssue({ code: 'custom', path: ['factor'], message: 'Enter a number above 0, up to 1000000, with at most 6 decimals.' })
    }
  })
export type UnitValues = z.infer<typeof unitSchema>

export const convertSchema = z.object({
  quantity: z
    .string()
    .trim()
    .refine((value) => /^[0-9]+(\.[0-9]+)?$/.test(value) && Number(value) <= MAX_QUANTITY, 'Enter a quantity of 0 or more.'),
  fromUnitId: z.string().min(1, 'Choose a unit.'),
  toUnitId: z.string().min(1, 'Choose a unit.'),
})
export type ConvertValues = z.infer<typeof convertSchema>

const name = (max: number) => z.string().trim().min(1, 'Enter a name.').max(max, `Use at most ${max} characters.`)
const optional = (max: number) => z.string().trim().max(max, `Use at most ${max} characters.`)

export const NO_PARENT = 'none'

export const categorySchema = z.object({
  name: name(80),
  parentId: z.string(),
  profileCode: z.enum(['food', 'packaged', 'other'], 'Choose a compliance profile.'),
})
export type CategoryValues = z.infer<typeof categorySchema>

export const brandSchema = z.object({ name: name(80) })
export type BrandValues = z.infer<typeof brandSchema>

const GSTIN_MESSAGES: Record<GstinError, string> = {
  format: 'Enter a 15-character GSTIN.',
  'state-code': 'The first two characters of the GSTIN are not a GST state code.',
  'check-character': 'The check character of the GSTIN is wrong. Check the number.',
}

export const supplierSchema = z.object({
  name: name(200),
  gstin: z
    .string()
    .trim()
    .toUpperCase()
    .check((context) => {
      const error = context.value ? gstinError(context.value) : null
      if (error) context.issues.push({ code: 'custom', message: GSTIN_MESSAGES[error], input: context.value })
    }),
  stateCode: z.string().min(1, 'Choose the state.'),
  contactPerson: optional(120),
  phone: z
    .string()
    .trim()
    .refine((value) => value === '' || /^(?=.*[0-9])[0-9+ ()-]{6,16}$/.test(value), 'Enter a phone number of 6 to 16 characters: digits, spaces, + ( ) -.'),
  email: optional(254).refine((value) => value === '' || z.email().safeParse(value).success, 'Enter a valid email address.'),
  address: z.object({
    line1: optional(200),
    line2: optional(200),
    city: optional(100),
    pincode: z
      .string()
      .trim()
      .refine((value) => value === '' || /^[1-9][0-9]{5}$/.test(value), 'Enter a 6-digit pincode.'),
  }),
  paymentTermsDays: z
    .string()
    .trim()
    .refine((value) => /^[0-9]{0,3}$/.test(value) && Number(value) <= 365, 'Enter a number of days from 0 to 365.'),
  active: z.boolean(),
})
export type SupplierValues = z.infer<typeof supplierSchema>
