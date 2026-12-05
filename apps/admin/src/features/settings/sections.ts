// UI-029: the form of each settings section: its fields, its secrets and how the fields become the request.
import type { PlatformSettings } from '@/features/billing/api'
import type { SecretName, SettingsUpdate } from './api'

export interface Field {
  name: string
  label: string
  hint?: string
  maxLength: number
  numeric?: boolean
  /** Returns what is wrong with a typed value; checked once a field of the section is changed. */
  check?: (value: string) => string | undefined
}

export interface Section {
  id: string
  title: string
  /** The request property of the fields; absent when the section holds secrets only. */
  key?: 'email' | 'sms' | 'whatsapp' | 'bankVerification' | 'retentionDays'
  fields: Field[]
  secrets: [SecretName, string][]
  read: (settings: PlatformSettings) => Record<string, string>
  write?: (values: Record<string, string>) => Partial<SettingsUpdate>
}

const required = (label: string) => (value: string) => (value.trim() ? undefined : `Enter the ${label}.`)
const within = (min: number, max: number) => (value: string) =>
  /^\d+$/.test(value.trim()) && Number(value) >= min && Number(value) <= max ? undefined : `Enter a whole number from ${min} to ${max}.`
const email = (value: string) => (/^\S+@\S+$/.test(value.trim()) ? undefined : 'Enter a valid email address.')
const optional = (value: string) => value.trim() || null

function providerSection(id: string, title: string, key: 'sms' | 'whatsapp' | 'bankVerification', secrets: Section['secrets']): Section {
  return {
    id,
    title,
    key,
    secrets,
    fields: [
      { name: 'provider', label: 'Provider', maxLength: 50, check: required('provider') },
      { name: 'senderId', label: 'Sender ID (optional)', maxLength: 50 },
      { name: 'baseUrl', label: 'Base URL (optional)', maxLength: 300 },
    ],
    read: (settings) => ({
      provider: settings[key]?.provider ?? '',
      senderId: settings[key]?.senderId ?? '',
      baseUrl: settings[key]?.baseUrl ?? '',
    }),
    write: (v) => ({ [key]: { provider: v.provider.trim(), senderId: optional(v.senderId), baseUrl: optional(v.baseUrl) } }),
  }
}

export const SECTIONS: Section[] = [
  {
    id: 'email',
    title: 'Email',
    key: 'email',
    fields: [
      { name: 'host', label: 'SMTP host', maxLength: 200, check: required('host') },
      { name: 'port', label: 'Port', maxLength: 5, numeric: true, check: within(1, 65535) },
      { name: 'from', label: 'Sender address', maxLength: 254, check: email },
      { name: 'user', label: 'User name (optional)', maxLength: 200 },
    ],
    secrets: [['smtpPassword', 'SMTP password']],
    read: (settings) => ({
      host: settings.email?.host ?? '',
      port: settings.email ? String(settings.email.port) : '',
      from: settings.email?.from ?? '',
      user: settings.email?.user ?? '',
    }),
    write: (v) => ({ email: { host: v.host.trim(), port: Number(v.port), from: v.from.trim(), user: optional(v.user) } }),
  },
  providerSection('sms', 'SMS', 'sms', [['smsApiKey', 'SMS API key']]),
  providerSection('whatsapp', 'WhatsApp', 'whatsapp', [['whatsappApiKey', 'WhatsApp API key']]),
  providerSection('bank', 'Bank verification', 'bankVerification', [['bankVerificationApiKey', 'Bank verification API key']]),
  {
    id: 'payments',
    title: 'Online payments',
    fields: [],
    secrets: [
      ['razorpayKeyId', 'Razorpay key ID'],
      ['razorpayKeySecret', 'Razorpay key secret'],
      ['razorpayWebhookSecret', 'Razorpay webhook secret'],
    ],
    read: () => ({}),
  },
  {
    id: 'retention',
    title: 'Data retention',
    key: 'retentionDays',
    fields: [
      {
        name: 'retentionDays',
        label: 'Days kept after offboarding',
        hint: 'From 30 to 3650. Used when an offboarding gives no number of its own.',
        maxLength: 4,
        numeric: true,
        check: within(30, 3650),
      },
    ],
    secrets: [],
    read: ({ retentionDays }) => ({ retentionDays: retentionDays === undefined ? '' : String(retentionDays) }),
    write: (v) => ({ retentionDays: Number(v.retentionDays) }),
  },
]
