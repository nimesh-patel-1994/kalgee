// UI-082: invoices the sold units of a delivery challan. The stock already left with the challan, so saving moves none; tax and totals are the server's preview.
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useState } from 'react'
import { useFieldArray, useForm, useWatch } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { toast } from 'sonner'
import { z } from 'zod'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { isUnknown } from '@/features/purchasing/payment-values'
import { companyToday } from '@/features/purchasing/receive-values'
import { ChoiceField } from '@/shared/choice-field'
import { formatMoney, formatQuantity } from '@/shared/lib/format'
import { SaveProblem } from '@/shared/save-problem'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { TextLink } from '@/shared/ui/text-link'
import { UnsavedGuard } from '@/shared/unsaved-guard'
import { useDebounced } from '@/shared/use-debounced'
import { useCreateInvoiceMutation, usePreviewQuery, type Customer, type SalesInvoice, type SalesInvoiceCreate, type BillType } from './api'
import { CustomerPicker } from './CustomerPicker'
import { allowsWalkIn, BILL_TYPES, billTypeLabel, batchLabel, FIRST_DATE, lineMessage } from './invoice-values'
import { useChallanQuery, type DeliveryChallan } from './returns-api'

const QUANTITY = /^[0-9]{1,9}(\.[0-9]{1,3})?$/
const RATE = /^[0-9]{1,8}(\.[0-9]{1,4})?$/
const MONEY = /^[0-9]{1,8}(\.[0-9]{1,2})?$/

const schemaFor = (open: DeliveryChallan['lines'], today: string) =>
  z
    .object({
      billType: z.string(),
      invoiceDate: z
        .string()
        .min(1, 'Enter the date.')
        .refine((value) => value >= FIRST_DATE, 'The date cannot be before 1 July 2017.')
        .refine((value) => value <= today, 'The date cannot be in the future.'),
      customerId: z.string(),
      walkInName: z.string().trim().max(120, 'Use up to 120 characters.'),
      lines: z.array(
        z.object({
          deliveryChallanLineId: z.string(),
          quantity: z.string().trim(),
          rate: z.string().trim(),
          discount: z.string().trim(),
        }),
      ),
    })
    .superRefine((values, context) => {
      if (!allowsWalkIn(values.billType) && !values.customerId)
        context.addIssue({
          code: 'custom',
          path: ['customerId'],
          message: `Choose a customer for this bill type (${billTypeLabel(values.billType)}).`,
        })
      let any = false
      for (const [index, line] of values.lines.entries()) {
        const issue = (path: string, message: string) =>
          context.addIssue({
            code: 'custom',
            path: ['lines', index, path],
            message,
          })
        if (line.rate && !RATE.test(line.rate)) issue('rate', 'Enter a rate with at most 4 decimals.')
        if (line.discount && !MONEY.test(line.discount)) issue('discount', 'Enter an amount with at most 2 decimals.')
        if (line.quantity === '' || Number(line.quantity) === 0) continue
        any = true
        const left = open[index]!.openQty
        if (!QUANTITY.test(line.quantity)) issue('quantity', 'Enter a quantity with at most 3 decimals.')
        else if (Number(line.quantity) > left) issue('quantity', `Only ${formatQuantity(left)} ${open[index]!.unitCode} are still open.`)
      }
      if (!any)
        context.addIssue({
          code: 'custom',
          path: ['lines'],
          message: 'Enter a quantity for at least one line.',
        })
    })
type Values = z.infer<ReturnType<typeof schemaFor>>

function Form({ challan }: { challan: DeliveryChallan }) {
  // The challan names its customer and, for one, the consignee is the customer's name: no read of the customer is needed.
  const customerOfChallan = challan.customerId ? { id: challan.customerId, name: challan.consigneeName } : undefined
  const navigate = useNavigate()
  const [today] = useState(companyToday)
  const canViewCustomers = usePermission('customers', 'view')
  const create = useCreateInvoiceMutation()
  const submit = useCreateSubmit<SalesInvoiceCreate, SalesInvoice>(create.mutate)
  const [customer, setCustomer] = useState<Customer | undefined>()
  const [created, setCreated] = useState<string>()
  const [lineErrors, setLineErrors] = useState<Record<number, string>>({})
  // The lines are fixed when the form opens.
  const [openIds] = useState(() => challan.lines.filter((line) => line.openQty > 0).map((line) => line.id))
  const open = openIds.map((id) => challan.lines.find((line) => line.id === id)!)
  const form = useForm<Values>({
    resolver: zodResolver(schemaFor(open, today)),
    mode: 'onTouched',
    defaultValues: {
      billType: customerOfChallan ? 'credit' : 'cash',
      invoiceDate: today,
      customerId: customerOfChallan?.id ?? '',
      walkInName: customerOfChallan ? '' : challan.consigneeName,
      lines: open.map((line) => ({
        deliveryChallanLineId: line.id,
        quantity: '',
        rate: '',
        discount: '',
      })),
    },
  })
  const { errors, isDirty, dirtyFields } = form.formState
  const lines = useFieldArray({ control: form.control, name: 'lines' })
  const values = useWatch({ control: form.control }) as Values
  const dateChosen = Boolean(dirtyFields.invoiceDate)
  const failure = create.error ? problemOf(create.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)
  const disabled = create.isPending || Boolean(created)

  /** The request for the lines that have a quantity, or nothing while an entry is unfinished. */
  const bodyOf = (entered: Values): SalesInvoiceCreate => {
    const walkInName = entered.walkInName.trim()
    return {
      billType: entered.billType as BillType,
      invoiceDate: (dateChosen && entered.invoiceDate) || null,
      ...(entered.customerId ? { customerId: entered.customerId } : walkInName ? { walkIn: { name: walkInName } } : {}),
      deliveryChallanId: challan.id,
      lines: entered.lines
        .filter((line) => line.quantity !== '' && Number(line.quantity) !== 0)
        .map((line) => ({
          deliveryChallanLineId: line.deliveryChallanLineId,
          quantity: Number(line.quantity),
          rate: line.rate ? Number(line.rate) : null,
          discount: Number(line.discount) || 0,
        })),
    }
  }
  const ready = schemaFor(open, today).safeParse(values).success && (allowsWalkIn(values.billType) || Boolean(values.customerId))
  const settled = useDebounced(ready ? JSON.stringify(bodyOf(values)) : '', 400)
  const previewQuery = usePreviewQuery(settled ? (JSON.parse(settled) as SalesInvoiceCreate) : undefined)
  const preview = ready ? previewQuery.data?.preview : undefined
  // The preview counts the lines that have a quantity; each belongs to the open line at that place.
  const chosenIndexes = values.lines.flatMap((line, index) => (line.quantity !== '' && Number(line.quantity) !== 0 ? [index] : []))
  const problemsOf = (index: number) => (preview?.problems ?? []).filter((p) => chosenIndexes[p.requestLineIndex] === index).map(lineMessage)
  const short = preview?.problems.some(({ code }) => code === 'insufficient-stock' || code === 'batch-expired')

  // Leaves once the guard knows that nothing is unsaved any more.
  useEffect(() => {
    if (created) void navigate(`/sales/invoices/${created}`, { replace: true })
  }, [created, navigate])

  const pickCustomer = (next: Customer | undefined) => {
    setCustomer(next)
    form.setValue('customerId', next?.id ?? '', {
      shouldDirty: true,
      shouldValidate: form.formState.isSubmitted,
    })
  }

  const refused = (problem: AppProblem) => {
    const chosen = form.getValues('lines').filter((line) => line.quantity !== '' && Number(line.quantity) !== 0)
    const named = problem.lineIndex === undefined ? undefined : open.findIndex((line) => line.id === chosen[problem.lineIndex!]?.deliveryChallanLineId)
    if (named !== undefined && named >= 0) setLineErrors({ [named]: problem.detail ?? problem.title })
    else if (problem.code === 'customer-required' || problem.code === 'customer-inactive')
      form.setError('customerId', {
        type: 'server',
        message: problem.detail ?? problem.title,
      })
    else applyFieldErrors(form, problem)
  }

  const onSubmit = form.handleSubmit((entered) => {
    setLineErrors({})
    submit(
      bodyOf(entered),
      (invoice) => {
        toast.success(`Invoice saved: ${invoice.number}.`)
        setCreated(invoice.id)
      },
      refused,
    )
  })

  const totals: [string, number][] = preview
    ? [
        ['Taxable', preview.taxableTotal],
        ...(preview.supplyType === 'inter-state'
          ? ([['IGST', preview.igstTotal]] as [string, number][])
          : ([
              ['CGST', preview.cgstTotal],
              ['SGST', preview.sgstTotal],
            ] as [string, number][])),
        ['Round-off', preview.roundOff],
        ['Total', preview.grandTotal],
      ]
    : []
  const shown = failure && !unknown && !(failure.lineIndex !== undefined && Object.keys(lineErrors).length > 0)

  return (
    <form noValidate aria-label="Invoice from challan" onSubmit={(event) => void onSubmit(event)} aria-busy={create.isPending} className="grid max-w-4xl grid-cols-1 gap-4">
      <p role="note" className="rounded-lg border bg-muted p-3 text-sm">
        Invoice for {challan.number}. Stock already left with the challan: saving this invoice does not move stock again.
      </p>
      <div className="grid grid-cols-1 items-start gap-4 sm:grid-cols-2">
        <ChoiceField form={form} name="billType" label="Bill type" required options={BILL_TYPES} disabled={disabled} />
        <FormField label="Invoice date" required error={errors.invoiceDate?.message}>
          {(control) => <Input {...control} {...form.register('invoiceDate')} type="date" min={FIRST_DATE} max={today} disabled={disabled} />}
        </FormField>
      </div>
      {customerOfChallan ? (
        <p className="rounded-lg border p-3">
          Customer: <span className="font-medium">{customerOfChallan.name}</span> (the customer of the challan)
        </p>
      ) : (
        <>
          {canViewCustomers && <CustomerPicker customer={customer} required={!allowsWalkIn(values.billType)} error={errors.customerId?.message} disabled={disabled} onPick={pickCustomer} />}
          {!customer && allowsWalkIn(values.billType) && (
            <FormField label="Buyer name" hint="Cash customer if left empty." error={errors.walkInName?.message}>
              {(control) => <Input {...control} {...form.register('walkInName')} maxLength={120} autoComplete="off" disabled={disabled} />}
            </FormField>
          )}
        </>
      )}
      {lines.fields.map((field, index) => {
        const line = open[index]!
        return (
          <fieldset key={field.id} className="grid min-w-0 items-start gap-4 rounded-lg border p-4 sm:grid-cols-3">
            <legend className="px-1 font-medium">{line.itemName}</legend>
            <p className="text-sm sm:col-span-3">
              {batchLabel(line)}. Sent {formatQuantity(line.quantity)} {line.unitCode}, {formatQuantity(line.openQty)} still open.
            </p>
            <FormField label={`Quantity sold (${line.unitCode})`} error={lineErrors[index] ?? errors.lines?.[index]?.quantity?.message}>
              {(control) => <Input {...control} {...form.register(`lines.${index}.quantity`)} inputMode="decimal" maxLength={13} autoComplete="off" disabled={disabled} />}
            </FormField>
            <FormField label="Rate (₹)" hint={`Empty uses ${formatMoney(line.rate)}.`} error={errors.lines?.[index]?.rate?.message}>
              {(control) => <Input {...control} {...form.register(`lines.${index}.rate`)} inputMode="decimal" maxLength={13} autoComplete="off" disabled={disabled} />}
            </FormField>
            <FormField label="Discount (₹)" error={errors.lines?.[index]?.discount?.message}>
              {(control) => <Input {...control} {...form.register(`lines.${index}.discount`)} inputMode="decimal" maxLength={11} autoComplete="off" disabled={disabled} />}
            </FormField>
            {problemsOf(index).length > 0 && <FormError className="sm:col-span-3">{problemsOf(index).join(' ')}</FormError>}
          </fieldset>
        )
      })}
      {errors.lines?.message && <FormError>{errors.lines.message}</FormError>}
      <section aria-label="Preview" className="grid grid-cols-1 gap-3 rounded-lg border bg-card p-4">
        <h2 className="text-lg font-semibold">Preview</h2>
        {!ready && <p className="text-muted-foreground">Enter the quantity sold on at least one line to see the tax and total.</p>}
        {ready && previewQuery.isError && (
          <FormError className="flex flex-wrap items-center justify-between gap-3">
            <span>The preview could not be calculated. {writeMessage(problemOf(previewQuery.error))}</span>
            <Button type="button" variant="outline" onClick={() => void previewQuery.refetch()}>
              Retry
            </Button>
          </FormError>
        )}
        {ready && !preview && !previewQuery.isError && <p role="status">Calculating…</p>}
        {preview && (
          <>
            <p>Invoice type: {preview.invoiceType.toUpperCase()}</p>
            {/* Figures that leave goods out would read as the bill's amount. */}
            {short ? (
              <p role="status">The totals are not shown while a line is short of stock or its batch has expired.</p>
            ) : (
              <dl className="grid grid-cols-[1fr_auto] gap-x-6 gap-y-1">
                {totals.map(([term, value]) => (
                  <div key={term} className={term === 'Total' ? 'contents font-semibold' : 'contents'}>
                    <dt>{term}</dt>
                    <dd className="text-right">{formatMoney(value)}</dd>
                  </div>
                ))}
              </dl>
            )}
          </>
        )}
      </section>
      {shown && <SaveProblem problem={failure} onReload={() => void previewQuery.refetch()} prefix="The invoice was not saved." />}
      {failure && unknown && (
        <FormError className="flex flex-wrap items-center justify-between gap-3">
          <span>
            Not sure it was saved. Check the <TextLink to="/sales/invoices">invoice list</TextLink> before trying again.
          </span>
          <Button type="submit" variant="outline" disabled={disabled}>
            Try again
          </Button>
        </FormError>
      )}
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="lg" disabled={disabled || Boolean(short)}>
          {create.isPending ? 'Saving…' : 'Save invoice'}
        </Button>
        <Button asChild variant="outline" size="lg">
          <Link to={`/sales/challans/${challan.id}`}>Cancel</Link>
        </Button>
      </div>
      <UnsavedGuard when={isDirty && !created} />
    </form>
  )
}

export function ChallanInvoiceForm({ deliveryChallanId }: { deliveryChallanId: string }) {
  const challan = useChallanQuery(deliveryChallanId)
  if (challan.isError) return <ErrorWithRetry message={`The delivery challan could not be loaded. ${writeMessage(problemOf(challan.error))}`} onRetry={() => void challan.refetch()} />
  if (!challan.data) return <LoadingRows label="Loading delivery challan" />
  if (challan.data.status === 'closed' || !challan.data.lines.some((line) => line.openQty > 0)) {
    return (
      <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">
        {challan.data.number} has nothing left open to invoice. <TextLink to={`/sales/challans/${challan.data.id}`}>Back to the challan</TextLink>
      </p>
    )
  }
  return <Form challan={challan.data} />
}
