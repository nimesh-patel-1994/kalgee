// UI-034: the fields each feature takes (the catalogue of TS-012 step 6) and the words of the Master Configuration table.
import { z } from 'zod'
import type { components } from '@/api/schema'
import type { Feature, FeatureCode, FeatureSecretName } from './api'

type Settings = components['schemas']['MasterConfigurationSettings']
export type TextName = 'provider' | 'senderId' | 'host' | 'port' | 'fromAddress' | 'username' | 'domain' | 'caName' | 'firmName' | 'caMobile'

interface TextField {
  name: TextName
  label: string
  maxLength: number
  /** Not needed for the feature to be active. */
  optional?: boolean
}

const PROVIDER: TextField = { name: 'provider', label: 'Provider', maxLength: 50 }

export const FEATURE_FIELDS: Partial<Record<FeatureCode, TextField[]>> = {
  whatsapp: [PROVIDER, { name: 'senderId', label: 'Phone number ID', maxLength: 50 }],
  sms: [PROVIDER, { name: 'senderId', label: 'Sender ID', maxLength: 50 }],
  email: [
    { name: 'host', label: 'SMTP host', maxLength: 200 },
    { name: 'port', label: 'Port', maxLength: 5 },
    { name: 'fromAddress', label: 'From address', maxLength: 254 },
    { name: 'username', label: 'User name', maxLength: 200, optional: true },
  ],
  custom_domain: [{ name: 'domain', label: 'Domain', maxLength: 253 }],
  ca_monthly_pack: [
    { name: 'caName', label: 'CA name', maxLength: 120 },
    { name: 'firmName', label: 'Firm name', maxLength: 200 },
    { name: 'caMobile', label: 'CA mobile', maxLength: 16 },
  ],
}

export const hasCaEmails = (code: FeatureCode) => code === 'ca_monthly_pack'
export const MAX_CA_EMAILS = 5

/** Features that need eCommerce in the plan (TS-012 step 6). */
const ECOMMERCE: FeatureCode[] = ['store_razorpay', 'cod', 'custom_domain', 'ecommerce_settings']

export const blockedByPlan = (feature: Feature, ecommerceInPlan: boolean) =>
  feature.inactiveReason === 'not-in-plan' || (!ecommerceInPlan && ECOMMERCE.includes(feature.code))

export const hasDetails = (feature: Feature) => feature.secrets.length > 0 || Boolean(FEATURE_FIELDS[feature.code])

export const SECRET_LABELS: Record<FeatureSecretName, string> = {
  apiKey: 'API key',
  password: 'Password', // secret-scan:ignore (field label)
  keyId: 'Key ID',
  keySecret: 'Key secret',
  webhookSecret: 'Webhook secret',
}

export const REASONS: Record<NonNullable<Feature['inactiveReason']>, string> = {
  'switched-off': 'Switched off',
  'keys-needed': 'Keys needed',
  'fields-needed': 'Details needed',
  'not-in-plan': 'Not in your plan',
  'not-set': 'Not set',
}

/** Why a feature is inactive. The server names the first thing missing (details before keys); say so when a key is missing too. */
export function reasonText(reason: NonNullable<Feature['inactiveReason']>, { secrets }: Feature) {
  const keysToo = reason === 'fields-needed' && secrets.some((s) => s.required && !s.configured)
  return keysToo ? 'Details and keys needed' : REASONS[reason]
}

const text = z.string().trim()
// The server's key rules (FeatureKeyValidators.cs).
const SECRET_RULE = '8 to 500 characters without spaces.'
const secret = text.refine((value) => value === '' || /^\S{8,500}$/.test(value), `Enter ${SECRET_RULE}`)
/** Only the store's Razorpay payments take a key id. */
const keyId = text.refine((value) => value === '' || /^rzp_(test|live)_/.test(value), 'The key id starts with rzp_test_ or rzp_live_.').pipe(secret)

export const secretRule = (name: FeatureSecretName) => (name === 'keyId' ? `Starts with rzp_test_ or rzp_live_, ${SECRET_RULE}` : `Use ${SECRET_RULE}`)
const email = (value: string) => z.email().safeParse(value).success

export const featureSchema = z.object({
  provider: text,
  senderId: text,
  host: text,
  port: text.refine((value) => value === '' || (/^[0-9]{1,5}$/.test(value) && Number(value) >= 1 && Number(value) <= 65535), 'Enter a port from 1 to 65535.'),
  fromAddress: text.refine((value) => value === '' || email(value), 'Enter a valid email address.'),
  username: text,
  domain: text,
  caName: text,
  firmName: text,
  caMobile: text,
  caEmails: z
    .array(z.object({ address: text.refine(email, 'Enter a valid email address.'), cc: z.boolean() }))
    .max(MAX_CA_EMAILS)
    .refine((rows) => rows.length === 0 || rows.some((row) => !row.cc), 'At least one address must not be a copy (CC).'),
  secrets: z.object({ apiKey: secret, password: secret, keyId, keySecret: secret, webhookSecret: secret }),
})
export type FeatureValues = z.infer<typeof featureSchema>

const NO_SECRETS: FeatureValues['secrets'] = { apiKey: '', password: '', keyId: '', keySecret: '', webhookSecret: '' }

export const featureValues = ({ settings }: Feature): FeatureValues => ({
  provider: settings.provider ?? '',
  senderId: settings.senderId ?? '',
  host: settings.host ?? '',
  port: settings.port?.toString() ?? '',
  fromAddress: settings.fromAddress ?? '',
  username: settings.username ?? '',
  domain: settings.domain ?? '',
  caName: settings.caName ?? '',
  firmName: settings.firmName ?? '',
  caMobile: settings.caMobile ?? '',
  caEmails: (settings.caEmails ?? []).map((row) => ({ address: row.address, cc: row.cc ?? false })),
  secrets: NO_SECRETS,
})

/** The fields this feature takes, empty ones as null; `undefined` for a feature without fields. */
export function featureSettings(code: FeatureCode, values: FeatureValues): Settings | undefined {
  const fields = FEATURE_FIELDS[code]
  if (!fields) return undefined
  const sent: Record<string, unknown> = Object.fromEntries(
    fields.map(({ name }) => [name, name === 'port' ? (values.port ? Number(values.port) : null) : values[name] || null]),
  )
  if (hasCaEmails(code)) sent.caEmails = values.caEmails
  return sent as Settings
}
