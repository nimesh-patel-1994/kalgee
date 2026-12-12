// Dummy data of the WB-1.2.2 billing and notification operations, typed by the contract so a contract change breaks the fixtures.
import type { components } from '@/api/schema'
import { company } from './company-fixtures'

type Schemas = components['schemas']

const id = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f14${String(n).padStart(2, '0')}`

export const billingSettings: Schemas['BillingSettings'] = {
  legalName: 'Example Platform Services',
  gstin: '24AAAAA0000A1Z8',
  address: '1 Sample Street, Ahmedabad 380001',
  sac: '998314',
  taxRate: 18,
  invoicePrefix: 'KLG',
}

export const invoice: Schemas['SubscriptionInvoice'] = {
  id: id(1),
  companyId: company.id,
  companyName: company.name,
  number: 'KLG/2627/00001',
  issueDate: '2026-11-23',
  periodStart: '2026-12-01',
  periodEnd: '2026-12-31',
  supplierGstin: billingSettings.gstin,
  recipientGstin: company.gstin,
  placeOfSupply: '24',
  sac: billingSettings.sac,
  taxRate: 18,
  taxableValue: 999,
  cgst: 89.91,
  sgst: 89.91,
  igst: 0,
  total: 1178.82,
  status: 'issued',
  paidAt: null,
}

export const payment: Schemas['SubscriptionPayment'] = {
  id: id(2),
  invoiceId: invoice.id,
  invoiceNumber: invoice.number,
  channel: 'manual',
  method: 'bank-transfer',
  status: 'paid',
  amount: invoice.total,
  reference: 'NEFT-000123',
  paidAt: '2026-11-29T06:00:00Z',
}

export const notification: Schemas['Notification'] = {
  id: id(10),
  type: 'subscription-expiring',
  title: 'Your subscription ends in 3 days',
  body: 'The Starter plan ends on 2 Dec 2026.',
  link: null,
  createdAt: '2026-11-29T03:30:00Z',
  readAt: null,
}

export const preferences: Schemas['NotificationPreferences'] = {
  preferences: [
    { type: 'subscription-expiring', email: true },
    { type: 'subscription-expired', email: true },
    { type: 'payment-received', email: false },
    { type: 'approval-requested', email: true },
    { type: 'approval-decided', email: false },
    { type: 'stock-alerts', email: true },
  ],
}

/** CHG-103: a request waiting for the Company Admin, and the requester's outcome. */
export const approvalRequested: Schemas['Notification'] = {
  id: id(11),
  type: 'approval-requested',
  title: 'Approval needed: stock adjustment',
  body: 'Asha Rao asked to reduce Masala Mix by 40 pcs (₹6,000.00).',
  link: '/approvals',
  createdAt: '2026-12-07T09:30:00Z',
  readAt: null,
}

export const approvalDecided: Schemas['Notification'] = {
  id: id(12),
  type: 'approval-decided',
  title: 'Stock adjustment rejected',
  body: 'Your request to reduce Masala Mix by 40 pcs was rejected: count again before writing off.',
  link: '/stock/adjustments?status=rejected',
  createdAt: '2026-12-07T09:00:00Z',
  readAt: null,
}

/** As GET answers for a user without stored rows: every type at its default (on, except approval decisions). */
export const defaultPreferences: Schemas['NotificationPreferences'] = {
  preferences: [
    { type: 'subscription-expiring', email: true },
    { type: 'subscription-expired', email: true },
    { type: 'payment-received', email: true },
    { type: 'approval-requested', email: true },
    { type: 'approval-decided', email: false },
    { type: 'stock-alerts', email: true },
  ],
}
