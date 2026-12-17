// Dummy data of the WB-1.3.1 operations, typed by the contract so a contract change breaks the fixtures. Used by the
// unit tests (MSW) and by the mocked browser journeys, so it imports types only.
import type { components } from '../api/schema.ts'

type Schemas = components['schemas']
type Feature = Schemas['MasterConfigurationFeature']
type Code = Schemas['FeatureCode']

const uuid = (kind: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f${String(kind).padStart(2, '0')}${String(n).padStart(2, '0')}`

export const companyProfile: Schemas['CompanyProfile'] = {
  id: uuid(1, 1),
  name: 'Sunrise Foods',
  logoFileId: null,
  gstin: '24AAAAA0000A1Z8',
  pan: 'AAAAA0000A',
  stateCode: '24',
  stateName: 'Gujarat',
  address: { line1: '12 Market Road', line2: null, city: 'Ahmedabad', pincode: '380001' },
  contactEmail: 'office@sunrise.example.test',
  contactPhone: '+91 79 4000 0000',
  currency: 'INR',
  timezone: 'Asia/Kolkata',
  fyStartMonth: 4,
  version: 7,
}

export const companySettings: Schemas['CompanySettings'] = {
  fssaiLicenceNumber: null,
  bank: { bankName: 'Example Co-operative Bank', branch: 'Navrangpura', ifsc: 'ABCD0123456', accountHolder: 'Sunrise Foods', accountNumber: { configured: true, last4: '4321' } },
  invoiceTemplate: 'standard',
  invoicePrefix: 'INV',
  printBankOnInvoice: true,
  invoiceNumberExample: 'INV/2627/00001',
  expiryAlertDays: [30, 15, 7],
  approvalValue: 5000,
  idleTimeoutMinutes: null,
  effectiveIdleTimeoutMinutes: 30,
  rmcPriceBasis: 'average',
  stockRules: { fefo: true, negativeStockAllowed: false },
  updatedAt: null,
  version: 3,
}

const feature = (code: Code, group: Feature['group'], name: string, keys: Schemas['FeatureSecretName'][] = []): Feature => ({
  code,
  group,
  name,
  enabled: false,
  active: false,
  inactiveReason: 'switched-off',
  missing: [],
  editable: true,
  settings: {},
  secrets: keys.map((key) => ({ name: key, configured: false, last4: null, required: true })),
  updatedAt: null,
  version: 0,
})

/** Which settings a feature needs to be active (TS-012 step 6). */
const NEEDED: Partial<Record<Code, (keyof Schemas['MasterConfigurationSettings'])[]>> = {
  whatsapp: ['provider', 'senderId'],
  sms: ['provider', 'senderId'],
  email: ['host', 'port', 'fromAddress'],
  custom_domain: ['domain'],
  ca_monthly_pack: ['caName', 'firmName', 'caMobile', 'caEmails'],
}
const ECOMMERCE: Code[] = ['store_razorpay', 'cod', 'custom_domain', 'ecommerce_settings']

/** The server's active rule (TS-012 step 7), first match wins. */
export function evaluate(item: Feature, ecommerceInPlan: boolean): Feature {
  const fields = (NEEDED[item.code] ?? []).filter((name) => {
    const value = item.settings[name]
    return value === undefined || value === null || value === '' || (Array.isArray(value) && value.length === 0)
  })
  const keys = item.secrets.filter((s) => s.required && !s.configured).map((s) => s.name)
  const reason: Feature['inactiveReason'] = !item.enabled
    ? 'switched-off'
    : !ecommerceInPlan && ECOMMERCE.includes(item.code)
      ? 'not-in-plan'
      : fields.length
        ? 'fields-needed'
        : keys.length
          ? 'keys-needed'
          : null
  return { ...item, active: reason === null, inactiveReason: reason, missing: reason === 'fields-needed' ? fields : reason === 'keys-needed' ? keys : [] }
}

/** The twelve features in their fixed order; `ecommerceInPlan` is false, so the store features are blocked. */
export function masterConfiguration(): Schemas['MasterConfiguration'] {
  const whatsapp = { ...feature('whatsapp', 'messaging', 'WhatsApp', ['apiKey']), settings: { provider: 'Example Chat', senderId: '100000000001' } }
  return {
    secretStoreConfigured: true,
    ecommerceInPlan: false,
    features: [
      whatsapp,
      feature('sms', 'messaging', 'SMS', ['apiKey']),
      feature('email', 'messaging', 'Email', ['password']),
      feature('store_razorpay', 'payments', 'Store Razorpay payments', ['keyId', 'keySecret', 'webhookSecret']),
      feature('cod', 'payments', 'Cash on delivery'),
      feature('custom_domain', 'website', 'Custom domain'),
      feature('ecommerce_settings', 'website', 'eCommerce settings'),
      feature('production_rmc', 'modules', 'Production / RMC'),
      feature('payroll', 'modules', 'Payroll'),
      { ...feature('default_tax', 'tax', 'Default company tax'), editable: false, inactiveReason: 'not-set' },
      feature('ca_monthly_pack', 'ca', 'Monthly CA pack'),
      feature('ca_include_salary', 'ca', 'Include salary in the CA pack'),
    ],
  }
}

/** The server's refusal of badly formed keys (FeatureKeyValidators.cs), by field path; undefined when all are fine. */
export function keyErrors(body: Schemas['MasterConfigurationFeatureUpdate']): Record<string, string[]> | undefined {
  const errors = (body.secrets ?? []).flatMap(({ name, value }, index) => {
    const message =
      name === 'keyId' && !/^rzp_(test|live)_/.test(value)
        ? 'The key id starts with rzp_test_ or rzp_live_.'
        : /^\S{8,500}$/.test(value)
          ? undefined
          : 'Enter 8 to 500 characters without spaces.'
    return message ? [[`secrets[${index}].value`, [message]] as [string, string[]]] : []
  })
  return errors.length ? Object.fromEntries(errors) : undefined
}

/** The server's answer to `updateMasterConfigurationFeature`: only the last four characters of a key come back. */
export function saveFeature(item: Feature, body: Schemas['MasterConfigurationFeatureUpdate'], ecommerceInPlan: boolean): Feature {
  const secrets = item.secrets.map((state) => {
    const written = body.secrets?.find((s) => s.name === state.name)
    return written ? { ...state, configured: true, last4: written.value.slice(-4) } : state
  })
  return evaluate({ ...item, enabled: body.enabled, settings: body.settings ?? item.settings, secrets, version: item.version + 1 }, ecommerceInPlan)
}

export const mySubscription: Schemas['MySubscription'] = {
  subscription: {
    id: uuid(12, 1),
    planId: uuid(11, 1),
    planName: 'Starter',
    planType: 'inventory',
    cycle: 'monthly',
    status: 'active',
    startDate: '2026-11-01',
    endDate: '2026-11-30',
    graceDays: 3,
    price: 999,
    limits: { maxStaff: 5, maxProducts: 500, maxOrdersPerMonth: null, apiRequestsPerMinute: null, ecommerce: false, modules: ['staff', 'roles', 'products'] },
    cancelAtEnd: false,
    pausedOn: null,
    version: 1,
  },
  renewalDate: '2026-12-01',
  usage: { staff: { used: 3, max: 5 }, products: { used: 0, max: 500 }, ordersThisMonth: { used: 0, max: null }, storageBytes: 1_572_864 },
}

export const unitId = (n: number) => uuid(20, n)

const unit = (n: number, code: string, name: string, decimals: number, conversion?: [number, string, number]): Schemas['Unit'] => ({
  id: unitId(n),
  code,
  name,
  decimals,
  conversion: conversion ? { id: uuid(21, n), toUnitId: unitId(conversion[0]), toUnitCode: conversion[1], factor: conversion[2] } : null,
  version: 1,
})

/** By code, as the server sorts them; includes a long name and a six-decimal factor. */
export const units = (): Schemas['Unit'][] => [
  unit(1, 'box', 'Box', 0, [4, 'pcs', 12]),
  unit(2, 'g', 'Gram', 0, [3, 'kg', 0.001]),
  unit(3, 'kg', 'Kilogram', 3),
  unit(4, 'pcs', 'Pieces', 0),
  unit(5, 'sack-50', 'Sack of fifty kilograms from the wholesale godown', 2),
]

/** The server's conversion (TS-013 step 3); undefined where it answers `no-conversion`. */
export function convert(all: Schemas['Unit'][], quantity: number, fromUnitId: string, toUnitId: string): Schemas['UnitConversionResult'] | undefined {
  const from = all.find((u) => u.id === fromUnitId)
  const to = all.find((u) => u.id === toUnitId)
  if (!from || !to) return undefined
  const shared = from.conversion && to.conversion && from.conversion.toUnitId === to.conversion.toUnitId
  const [path, value]: [Schemas['UnitConversionResult']['path'], number | undefined] =
    from.id === to.id
      ? ['same', quantity]
      : from.conversion?.toUnitId === to.id
        ? ['direct', quantity * from.conversion.factor]
        : to.conversion?.toUnitId === from.id
          ? ['inverse', quantity / to.conversion.factor]
          : shared
            ? ['via-base', (quantity * (from.conversion?.factor ?? 0)) / (to.conversion?.factor ?? 1)]
            : ['direct', undefined]
  if (value === undefined) return undefined
  const result = Number(value.toFixed(to.decimals))
  return { quantity, fromUnitCode: from.code, toUnitCode: to.code, result, rounded: result !== value, path }
}
