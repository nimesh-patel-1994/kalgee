import { z } from 'zod'
import { MOBILE } from '@/features/auth/schemas'

export const fullNameSchema = z.string().trim().min(1, 'Enter the full name.').max(120, 'Use at most 120 characters.')

export const staffSchema = z.object({
  fullName: fullNameSchema,
  email: z.string().trim().min(1, 'Enter the email address.').max(254, 'Use at most 254 characters.').pipe(z.email('Enter a valid email address.')),
  mobile: z
    .string()
    .trim()
    .refine((value) => value === '' || MOBILE.test(value), 'Enter a 10-digit mobile number.'),
  roleIds: z.array(z.string()).min(1, 'Choose at least one role.').max(10, 'Choose at most 10 roles.'),
  photoFileId: z.string().nullable(),
})
export type StaffValues = z.infer<typeof staffSchema>
