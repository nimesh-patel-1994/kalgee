// UI-038: the unit form and the conversion check, mirroring the contract.
import { z } from 'zod'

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
