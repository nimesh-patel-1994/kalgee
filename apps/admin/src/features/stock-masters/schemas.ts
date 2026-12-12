// UI-050 to UI-052: the form values of the stock masters and the rules the server applies again (TS-018).
import { z } from 'zod'
import type { components } from '@/api/schema'

type Schemas = components['schemas']

/** The value of an optional choice left empty. */
export const NONE = 'none'

const name = z.string().trim().min(1, 'Enter the name.').max(200, 'Use up to 200 characters.')
const unitId = z.string().min(1, 'Choose a unit.')
const price = z.string().trim().regex(/^(\d{1,8}(\.\d{1,2})?)?$/, 'Enter an amount with up to 2 decimals.')

export const rawMaterialSchema = z.object({
  code: z.string().trim().regex(/^[A-Za-z0-9._-]{1,30}$/, 'Use letters, digits and . _ - only, 1 to 30 characters.'),
  name,
  unitId,
  categoryId: z.string(),
  defaultSupplierId: z.string(),
  price,
  active: z.boolean(),
})

export const packingItemSchema = z.object({ name, kind: z.string().min(1, 'Choose a kind.'), unitId, price, active: z.boolean() })

export const labelSchema = z.object({
  name,
  productId: z.string().min(1, 'Choose a product.'),
  size: z.string().trim().min(1, 'Enter the size.').max(40, 'Use up to 40 characters.'),
  language: z.string().trim().min(1, 'Enter the language.').max(30, 'Use up to 30 characters.'),
  unitId,
  price,
  active: z.boolean(),
})

export const toMoney = (text: string) => (text.trim() === '' ? null : Number(text))
export const toId = (value: string) => (value === NONE ? null : value)

export const PACKING_KINDS: [Schemas['PackingKind'], string][] = [
  ['box', 'Box'],
  ['pouch', 'Pouch'],
  ['bottle', 'Bottle'],
  ['cap', 'Cap'],
  ['carton', 'Carton'],
  ['other', 'Other'],
]

/** The options of a choice, keeping the stored one when the list does not (or may not be read to) hold it. */
export function choices<T extends { id: string }>(list: T[] | undefined, text: (item: T) => string, current?: [id: string, text: string]) {
  const options = (list ?? []).map((item): [string, string] => [item.id, text(item)])
  if (current && !options.some(([id]) => id === current[0])) options.unshift(current)
  return options
}

export const unitHint = (locked: boolean, failed: boolean) => {
  if (locked) return 'The unit cannot change once there is stock.'
  return failed ? 'The units could not be loaded.' : undefined
}
