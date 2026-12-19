// UI-076: the counter's invoice form. FEFO batches, tax, place of supply and totals are the server's preview; saving
// decides again.
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useId, useState } from 'react'
import { Controller, useFieldArray, useForm, useWatch, type Path } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { useGstStatesQuery } from '@/features/platform-companies/api'
import { companyToday } from '@/features/purchasing/receive-values'
import { ChoiceField } from '@/shared/choice-field'
import { FilterSelect } from '@/shared/filter-select'
import { formatMoney } from '@/shared/lib/format'
import { gstinError } from '@/shared/lib/gstin'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { Checkbox } from '@/shared/ui/checkbox'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Switch } from '@/shared/ui/switch'
import { Textarea } from '@/shared/ui/textarea'
import { TextLink } from '@/shared/ui/text-link'
import { UnsavedGuard } from '@/shared/unsaved-guard'
import { useDebounced } from '@/shared/use-debounced'
import { useCreateInvoiceMutation, usePreviewQuery, type Customer, type SalesInvoice, type SalesInvoiceCreate, type SalesInvoicePreview, type SellableProduct } from './api'
import { CustomerPicker } from './CustomerPicker'
import { InvoiceLine } from './InvoiceLine'
import { allowsWalkIn, BILL_TYPES, emptyInvoice, FIRST_DATE, invoiceSchema, lineMessage, lineOf, MAX_CHARGES, MAX_LINES, previewBody, toInvoiceBody, type InvoiceValues } from './invoice-values'
import { ProductSearch } from './ProductSearch'
import { MODES } from './receipt-values'

const LIST = '/sales/invoices'
const AUTO = 'auto'

const SOURCES: Record<SalesInvoicePreview['placeOfSupplySource'], string> = {
  chosen: 'chosen here',
  'ship-to': 'from the shipping address',
  gstin: "from the buyer's GSTIN",
  billing: "from the buyer's billing state",
  company: "the company's own state",
}

/** Only a 4xx is a refusal; "in progress" means an earlier send of this invoice is still running. */
const isUnknown = ({ status, code }: AppProblem) => status < 400 || status >= 500 || code === 'idempotency-in-progress'

export function SalesInvoiceForm() {
  const navigate = useNavigate()
  const shipId = useId()
  const b2bId = useId()
  const [today] = useState(companyToday)
  const states = useGstStatesQuery()
  const canViewCustomers = usePermission('customers', 'view')
  const create = useCreateInvoiceMutation()
  const submit = useCreateSubmit<SalesInvoiceCreate, SalesInvoice>(create.mutate)
  const [customer, setCustomer] = useState<Customer>()
  const [changingPlace, setChangingPlace] = useState(false)
  const [created, setCreated] = useState<string>()
  const form = useForm<InvoiceValues>({ resolver: zodResolver(invoiceSchema(today)), mode: 'onTouched', defaultValues: emptyInvoice(today) })
  const { errors, isDirty, isSubmitted, dirtyFields } = form.formState
  const dateChosen = Boolean(dirtyFields.invoiceDate)
  const lines = useFieldArray({ control: form.control, name: 'lines' })
  const charges = useFieldArray({ control: form.control, name: 'charges' })
  const values = useWatch({ control: form.control }) as InvoiceValues

  const typedGstin = values.buyerGstin.trim()
  const gstin = (customer && typedGstin && gstinError(typedGstin) === null ? typedGstin : '') || customer?.gstin || ''
  const body = previewBody(values, gstin, today, dateChosen)
  const settled = useDebounced(body ? JSON.stringify(body) : '', 400)
  const previewQuery = usePreviewQuery(settled ? (JSON.parse(settled) as SalesInvoiceCreate) : undefined)
  const result = previewQuery.data
  const preview = body ? result?.preview : undefined
  /** Figures computed for another product do not belong to the line now at that place. */
  const ofLine = <T extends { requestLineIndex: number }>(rows: T[] | undefined, index: number) =>
    result?.productIds[index] === values.lines[index]?.productId ? (rows ?? []).filter((row) => row.requestLineIndex === index) : []

  const disabled = create.isPending || Boolean(created)
  const failure = create.error ? problemOf(create.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)
  const fieldMessages = Object.values(failure?.fieldErrors ?? {}).flat()
  const walkIn = allowsWalkIn(values.billType)
  const invoiceType = gstin ? values.invoiceType || preview?.suggestedInvoiceType || 'b2b' : 'b2c'
  const stateName = (code: string) => states.data?.get(code) ?? code
  const stateOptions = [...(states.data ?? [])].map(([code, name]): [string, string] => [code, `${name} (${code})`])

  // The rate shows the price the server takes until the user types one.
  useEffect(() => {
    if (!result) return
    form.getValues('lines').forEach((line, index) => {
      const part = result.preview.lines.find((row) => row.requestLineIndex === index)
      if (part && !line.rateEdited && result.productIds[index] === line.productId) form.setValue(`lines.${index}.rate`, String(part.rate))
    })
  }, [result, form])

  // Leaves once the guard knows that nothing is unsaved any more.
  useEffect(() => {
    if (created) void navigate(`${LIST}/${created}`, { replace: true })
  }, [created, navigate])

  const addProduct = (product: SellableProduct) => {
    const current = form.getValues('lines')
    // A second scan of a product counts on its line; a pinned batch keeps its own quantity.
    const index = current.findIndex((line) => line.productId === product.productId && !line.batchId)
    const found = current[index]
    if (found) {
      const quantity = Math.round((Number(found.quantity) + 1) * 1000) / 1000
      form.setValue(`lines.${index}.quantity`, String(quantity), { shouldDirty: true, shouldValidate: isSubmitted })
    } else if (current.length < MAX_LINES) lines.append(lineOf(product), { shouldFocus: false })
    if (isSubmitted) form.clearErrors('lines')
  }

  const pickCustomer = (next: Customer | undefined) => {
    setCustomer(next)
    const options = { shouldDirty: true }
    form.setValue('customerId', next?.id ?? '', { shouldDirty: true, shouldValidate: isSubmitted })
    form.setValue('buyerGstin', '', options)
    form.setValue('invoiceType', '', options)
    const ship = next?.shippingAddress
    const address = [ship?.line1, ship?.line2, ship?.city, ship?.pincode].filter(Boolean).join(', ')
    form.setValue('shipDifferent', Boolean(ship?.stateCode && address), options)
    form.setValue('shipAddress', address, options)
    form.setValue('shipStateCode', ship?.stateCode ?? '', options)
  }

  const refused = (problem: AppProblem) => {
    const { code, lineIndex } = problem
    if (lineIndex !== undefined) {
      const message = lineMessage({ code, message: problem.detail ?? problem.title, available: problem.shortage?.available, mrp: problem.mrp })
      form.setError(`lines.${lineIndex}.${code === 'price-above-mrp' ? 'rate' : 'quantity'}`, { type: 'server', message })
    } else if (code === 'customer-required' || code === 'customer-inactive') {
      form.setError('customerId', { type: 'server', message: problem.detail ?? problem.title })
    } else if (code === 'invoice-date-before-last') {
      form.setError('invoiceDate', { type: 'server', message: problem.detail ?? problem.title })
    } else applyFieldErrors(form, problem)
    // Stock or prices have moved since the preview.
    void previewQuery.refetch()
  }

  const onSubmit = form.handleSubmit((entered) => {
    submit(
      toInvoiceBody(entered, gstin, dateChosen),
      (invoice) => {
        toast.success(`Invoice saved: ${invoice.number}.`)
        setCreated(invoice.id)
      },
      refused,
    )
  })

  const text = (name: Path<InvoiceValues>) => ({ ...form.register(name), disabled, autoComplete: 'off' })

  const totals: [string, number][] = preview
    ? [
        ['Taxable', preview.taxableTotal],
        ...(preview.supplyType === 'inter-state'
          ? ([['IGST', preview.igstTotal]] as [string, number][])
          : ([
              ['CGST', preview.cgstTotal],
              ['SGST', preview.sgstTotal],
            ] as [string, number][])),
        ['Other charges', preview.chargesTotal],
        ['Round-off', preview.roundOff],
        ['Total', preview.grandTotal],
      ]
    : []
  const short = preview?.problems.some(({ code }) => code === 'insufficient-stock' || code === 'batch-expired')
  const rateOptions =(result?.preview.gstRates ?? []).map((rate): [string, string] => [String(rate), `${rate} %`])

  return (
    <>
      <form noValidate aria-label="Sales invoice" onSubmit={(event) => void onSubmit(event)} aria-busy={create.isPending} className="grid max-w-4xl grid-cols-1 gap-4">
        <div className="grid grid-cols-1 items-start gap-4 sm:grid-cols-2">
          <ChoiceField form={form} name="billType" label="Bill type" required options={BILL_TYPES} disabled={disabled} />
          <FormField label="Invoice date" required error={errors.invoiceDate?.message}>
            {(control) => <Input {...control} {...text('invoiceDate')} type="date" min={FIRST_DATE} max={today} />}
          </FormField>
        </div>

        {values.billType === 'cash' && (
          <div className="grid grid-cols-1 items-start gap-4 sm:grid-cols-2">
            <ChoiceField form={form} name="payMode" label="Paid by" options={MODES} disabled={disabled} />
            <FormField label="Payment reference" hint="For example a UPI or card slip number." error={errors.payReference?.message}>
              {(control) => <Input {...control} {...text('payReference')} maxLength={40} />}
            </FormField>
          </div>
        )}

        {canViewCustomers ? (
          <CustomerPicker customer={customer} required={!walkIn} error={errors.customerId?.message} disabled={disabled} onPick={pickCustomer} />
        ) : (
          !walkIn && <FormError>This bill type needs a customer, and you may not see customers.</FormError>
        )}
        {!customer && walkIn && (
          <fieldset className="grid min-w-0 items-start gap-4 rounded-lg border p-4 sm:grid-cols-2">
            <legend className="px-1 font-medium">Walk-in buyer</legend>
            <FormField label="Buyer name" hint="Cash customer if left empty." error={errors.walkInName?.message}>
              {(control) => <Input {...control} {...text('walkInName')} maxLength={120} />}
            </FormField>
            <FormField label="Buyer mobile" error={errors.walkInMobile?.message}>
              {(control) => <Input {...control} {...text('walkInMobile')} inputMode="tel" maxLength={13} />}
            </FormField>
          </fieldset>
        )}
        {customer && (
          <FormField label="GSTIN for this sale" hint={customer.gstin ? `Empty uses the customer's: ${customer.gstin}` : 'The customer has no GSTIN.'} error={errors.buyerGstin?.message}>
            {(control) => {
              const field = form.register('buyerGstin')
              return (
                <Input
                  {...control}
                  {...field}
                  disabled={disabled}
                  maxLength={15}
                  autoCapitalize="characters"
                  autoComplete="off"
                  onChange={(event) => {
                    event.target.value = event.target.value.toUpperCase()
                    void field.onChange(event)
                  }}
                />
              )
            }}
          </FormField>
        )}

        <Controller
          control={form.control}
          name="shipDifferent"
          render={({ field }) => (
            <div className="flex items-center gap-2">
              <Checkbox id={shipId} checked={field.value} onCheckedChange={(value) => field.onChange(value === true)} disabled={disabled} />
              <Label htmlFor={shipId}>Ship to a different address</Label>
            </div>
          )}
        />
        {values.shipDifferent && (
          <div className="grid items-start gap-4 sm:grid-cols-2">
            <FormField label="Shipping address" required error={errors.shipAddress?.message}>
              {(control) => <Textarea {...control} {...text('shipAddress')} rows={3} maxLength={400} />}
            </FormField>
            <ChoiceField form={form} name="shipStateCode" label="Shipping state" required options={stateOptions} placeholder="Choose a state" error={errors.shipStateCode?.message} disabled={disabled} />
          </div>
        )}

        <ProductSearch disabled={disabled} error={errors.lines?.message ?? errors.lines?.root?.message} onPick={addProduct} />
        {lines.fields.map((field, index) => (
          <InvoiceLine
            key={field.id}
            form={form}
            index={index}
            parts={ofLine(result?.preview.lines, index)}
            problems={ofLine(preview?.problems, index).map(lineMessage)}
            disabled={disabled}
            onRemove={() => lines.remove(index)}
          />
        ))}

        {charges.fields.map((field, index) => (
          <fieldset key={field.id} className="grid min-w-0 items-start gap-4 rounded-lg border p-4 sm:grid-cols-3">
            <legend className="px-1 font-medium">Charge {index + 1}</legend>
            <FormField label="Label" required error={errors.charges?.[index]?.label?.message}>
              {(control) => <Input {...control} {...text(`charges.${index}.label`)} maxLength={40} />}
            </FormField>
            <FormField label="Amount (₹)" required error={errors.charges?.[index]?.amount?.message}>
              {(control) => <Input {...control} {...text(`charges.${index}.amount`)} inputMode="decimal" maxLength={11} />}
            </FormField>
            <ChoiceField
              form={form}
              name={`charges.${index}.igstRate`}
              label="GST rate"
              required
              options={rateOptions}
              placeholder="Choose a rate"
              hint={rateOptions.length === 0 ? 'Add a product first.' : undefined}
              error={errors.charges?.[index]?.igstRate?.message}
              disabled={disabled}
            />
            <div>
              <Button type="button" variant="outline" disabled={disabled} onClick={() => charges.remove(index)} aria-label={`Remove charge ${index + 1}`}>
                Remove charge
              </Button>
            </div>
          </fieldset>
        ))}
        <Button type="button" variant="outline" className="justify-self-start" disabled={disabled || charges.fields.length >= MAX_CHARGES} onClick={() => charges.append({ label: '', amount: '', igstRate: '' })}>
          Add charge
        </Button>

        <details className="rounded-lg border p-4">
          <summary className="cursor-pointer font-medium">Transport details</summary>
          <div className="mt-4 grid items-start gap-4 sm:grid-cols-2">
            <FormField label="Transporter name">{(control) => <Input {...control} {...text('transporterName')} maxLength={100} />}</FormField>
            <FormField label="Transporter ID">{(control) => <Input {...control} {...text('transporterId')} maxLength={15} />}</FormField>
            <FormField label="Vehicle number">{(control) => <Input {...control} {...text('vehicleNumber')} maxLength={15} />}</FormField>
            <FormField label="E-way bill number">{(control) => <Input {...control} {...text('ewayBillNumber')} maxLength={12} />}</FormField>
          </div>
        </details>

        <section aria-label="Preview" className="grid grid-cols-1 gap-3 rounded-lg border bg-card p-4">
          <h2 className="text-lg font-semibold">Preview</h2>
          {!body && <p className="text-muted-foreground">{values.lines.length === 0 ? 'Add a product to see the tax and total.' : 'Complete the customer, date and lines to see the tax and total.'}</p>}
          {body && previewQuery.isError && (
            <FormError className="flex flex-wrap items-center justify-between gap-3">
              <span>The preview could not be calculated. {writeMessage(problemOf(previewQuery.error))}</span>
              <Button type="button" variant="outline" onClick={() => void previewQuery.refetch()}>
                Retry
              </Button>
            </FormError>
          )}
          {body && !preview && !previewQuery.isError && <p role="status">Calculating…</p>}
          {preview && (
            <>
              <div className="flex flex-wrap items-center gap-3">
                <p>
                  Place of supply: {stateName(preview.placeOfSupplyStateCode)} ({SOURCES[preview.placeOfSupplySource]})
                </p>
                {!changingPlace && !values.placeOfSupply && (
                  <Button type="button" variant="outline" disabled={disabled} onClick={() => setChangingPlace(true)} aria-label="Change place of supply">
                    Change
                  </Button>
                )}
              </div>
              {(changingPlace || values.placeOfSupply) && (
                <FilterSelect
                  label="Place of supply"
                  value={values.placeOfSupply || AUTO}
                  onChange={(value) => form.setValue('placeOfSupply', value === AUTO ? '' : value, { shouldDirty: true })}
                  options={[[AUTO, 'Decide automatically'], ...stateOptions]}
                />
              )}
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
          <div className="flex flex-wrap items-center gap-2">
            <Switch
              id={b2bId}
              checked={invoiceType === 'b2b'}
              onCheckedChange={(checked) => form.setValue('invoiceType', checked ? 'b2b' : 'b2c', { shouldDirty: true })}
              disabled={disabled || !gstin}
            />
            <Label htmlFor={b2bId}>B2B invoice</Label>
            <p className="text-muted-foreground">
              {invoiceType === 'b2c' ? (gstin ? 'B2C' : 'B2C (no GSTIN)') : values.invoiceType ? 'B2B' : 'B2B (suggested from GSTIN)'}
            </p>
          </div>
        </section>

        {failure && !unknown && <SaveProblem problem={failure} onReload={() => void previewQuery.refetch()} prefix="The invoice was not saved." />}
        {failure && unknown && (
          <FormError className="flex flex-wrap items-center justify-between gap-3">
            <span>
              Not sure it was saved. Check the <TextLink to={LIST}>invoice list</TextLink> before trying again.
            </span>
            <Button type="submit" variant="outline" disabled={disabled}>
              Try again
            </Button>
          </FormError>
        )}
        {fieldMessages.length > 0 && <FormError>{fieldMessages.join(' ')}</FormError>}
        <div className="flex flex-wrap gap-2">
          <Button type="submit" size="lg" disabled={disabled}>
            {create.isPending ? 'Saving…' : 'Save invoice'}
          </Button>
          <Button asChild variant="outline" size="lg">
            <Link to={LIST}>Cancel</Link>
          </Button>
        </div>
        <UnsavedGuard when={isDirty && !created} />
      </form>
    </>
  )
}
