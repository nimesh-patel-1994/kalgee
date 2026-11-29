// UI-016: between the company record, the form values and the request bodies.
import type { Company, CompanyUpdate } from './api'
import type { CompanyValues } from './schemas'

export const EMPTY: CompanyValues = {
  name: '',
  logoFileId: null,
  gstin: '',
  pan: '',
  address: { line1: '', line2: '', city: '', pincode: '' },
  contactEmail: '',
  contactPhone: '',
  currency: 'INR',
  timezone: 'Asia/Kolkata',
  fyStartMonth: '4',
  initialStatus: 'trial',
}

export const toValues = (company: Company): CompanyValues => ({
  name: company.name,
  logoFileId: company.logoFileId ?? null,
  gstin: company.gstin,
  pan: company.pan,
  address: { ...company.address, line2: company.address.line2 ?? '' },
  contactEmail: company.contactEmail,
  contactPhone: company.contactPhone,
  currency: company.currency,
  timezone: company.timezone,
  fyStartMonth: String(company.fyStartMonth),
  initialStatus: 'trial', // not sent by an edit
})

/** The request fields of the form values (shared by create and edit). */
export function toBody(form: CompanyValues) {
  const { name, logoFileId, gstin, pan, contactEmail, contactPhone, currency, timezone } = form
  const { line2, ...lines } = form.address
  const address = { ...lines, line2: line2 || null }
  return { name, logoFileId, gstin, pan, address, contactEmail, contactPhone, currency, timezone, fyStartMonth: Number(form.fyStartMonth) }
}

/** Only the fields that differ from the stored record, with its version. */
export function toChanges(values: CompanyValues, stored: Company): CompanyUpdate {
  const before: Record<string, unknown> = toBody(toValues(stored))
  const changed = Object.entries(toBody(values)).filter(([key, value]) => JSON.stringify(value) !== JSON.stringify(before[key]))
  return { ...Object.fromEntries(changed), version: stored.version }
}
