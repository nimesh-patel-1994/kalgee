// UI-004..UI-006: one Zod schema per form; the form types are inferred from them.
import { z } from 'zod'

// SEC-UI-004: no `eval` under the app's CSP. Zod otherwise probes `new Function` to compile object parsers.
z.config({ jitless: true })

export const MOBILE = /^(\+91)?[0-9]{10}$/ // Indian mobile, optional +91 (TS-002); the server normalises it

const identifier = z
  .string()
  .trim()
  .min(1, 'Enter your email or mobile number.')
  .max(254, 'Enter a valid email or a 10-digit mobile number.')
  .refine((value) => MOBILE.test(value) || z.email().safeParse(value).success, 'Enter a valid email or a 10-digit mobile number.')

// TS-002 / OQ-T3: 8 to 128 characters, no composition rules.
const newPassword = z.string().min(1, 'Enter the new password.').min(8, 'Use at least 8 characters.').max(128, 'Use at most 128 characters.') // secret-scan:ignore (dummy test value or field name, not a secret)

const confirmed = (value: { newPassword: string; confirmPassword: string }) => value.newPassword === value.confirmPassword
const mismatch = { path: ['confirmPassword'], message: 'The passwords do not match.' }

export const loginSchema = z.object({
  identifier,
  password: z.string().min(1, 'Enter your password.').max(128, 'Use at most 128 characters.'),
})
export type LoginValues = z.infer<typeof loginSchema>

export const forgotPasswordSchema = z.object({ identifier })
export type ForgotPasswordValues = z.infer<typeof forgotPasswordSchema>

export const resetPasswordSchema = z.object({ newPassword, confirmPassword: z.string().min(1, 'Confirm the new password.') }).refine(confirmed, mismatch)
export type ResetPasswordValues = z.infer<typeof resetPasswordSchema>

export const changePasswordSchema = z
  .object({
    currentPassword: z.string().min(1, 'Enter your current password.').max(128, 'Use at most 128 characters.'),
    newPassword,
    confirmPassword: z.string().min(1, 'Confirm the new password.'),
  })
  .refine(confirmed, mismatch)
export type ChangePasswordValues = z.infer<typeof changePasswordSchema>
