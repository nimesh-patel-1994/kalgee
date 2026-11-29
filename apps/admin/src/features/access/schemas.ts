import { z } from 'zod'

export const roleSchema = z.object({
  name: z.string().trim().min(1, 'Enter a name for the role.').max(80, 'Use at most 80 characters.'),
  description: z.string().trim().max(500, 'Use at most 500 characters.'),
  grants: z.array(z.string()),
})
export type RoleValues = z.infer<typeof roleSchema>
