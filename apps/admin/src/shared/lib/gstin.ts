// UI-016: the GSTIN rules of the server (Kalgee.Domain/Tax/Gstin.cs, TS-005 step 2), checked with the same test vectors.
const ALPHABET = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ'
const FORMAT = /^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$/

export const PAN_FORMAT = /^[A-Z]{5}[0-9]{4}[A-Z]$/

export type GstinError = 'format' | 'state-code' | 'check-character'

/** GST state codes: 01 to 38, 97 and 99 (the seeded `gst_states` list). */
export const isGstStateCode = (code: string) => /^[0-9]{2}$/.test(code) && ((Number(code) >= 1 && Number(code) <= 38) || code === '97' || code === '99')

/** The check character of the first 14 characters: factors 1 and 2 alternate; quotient and remainder by 36 are summed (mod 36). */
export function gstinCheckCharacter(first14: string) {
  let sum = 0
  for (let i = 0; i < first14.length; i++) {
    const product = ALPHABET.indexOf(first14.charAt(i)) * (1 + (i % 2))
    sum += Math.floor(product / 36) + (product % 36)
  }
  return ALPHABET.charAt((36 - (sum % 36)) % 36)
}

/** The first rule the trimmed, upper-cased text breaks, or null for a valid GSTIN. */
export function gstinError(text: string): GstinError | null {
  const value = text.trim().toUpperCase()
  if (!FORMAT.test(value)) return 'format'
  if (!isGstStateCode(value.slice(0, 2))) return 'state-code'
  return gstinCheckCharacter(value.slice(0, 14)) === value.charAt(14) ? null : 'check-character'
}

/** The PAN inside a GSTIN (characters 3 to 12). */
export const panOfGstin = (gstin: string) => gstin.slice(2, 12)
