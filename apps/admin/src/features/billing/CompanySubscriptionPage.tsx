// UI-035: the current plan and its usage, above (UI-025) the company's subscription invoices with PDF download and "Pay now" through Razorpay Checkout.
import { useEffect, useState } from 'react'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDay, formatMoney } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { FormError, FormNotice } from '@/shared/ui/form'
import type { Invoice } from './api'
import { useCreateOrderMutation, useDownloadMyInvoiceMutation, useMyInvoicesQuery, useRefreshSubscriptionWhenPaid, useReportedPayments } from './company-api'
import { INVOICE_STATUSES } from './labels'
import { openCheckout } from './razorpay'
import { SubscriptionSummary } from './SubscriptionSummary'

/** How long, and how often, the invoice is read again after the checkout reports success. */
const WAIT_MS = 60_000
const POLL_MS = 3_000

/** The one payment in hand. `params` is the list page that holds the invoice. */
interface Payment {
  invoice: Invoice
  params: { page: number; pageSize: number }
  step: 'starting' | 'checkout' | 'waiting' | 'unconfirmed' | 'closed' | 'failed'
  message?: string
}

function refusal(code: string, message: string) {
  if (code === 'invoice-not-payable') return 'This invoice can no longer be paid online. The list shows its latest status.'
  if (code === 'payment-gateway-error') return 'The payment provider could not be reached. Nothing was charged. Try again.'
  if (code === 'idempotency-in-progress') return 'The payment is still being prepared. Try again in a moment.'
  return message
}

export default function CompanySubscriptionPage() {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const [payment, setPayment] = useState<Payment>()
  const [offline, setOffline] = useState(false)
  const params = toPageParams(pagination)
  const list = useMyInvoicesQuery(params)
  const waiting = payment?.step === 'waiting'
  const watched = useMyInvoicesQuery(payment?.params ?? params, waiting ? { invoiceId: payment.invoice.id, everyMs: POLL_MS } : undefined)
  const paid = Boolean(payment && watched.data?.items.some((i) => i.id === payment.invoice.id && i.status === 'paid'))
  useRefreshSubscriptionWhenPaid(paid)
  const order = useCreateOrderMutation()
  const [reported, report] = useReportedPayments()
  const { mutate: download } = useDownloadMyInvoiceMutation()
  const busy = payment?.step === 'starting' || payment?.step === 'checkout' || (waiting && !paid)

  useEffect(() => {
    if (!waiting || paid) return
    const timer = setTimeout(() => setPayment((current) => current && { ...current, step: 'unconfirmed' }), WAIT_MS)
    return () => clearTimeout(timer)
  }, [waiting, paid])

  /** `at` is the list page that holds the invoice. */
  async function pay(invoice: Invoice, at: Payment['params'] = params) {
    const started: Payment = { invoice, params: at, step: 'starting' }
    setPayment(started)
    try {
      const created = await order.mutateAsync(invoice.id)
      setPayment({ ...started, step: 'checkout' })
      await openCheckout(created, (success) => {
        setPayment({ ...started, step: success ? 'waiting' : 'closed' })
        if (!success) return
        report(invoice.id)
        void list.refetch()
      })
    } catch (error) {
      const problem = problemOf(error)
      if (problem.code === 'online-payment-not-configured') {
        setOffline(true)
        setPayment(undefined)
        return
      }
      const blocked = error instanceof Error && error.message === 'checkout-unavailable'
      setPayment({
        ...started,
        step: 'failed',
        message: blocked ? 'The payment window could not be loaded. Check your connection and try again.' : refusal(problem.code, writeMessage(problem)),
      })
      if (problem.code === 'invoice-not-payable') void list.refetch()
    }
  }

  // The buttons keep their place while a payment runs, so the focus is not lost.
  const columns: Columns<Invoice> = [
    { id: 'number', header: 'Number', cell: ({ row }) => row.original.number },
    { id: 'issueDate', header: 'Issued', cell: ({ row }) => formatDay(row.original.issueDate) },
    { id: 'period', header: 'Period', cell: ({ row }) => `${formatDay(row.original.periodStart)} to ${formatDay(row.original.periodEnd)}` },
    { id: 'total', header: 'Total', cell: ({ row }) => formatMoney(row.original.total) },
    {
      id: 'status',
      header: 'Status',
      cell: ({ row }) => <Badge variant={INVOICE_STATUSES[row.original.status].variant}>{INVOICE_STATUSES[row.original.status].label}</Badge>,
    },
    {
      id: 'actions',
      header: 'Actions',
      cell: ({ row: { original: invoice } }) => (
        <span className="flex gap-2">
          <Button
            type="button"
            variant="outline"
            aria-label={`Download PDF of ${invoice.number}`}
            onClick={() => download(invoice, { onError: (error) => toast.error(`The PDF could not be downloaded. ${writeMessage(problemOf(error))}`) })}
          >
            PDF
          </Button>
          {/* Not offered again while a reported payment waits for its confirmation. */}
          {invoice.status === 'issued' && !offline && (!reported.includes(invoice.id) || (payment?.step === 'waiting' && payment.invoice.id === invoice.id)) && (
            <Button type="button" aria-label={`Pay now: ${invoice.number}`} aria-disabled={busy} onClick={() => !busy && void pay(invoice)}>
              Pay now
            </Button>
          )}
        </span>
      ),
    },
  ]

  function status() {
    if (!payment) return null
    const { number } = payment.invoice
    if (paid) return <FormNotice>Payment received. Invoice {number} is paid.</FormNotice>
    switch (payment.step) {
      case 'starting':
      case 'checkout':
        return <FormNotice>Opening the payment for invoice {number}…</FormNotice>
      case 'waiting':
        return <FormNotice>Waiting for confirmation of the payment for invoice {number}…</FormNotice>
      case 'unconfirmed':
        return (
          <FormNotice className="flex flex-wrap items-center justify-between gap-3">
            <span>We have not received the confirmation for invoice {number} yet. It can take a few minutes. Do not pay again.</span>
            <Button variant="outline" onClick={() => setPayment({ ...payment, step: 'waiting' })}>
              Check again
            </Button>
          </FormNotice>
        )
      case 'closed':
        return (
          <FormNotice className="flex flex-wrap items-center justify-between gap-3">
            <span>The payment for invoice {number} was not completed.</span>
            <Button variant="outline" onClick={() => void pay(payment.invoice, payment.params)}>
              Try again
            </Button>
          </FormNotice>
        )
      case 'failed':
        return <FormError>{payment.message}</FormError>
    }
  }

  function content() {
    if (list.isPending) return <LoadingRows label="Loading invoices" />
    // A failed re-read while waiting keeps the list that is already shown.
    if (!list.data) {
      return <ErrorWithRetry message={`Your invoices could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (list.data.totalCount === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No invoices yet.</p>
    return (
      <DataTable
        label="Your invoices"
        columns={columns}
        rows={list.data.items}
        totalCount={list.data.totalCount}
        pagination={pagination}
        onPaginationChange={setPagination}
      />
    )
  }

  return (
    <>
      <PageHeader title="Subscription and invoices" crumbs={[{ label: 'Home', to: '/' }, { label: 'Subscription' }]} />
      <div className="space-y-4">
        <SubscriptionSummary />
        <h2 className="pt-4 text-lg font-semibold">Invoices</h2>
        {offline && <FormNotice>Online payment is not set up yet. Pay as agreed with the platform; the payment is then recorded for you.</FormNotice>}
        {status()}
        {content()}
      </div>
    </>
  )
}
