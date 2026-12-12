// The WB-1.2.2 part of the mock API (billing settings, subscription invoices, manual payments and notifications):
// in-memory, dummy data, with bodies typed by the contract so `npm run typecheck` fails when the mock drifts.
import type { Route } from '@playwright/test'
import type { components } from '../src/api/schema.ts'
import { periodEnd } from './mock-subscriptions.ts'

type Schemas = components['schemas']

const uuid = (kind: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f${String(kind).padStart(2, '0')}${String(n).padStart(2, '0')}`

const paise = (value: number) => Math.round((value + Number.EPSILON) * 100) / 100

/** Today in India, as the server decides it. */
const indiaToday = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Kolkata' }).format(new Date())
const addDays = (date: string, days: number) => new Date(Date.parse(date) + days * 86_400_000).toISOString().slice(0, 10)

interface CompanyFacts {
  name: string
  stateCode: string
  subscription?: { startDate: string; endDate: string }
}

export function billingMock({
  companyFacts,
  offboardingOpen,
  onPaid,
}: {
  companyFacts: (companyId: string) => CompanyFacts | undefined
  offboardingOpen: (companyId: string) => boolean
  /** The payment of a period renews the subscription. */
  onPaid: (companyId: string, periodEnd: string) => void
}) {
  // As the server starts: version 0 and no billing section.
  const settings: Schemas['PlatformSettings'] = { secrets: [], version: 0 }
  const invoices: Schemas['SubscriptionInvoice'][] = []
  const payments: (Schemas['SubscriptionPayment'] & { companyId: string })[] = []
  const notifications: Schemas['Notification'][] = [
    { id: uuid(15, 1), type: 'subscription-expiring', title: 'Your subscription ends in 3 days', body: 'Renew the plan to keep access for your whole team, including every counter and branch.', link: null, createdAt: '2026-11-29T03:30:00Z', readAt: null },
    { id: uuid(15, 2), type: 'payment-received', title: 'Payment received', body: 'We received ₹1,178.82.', link: null, createdAt: '2026-11-02T06:00:00Z', readAt: '2026-11-02T08:00:00Z' },
  ]
  let preferences: Schemas['NotificationPreference'][] = [
    { type: 'subscription-expiring', email: true },
    { type: 'subscription-expired', email: true },
    { type: 'payment-received', email: false },
    { type: 'approval-requested', email: true },
    { type: 'approval-decided', email: false },
    { type: 'stock-alerts', email: true },
  ]

  /** Razorpay order id to the invoice it pays. */
  const orders = new Map<string, string>()
  const secretNames = ['smtpPassword', 'smsApiKey', 'whatsappApiKey', 'bankVerificationApiKey', 'razorpayKeyId', 'razorpayKeySecret', 'razorpayWebhookSecret'] as const
  settings.secrets = secretNames.map((name) => ({ name, configured: false }))
  const saveSecret = (name: Schemas['SecretState']['name'], value: string) =>
    Object.assign(settings.secrets.find((s) => s.name === name)!, { configured: true, last4: value.length >= 9 ? value.slice(-4) : null })

  /** An unpaid invoice of the Company Admin's own company, with online payment set up (UI-025). */
  function seedCompanyInvoice(companyId: string, companyName: string) {
    for (const name of ['razorpayKeyId', 'razorpayKeySecret', 'razorpayWebhookSecret'] as const) saveSecret(name, 'dummy-value-1234')
    invoices.unshift({ id: uuid(14, 90), companyId, companyName, number: 'KLG/2627/00090', issueDate: '2026-11-23', periodStart: '2026-12-01', periodEnd: '2026-12-31', taxableValue: 999, cgst: 89.91, sgst: 89.91, igst: 0, total: 1178.82, status: 'issued', paidAt: null })
  }

  /** What the webhook does: only this marks an invoice paid. */
  function confirmPayments() {
    for (const invoiceId of orders.values()) {
      const invoice = invoices.find((i) => i.id === invoiceId)
      if (invoice) Object.assign(invoice, { status: 'paid', paidAt: new Date().toISOString() })
    }
  }

  /** The renewal reminder job. */
  function remind(days: number) {
    notifications.unshift({ id: uuid(15, notifications.length + 1), type: 'subscription-expiring', title: `Renewal reminder: ${days} days left`, body: 'Pay the renewal invoice to keep access.', link: null, createdAt: new Date().toISOString(), readAt: null })
  }

  /** Answers a signed-in request of this part of the API; false when the path is not one of it. */
  async function handle(route: Route, caller: { superAdmin: boolean; asCompany: boolean; companyAdmin?: boolean }): Promise<boolean> {
    const request = route.request()
    const url = new URL(request.url())
    const method = request.method()
    const parts = url.pathname.split('/').slice(2) // after /v1
    const path = parts.join('/')
    const reply = async (status: number, body?: unknown) => {
      await route.fulfill({ status, contentType: status >= 400 ? 'application/problem+json' : 'application/json', body: body === undefined ? '' : JSON.stringify(body) })
      return true
    }
    const problem = (status: number, code: string, title: string, extra: Partial<Schemas['Problem']> = {}) =>
      reply(status, { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-e2e-5', ...extra } satisfies Schemas['Problem'])
    const invalid = (field: string, message: string) =>
      problem(400, 'validation-failed', 'The request is not valid.', { errors: { [field]: [message] } })
    const pageOf = <T>(items: T[]) => {
      const page = Number(url.searchParams.get('page') ?? 1)
      const pageSize = Number(url.searchParams.get('pageSize') ?? 25)
      return { page, pageSize, totalCount: items.length, hasNextPage: page * pageSize < items.length, items: items.slice((page - 1) * pageSize, page * pageSize) }
    }

    // The Super Admin and 'login as' get an empty list; neither may change anything.
    const own = !caller.superAdmin && !caller.asCompany
    if (parts[0] === 'notifications') {
      const mine = own ? notifications : []
      if (path === 'notifications') return reply(200, pageOf(mine) satisfies Schemas['PageNotification'])
      if (path === 'notifications/unread-count') return reply(200, { unread: mine.filter((n) => !n.readAt).length } satisfies Schemas['UnreadCount'])
      if (caller.asCompany) return problem(403, 'forbidden', 'Forbidden')
      const found = mine.filter((n) => path === 'notifications/read-all' || n.id === parts[1])
      if (path !== 'notifications/read-all' && found.length === 0) return problem(404, 'not-found', 'Not found')
      for (const item of found) item.readAt ??= new Date().toISOString()
      return reply(204)
    }
    if (path === 'me/notification-preferences') {
      if (caller.asCompany || (method === 'PUT' && !own)) return problem(403, 'forbidden', 'Forbidden')
      if (method === 'PUT') preferences = (request.postDataJSON() as Schemas['NotificationPreferences']).preferences
      return reply(200, { preferences } satisfies Schemas['NotificationPreferences'])
    }

    if (path.startsWith('company/subscription/invoices')) {
      if (!caller.companyAdmin || caller.asCompany) return problem(403, 'forbidden', 'Forbidden')
      const [, , , invoiceId, verb] = parts
      if (!invoiceId) return reply(200, pageOf(invoices) satisfies Schemas['PageSubscriptionInvoice'])
      const invoice = invoices.find((i) => i.id === invoiceId)
      if (!invoice) return problem(404, 'not-found', 'Not found')
      if (verb === 'pdf') {
        await route.fulfill({ status: 200, contentType: 'application/pdf', body: '%PDF-1.4\n%%EOF' })
        return true
      }
      if (!request.headers()['idempotency-key']) return problem(400, 'validation-failed', 'Idempotency-Key is required.')
      if (invoice.status !== 'issued') return problem(422, 'invoice-not-payable', 'The invoice cannot be paid online.')
      if (!settings.secrets.filter((s) => s.name.startsWith('razorpay')).every((s) => s.configured)) {
        return problem(422, 'online-payment-not-configured', 'Online payment is not set up yet.')
      }
      const orderId = `order_dummy${invoice.id.slice(-4)}`
      orders.set(orderId, invoice.id)
      return reply(201, { orderId, keyId: 'rzp_test_dummy', amountPaise: Math.round(invoice.total * 100), currency: 'INR', invoiceNumber: invoice.number } satisfies Schemas['RazorpayOrder'])
    }

    const isSettings = path === 'platform/settings'
    const isInvoices = parts[0] === 'platform' && parts[1] === 'subscription-invoices'
    const isPayments = parts[0] === 'platform' && parts[1] === 'companies' && parts[3] === 'payments'
    if (!isSettings && !isInvoices && !isPayments) return false
    if (!caller.superAdmin || caller.asCompany) return problem(403, 'forbidden', 'Forbidden')

    if (isPayments) return reply(200, pageOf(payments.filter((p) => p.companyId === parts[2])) satisfies Schemas['PageSubscriptionPayment'])
    if (isSettings) {
      if (method === 'PUT') {
        const body = request.postDataJSON() as Schemas['PlatformSettingsUpdate']
        if (body.version !== settings.version) return problem(409, 'conflict-version', 'This record was changed by someone else.')
        // Sections that are not sent stay; secret values are never returned.
        const { version, secrets = [], ...sections } = body
        for (const secret of secrets) saveSecret(secret.name, secret.value)
        Object.assign(settings, sections, { version: version + 1 })
      }
      return reply(200, settings satisfies Schemas['PlatformSettings'])
    }

    const [, , invoiceId, verb] = parts
    if (!invoiceId) {
      if (method === 'GET') {
        const companyId = url.searchParams.get('companyId')
        const status = url.searchParams.get('status')
        const found = invoices.filter((i) => (!companyId || i.companyId === companyId) && (!status || i.status === status))
        return reply(200, pageOf(found) satisfies Schemas['PageSubscriptionInvoice'])
      }
      const body = request.postDataJSON() as Schemas['IssueInvoiceRequest']
      const billing = settings.billing
      if (!billing) return problem(422, 'billing-settings-missing', 'Billing settings are missing.')
      const company = companyFacts(body.companyId)
      if (!company) return problem(404, 'not-found', 'Not found')
      if (offboardingOpen(body.companyId)) return problem(422, 'offboarding-open', 'Being offboarded')
      const period = company.subscription
      if (!period) return problem(422, 'no-subscription', 'The company has no subscription.')
      if (body.periodStart < period.startDate || body.periodStart > addDays(period.endDate, 1)) {
        return invalid('periodStart', 'Choose a day from the start of the subscription to the day after its end.')
      }
      if (invoices.some((i) => i.companyId === body.companyId && i.periodStart === body.periodStart)) return problem(409, 'invoice-exists', 'This period already has an invoice.')
      // shortcut(UI-024): the mock charges a fixed 999 inside the supplier's state; the real amounts come from the server.
      const tax = paise((999 * billing.taxRate) / 200)
      const end = periodEnd(body.periodStart, 'monthly')
      const invoice: Schemas['SubscriptionInvoice'] = {
        id: uuid(14, invoices.length + 1),
        companyId: body.companyId,
        companyName: company.name,
        number: `${billing.invoicePrefix}/2627/${String(invoices.length + 1).padStart(5, '0')}`,
        issueDate: new Date().toISOString().slice(0, 10),
        periodStart: body.periodStart,
        periodEnd: end,
        supplierGstin: billing.gstin,
        placeOfSupply: company.stateCode,
        sac: billing.sac,
        taxRate: billing.taxRate,
        taxableValue: 999,
        cgst: tax,
        sgst: tax,
        igst: 0,
        total: paise(999 + 2 * tax),
        status: 'issued',
        paidAt: null,
      }
      invoices.unshift(invoice)
      return reply(201, invoice)
    }
    const invoice = invoices.find((i) => i.id === invoiceId)
    if (!invoice) return problem(404, 'not-found', 'Not found')
    if (verb === 'pdf') {
      await route.fulfill({ status: 200, contentType: 'application/pdf', body: '%PDF-1.4\n%%EOF' })
      return true
    }
    if (verb !== 'payments') return reply(200, invoice satisfies Schemas['SubscriptionInvoice'])
    if (!request.headers()['idempotency-key']) return problem(400, 'validation-failed', 'Idempotency-Key is required.')
    const body = request.postDataJSON() as Schemas['ManualPaymentRequest']
    if (body.paidOn > indiaToday()) return invalid('paidOn', 'The payment date cannot be after today.')
    if (invoice.status === 'paid') return problem(422, 'invoice-not-payable', 'This invoice is already paid.')
    if (body.amount !== invoice.total) return problem(422, 'amount-mismatch', 'The amount differs from the amount due.')
    const paidAt = `${body.paidOn}T06:00:00Z`
    Object.assign(invoice, { status: 'paid', paidAt })
    const payment: Schemas['SubscriptionPayment'] = { id: uuid(16, payments.length + 1), invoiceId: invoice.id, invoiceNumber: invoice.number, channel: 'manual', method: body.method, status: 'paid', amount: body.amount, reference: body.reference, paidAt }
    payments.unshift({ ...payment, companyId: invoice.companyId })
    onPaid(invoice.companyId, invoice.periodEnd)
    return reply(201, payment)
  }

  return { handle, seedCompanyInvoice, confirmPayments, remind }
}
