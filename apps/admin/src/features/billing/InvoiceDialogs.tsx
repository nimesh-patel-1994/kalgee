// UI-024: the pop-ups of the invoice list: issue, details and manual payment.
import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { applyFieldErrors } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { Details } from '@/features/platform-companies/Details'
import { formatDate, formatDay, formatMoney, formatNumber, todayIn } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { useInvoiceQuery, useIssueInvoiceMutation, useRecordPaymentMutation, type Invoice, type ManualPaymentRequest } from './api'
import { INVOICE_STATUSES, METHODS } from './labels'
import { issueInvoiceSchema, paymentSchema, type IssueInvoiceValues, type PaymentValues } from './schemas'

interface DialogProps {
  /** `done` is true after a successful action. */
  onClose: (done: boolean) => void
  onCloseAutoFocus: (event: Event) => void
}

const CONTENT = 'max-h-[90vh] overflow-y-auto'

export function IssueInvoiceDialog({
  companies,
  defaultCompanyId,
  onOpenSettings,
  onClose,
  onCloseAutoFocus,
}: DialogProps & { companies: [string, string][]; defaultCompanyId: string; onOpenSettings: () => void }) {
  const mutation = useIssueInvoiceMutation()
  const submit = useCreateSubmit(mutation.mutate)
  const form = useForm<IssueInvoiceValues>({ resolver: zodResolver(issueInvoiceSchema), mode: 'onTouched', defaultValues: { companyId: defaultCompanyId, periodStart: '' } })
  const { errors } = form.formState
  const pending = mutation.isPending
  const failure = mutation.isError ? problemOf(mutation.error) : undefined

  const onSubmit = form.handleSubmit((values) =>
    submit(
      values,
      (invoice) => {
        toast.success(`Invoice ${(invoice as Invoice).number} was issued.`)
        onClose(true)
      },
      (refusal) => applyFieldErrors(form, refusal),
    ),
  )

  return (
    <Dialog open onOpenChange={(open) => !open && onClose(false)}>
      <DialogContent className={CONTENT} onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Issue an invoice</DialogTitle>
          <DialogDescription>For the company's subscription, one invoice per period. An issued invoice cannot be changed.</DialogDescription>
        </DialogHeader>
        <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid gap-4">
          {failure?.code === 'billing-settings-missing' ? (
            <FormError className="flex flex-wrap items-center justify-between gap-3">
              <span>Complete these first: save the billing settings.</span>
              <Button type="button" variant="outline" onClick={onOpenSettings}>
                Open billing settings
              </Button>
            </FormError>
          ) : (
            failure && <FormError>{writeMessage(failure)}</FormError>
          )}
          <Controller
            control={form.control}
            name="companyId"
            render={({ field }) => (
              <FormField label="Company" required error={errors.companyId?.message}>
                {(control) => (
                  <Select value={field.value} onValueChange={field.onChange} disabled={pending}>
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue placeholder="Choose a company" />
                    </SelectTrigger>
                    <SelectContent>
                      {companies.map(([id, name]) => (
                        <SelectItem key={id} value={id}>
                          {name}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              </FormField>
            )}
          />
          <FormField label="Period start date" required error={errors.periodStart?.message}>
            {(control) => <Input {...control} {...form.register('periodStart')} type="date" disabled={pending} />}
          </FormField>
          <DialogFooter>
            <Button type="submit" disabled={pending}>
              Issue invoice
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

function InvoiceDetails({ invoiceId }: { invoiceId: string }) {
  const query = useInvoiceQuery(invoiceId)
  if (!query.data) {
    if (!query.isError) return <LoadingRows label="Loading invoice" />
    return <ErrorWithRetry message={`The invoice could not be loaded. ${writeMessage(problemOf(query.error))}`} onRetry={() => void query.refetch()} />
  }
  const invoice = query.data
  return (
    <Details
      items={[
        ['Company', invoice.companyName],
        ['Status', INVOICE_STATUSES[invoice.status].label],
        ['Issue date', formatDay(invoice.issueDate)],
        ['Period', `${formatDay(invoice.periodStart)} to ${formatDay(invoice.periodEnd)}`],
        ['Supplier GSTIN', invoice.supplierGstin],
        ['Recipient GSTIN', invoice.recipientGstin],
        ['Place of supply', invoice.placeOfSupply],
        ['SAC code', invoice.sac],
        ['GST rate', invoice.taxRate === undefined ? undefined : `${formatNumber(invoice.taxRate)}%`],
        ['Taxable value', formatMoney(invoice.taxableValue)],
        ['CGST', formatMoney(invoice.cgst)],
        ['SGST', formatMoney(invoice.sgst)],
        ['IGST', formatMoney(invoice.igst)],
        ['Total', formatMoney(invoice.total)],
        ['Paid on', invoice.paidAt ? formatDate(invoice.paidAt) : 'Not paid'],
      ]}
    />
  )
}

export function InvoiceDetailDialog({ invoice, onClose, onCloseAutoFocus }: DialogProps & { invoice: Invoice }) {
  return (
    <Dialog open onOpenChange={(open) => !open && onClose(false)}>
      <DialogContent className={CONTENT} onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Invoice {invoice.number}</DialogTitle>
          <DialogDescription>The amounts and details as they were on the issue date.</DialogDescription>
        </DialogHeader>
        <InvoiceDetails invoiceId={invoice.id} />
      </DialogContent>
    </Dialog>
  )
}

export function PaymentDialog({ invoice, onClose, onCloseAutoFocus }: DialogProps & { invoice: Invoice }) {
  const mutation = useRecordPaymentMutation(invoice)
  const submit = useCreateSubmit(mutation.mutate)
  const form = useForm<PaymentValues>({
    resolver: zodResolver(paymentSchema),
    mode: 'onTouched',
    // shortcut(UI-024): "today" is the platform's Indian date; upgrade when the platform has its own time zone setting.
    defaultValues: { method: '' as PaymentValues['method'], reference: '', paidOn: todayIn('Asia/Kolkata'), amount: invoice.total.toFixed(2) },
  })
  const { errors } = form.formState
  const pending = mutation.isPending
  const failure = mutation.isError ? problemOf(mutation.error) : undefined

  const onSubmit = form.handleSubmit((values) => {
    const body: ManualPaymentRequest = { ...values, amount: Number(values.amount) }
    submit(
      body,
      () => {
        toast.success(`Payment recorded for invoice ${invoice.number}.`)
        onClose(true)
      },
      (refusal) => {
        if (refusal.code === 'amount-mismatch') {
          form.setError('amount', { type: 'server', message: `The amount must equal the amount due, ${formatMoney(invoice.total)}.` })
        } else applyFieldErrors(form, refusal)
      },
    )
  })

  return (
    <Dialog open onOpenChange={(open) => !open && onClose(false)}>
      <DialogContent className={CONTENT} onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Record a payment</DialogTitle>
          <DialogDescription>
            Invoice {invoice.number} of {invoice.companyName}: {formatMoney(invoice.total)} due. Part payments are not accepted.
          </DialogDescription>
        </DialogHeader>
        <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid gap-4">
          {failure && <FormError>{writeMessage(failure)}</FormError>}
          <Controller
            control={form.control}
            name="method"
            render={({ field }) => (
              <FormField label="Payment method" required error={errors.method?.message}>
                {(control) => (
                  <Select value={field.value} onValueChange={field.onChange} disabled={pending}>
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue placeholder="Choose a method" />
                    </SelectTrigger>
                    <SelectContent>
                      {Object.entries(METHODS).map(([key, text]) => (
                        <SelectItem key={key} value={key}>
                          {text}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              </FormField>
            )}
          />
          <FormField label="Reference" required hint="For example the bank transaction or cheque number." error={errors.reference?.message}>
            {(control) => <Input {...control} {...form.register('reference')} maxLength={100} autoComplete="off" disabled={pending} />}
          </FormField>
          <FormField label="Payment date" required error={errors.paidOn?.message}>
            {(control) => <Input {...control} {...form.register('paidOn')} type="date" disabled={pending} />}
          </FormField>
          <FormField label="Amount (INR)" required error={errors.amount?.message}>
            {(control) => <Input {...control} {...form.register('amount')} inputMode="decimal" autoComplete="off" disabled={pending} />}
          </FormField>
          <DialogFooter>
            <Button type="submit" disabled={pending || failure?.code === 'invoice-not-payable'}>
              Record payment
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
