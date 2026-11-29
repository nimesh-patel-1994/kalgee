// UI-024: the words for invoices and payments.
import type { Invoice, ManualPaymentRequest, Payment } from './api'

export const INVOICE_STATUSES = {
  issued: { label: 'Due', variant: 'outline' },
  paid: { label: 'Paid', variant: 'default' },
} as const satisfies Record<Invoice['status'], unknown>

export const METHODS: Record<ManualPaymentRequest['method'], string> = {
  'bank-transfer': 'Bank transfer',
  upi: 'UPI',
  cheque: 'Cheque',
  cash: 'Cash',
  other: 'Other',
}

export const methodText = (method: string | null | undefined) => (method ? ((METHODS as Record<string, string>)[method] ?? method) : '')

export const CHANNELS: Record<Payment['channel'], string> = { manual: 'Recorded by hand', razorpay: 'Online' }

export const PAYMENT_STATUSES: Record<Payment['status'], string> = { created: 'Started', paid: 'Paid', failed: 'Failed', excess: 'Excess' }
