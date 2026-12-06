// UI-040: the form values of the default tax, the split of a rate and the worked example (display only).
import { z } from 'zod'
import { formatQuantity } from '@/shared/lib/format'
import type { TaxDefaults, TaxRate } from './api'

export const taxSchema = z.object({
  /** The IGST rate of the chosen entry of the tax master; empty while none is chosen. */
  rate: z.string().min(1, 'Choose the default rate.'),
  pricesIncludeTax: z.boolean(),
})
export type TaxValues = z.infer<typeof taxSchema>

export const toValues = (defaults: TaxDefaults): TaxValues => ({
  rate: typeof defaults.igstRate === 'number' ? String(defaults.igstRate) : '',
  pricesIncludeTax: defaults.pricesIncludeTax,
})

/** The three rates of a tax master entry, from its components. */
export function splitOf(rate: TaxRate) {
  const part = (code: string) => rate.components.find((component) => component.code === code)?.ratePercent ?? 0
  return { cgstRate: part('CGST'), sgstRate: part('SGST'), igstRate: rate.ratePercent }
}

/** A set of rates in words, e.g. "12% (CGST 6 + SGST 6)". */
export const ratesText = (rates: { cgstRate?: number | null; sgstRate?: number | null; igstRate?: number | null }) =>
  `${rates.igstRate}% (CGST ${rates.cgstRate} + SGST ${rates.sgstRate})`

/** A sale within the state on a taxable value of 100, split as the server's calculator splits it (the odd paisa to CGST). */
export function workedExample(ratePercent: number, pricesIncludeTax: boolean) {
  const taxPaise = Math.round(ratePercent * 100)
  const cgstPaise = Math.ceil(taxPaise / 2)
  const amount = (paise: number) => (paise / 100).toFixed(2)
  const parts = `taxable 100.00 + CGST ${amount(cgstPaise)} + SGST ${amount(taxPaise - cgstPaise)}`
  return pricesIncludeTax
    ? `Price ${formatQuantity(100 + ratePercent)} incl. tax → ${parts}`
    : `Price 100 plus tax → ${parts} = ${amount(10_000 + taxPaise)} to pay`
}
