// UI-069: a supplier's bill on a goods receipt (lines from the bill draft) or direct, with a tax estimate until the server's figures.
import { zodResolver } from '@hookform/resolvers/zod'
import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { Controller, useFieldArray, useForm, useWatch, type Path } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { useTaxRatesQuery } from '@/features/tax/api'
import { formatDay, formatMoney } from '@/shared/lib/format'
import { SaveProblem } from '@/shared/save-problem'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { TextLink } from '@/shared/ui/text-link'
import { UnsavedGuard } from '@/shared/unsaved-guard'
import { useEveryStockItemQuery, useEverySupplierQuery, useFetchProductRate, useSupplyTypeQuery } from './api'
import { AttachBill, type Attached } from './BillAttachment'
import { billDraftOptions, useBillDraftQuery, useCreateBillMutation, useUnbilledReceiptsQuery, type PurchaseBill, type PurchaseBillCreate, type PurchaseBillDraft } from './bill-api'
import { billSchema, draftLines, emptyBillLine, estimateBill, MAX_BILL_LINES, toBillBody, toBillValues, type BillValues } from './bill-values'
import { companyToday } from './receive-values'

const LIST = '/purchasing/bills'
const NONE = 'none'
const NUMBER_TAKEN = 'This supplier bill number is already entered for this supplier.'

/** Only a 4xx is a refusal; "in progress" means an earlier send of this bill is still running. */
const isUnknown = ({ status, code }: AppProblem) => status < 400 || status >= 500 || code === 'idempotency-in-progress'

export function PurchaseBillForm({ initialDraft }: { initialDraft?: PurchaseBillDraft }) {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const suppliers = useEverySupplierQuery()
  const items = useEveryStockItemQuery()
  const rates = useTaxRatesQuery('IN-GST')
  const fetchProductRate = useFetchProductRate()
  const create = useCreateBillMutation()
  const submit = useCreateSubmit<PurchaseBillCreate, PurchaseBill>(create.mutate)
  const [attached, setAttached] = useState<Attached>()
  const [uploading, setUploading] = useState(false)
  const [picking, setPicking] = useState(false)
  const [pickFailed, setPickFailed] = useState(false)
  /** The submission whose result is unknown (network or server failure). */
  const [unresolved, setUnresolved] = useState<string>()
  const [created, setCreated] = useState<string>()
  const signature = (values: unknown) => JSON.stringify([values, attached?.id])
  const schema = billSchema({
    items: items.data ?? [],
    draft: () => queryClient.getQueryData<PurchaseBillDraft>(billDraftOptions(form.getValues('goodsReceiptId')).queryKey),
    isRetry: (values) => signature(values) === unresolved,
  })
  const form = useForm<BillValues>({ resolver: zodResolver(schema), mode: 'onTouched', defaultValues: toBillValues(initialDraft) })
  const { errors, isDirty } = form.formState
  const lines = useFieldArray({ control: form.control, name: 'lines' })
  const values = useWatch({ control: form.control }) as BillValues
  const { supplierId, goodsReceiptId } = values
  const draft = useBillDraftQuery(goodsReceiptId)
  const canPickReceipt = usePermission('goods_receipts', 'view')
  const receipts = useUnbilledReceiptsQuery(supplierId, canPickReceipt)
  const supplier = suppliers.data?.find((s) => s.id === supplierId)
  const ownSupplyType = useSupplyTypeQuery(supplier?.stateCode ?? undefined).data
  const supplyType = goodsReceiptId ? draft.data?.supplyType : ownSupplyType
  const disabled = create.isPending || Boolean(created)
  const failure = create.error ? problemOf(create.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)
  const fieldMessages = Object.values(failure?.fieldErrors ?? {}).flat()

  // Leaves once the guard knows that nothing is unsaved any more.
  useEffect(() => {
    if (created) void navigate(`${LIST}/${created}`, { replace: true })
  }, [created, navigate])

  const clearReceipt = () => {
    form.setValue('goodsReceiptId', '', { shouldDirty: true })
    lines.replace([emptyBillLine()])
  }

  const pickReceipt = async (id: string) => {
    setPickFailed(false)
    if (id === NONE) return clearReceipt()
    setPicking(true)
    try {
      const next = await queryClient.fetchQuery(billDraftOptions(id))
      form.setValue('supplierId', next.supplierId, { shouldDirty: true, shouldValidate: true })
      form.setValue('goodsReceiptId', id, { shouldDirty: true })
      lines.replace(draftLines(next))
    } catch {
      setPickFailed(true)
    }
    setPicking(false)
  }

  const pickItem = async (index: number, stockItemId: string) => {
    const item = items.data?.find((i) => i.id === stockItemId)
    if (item?.itemType !== 'finished-good' || !item.refId) return
    const rate = await fetchProductRate(item.refId)
    if (rate !== undefined && form.getValues(`lines.${index}.stockItemId`) === stockItemId) {
      form.setValue(`lines.${index}.igstRate`, String(rate), { shouldDirty: true, shouldValidate: true })
    }
  }

  const refused = (problem: AppProblem) => {
    if (problem.code === 'bill-number-taken') form.setError('supplierBillNumber', { type: 'server', message: NUMBER_TAKEN }, { shouldFocus: true })
    else applyFieldErrors(form, problem)
    // What is left to bill, or the tax master, has changed.
    if (problem.code === 'bill-exceeds-received') void draft.refetch()
    if (problem.code === 'rate-not-in-tax-master') void rates.refetch()
  }

  const onSubmit = form.handleSubmit((entered) => {
    submit(
      toBillBody(entered, items.data ?? [], attached?.id ?? null),
      (bill) => {
        toast.success(`Bill saved: ${bill.number}.`)
        setCreated(bill.id)
      },
      (problem) => {
        // A refusal settles it: the checks apply again.
        setUnresolved(isUnknown(problem) ? signature(entered) : undefined)
        refused(problem)
      },
    )
  })

  if (suppliers.isError || items.isError || rates.isError) {
    return (
      <ErrorWithRetry
        message="The suppliers, items or GST rates could not be loaded."
        onRetry={() => void Promise.all([suppliers.refetch(), items.refetch(), rates.refetch()])}
      />
    )
  }
  // A select whose value has no item yet would empty itself, so the form waits for the choices.
  if (!suppliers.data || !items.data || !rates.data) return <LoadingRows label="Loading the bill form" />

  const text = (name: Path<BillValues>) => ({ ...form.register(name), disabled, autoComplete: 'off' })
  const choice = (
    name: Path<BillValues>,
    label: string,
    placeholder: string,
    options: [string, string][],
    { message, hint, required = true, onPicked }: { message?: string; hint?: string; required?: boolean; onPicked?: (value: string) => void },
  ) => (
    <Controller
      control={form.control}
      name={name}
      render={({ field }) => (
        <FormField label={label} required={required} error={message} hint={hint} className="grid-cols-1">
          {(control) => (
            <Select
              value={field.value as string}
              onValueChange={(value) => {
                field.onChange(value)
                onPicked?.(value)
              }}
              disabled={disabled}
            >
              <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                <SelectValue placeholder={placeholder} />
              </SelectTrigger>
              <SelectContent>
                {options.map(([value, optionLabel]) => (
                  <SelectItem key={value} value={value}>
                    {optionLabel}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          )}
        </FormField>
      )}
    />
  )
  const rateOptions = rates.data.items.map((rate): [string, string] => [String(rate.ratePercent), `${rate.ratePercent} %`])
  // The receipt in use stays a choice although the list may not (yet) hold it.
  const receiptOptions: [string, string][] = [
    [NONE, 'None (direct bill)'],
    ...(receipts.data ?? []).map((r): [string, string] => [r.id, `${r.number}, ${r.supplierName}, ${formatDay(r.receivedOn)}`]),
    ...(goodsReceiptId && !receipts.data?.some((r) => r.id === goodsReceiptId) ? [[goodsReceiptId, 'The chosen goods receipt'] as [string, string]] : []),
  ]

  const estimate = estimateBill(values)
  const taxColumns: [string, 'igst' | 'cgst' | 'sgst'][] =
    supplyType === 'inter-state'
      ? [['IGST', 'igst']]
      : [
          ['CGST', 'cgst'],
          ['SGST', 'sgst'],
        ]

  return (
    <form noValidate aria-label="Purchase bill" onSubmit={(event) => void onSubmit(event)} aria-busy={create.isPending} className="grid max-w-4xl grid-cols-1 gap-4">
      <p className="rounded-lg border bg-muted p-3 text-sm">
        {goodsReceiptId ? 'Stock is added from the goods receipt; this bill records price and tax.' : 'Each line creates a new lot or batch.'}
      </p>
      <div className="grid grid-cols-1 items-start gap-4 sm:grid-cols-2">
        {choice(
          'supplierId',
          'Supplier',
          'Choose a supplier',
          // An inactive supplier can only be billed for goods already received.
          suppliers.data.filter((s) => s.active || s.id === draft.data?.supplierId).map((s) => [s.id, s.name]),
          {
            message: errors.supplierId?.message,
            hint: supplyType && `${supplyType === 'inter-state' ? 'Inter-state (IGST)' : 'Intra-state (CGST and SGST)'} supply${supplier ? `, from ${supplier.stateName}` : ''}.`,
            onPicked: (value) => {
              if (goodsReceiptId && value !== draft.data?.supplierId) clearReceipt()
            },
          },
        )}
        <FormField label="Supplier bill number" required error={errors.supplierBillNumber?.message}>
          {(control) => <Input {...control} {...text('supplierBillNumber')} maxLength={40} />}
        </FormField>
        <FormField label="Bill date" required error={errors.billDate?.message}>
          {(control) => <Input {...control} {...text('billDate')} type="date" max={companyToday()} />}
        </FormField>
        {canPickReceipt && (
          <FormField
            label="Against goods receipt"
            className="grid-cols-1"
            hint={picking ? 'Loading the receipt…' : undefined}
            error={pickFailed ? 'The goods receipt could not be loaded.' : receipts.isError ? 'The goods receipts could not be loaded.' : undefined}
          >
            {(control) => (
              <Select value={goodsReceiptId || NONE} onValueChange={(id) => void pickReceipt(id)} disabled={disabled || picking}>
                <SelectTrigger {...control} className="w-full">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {receiptOptions.map(([value, label]) => (
                    <SelectItem key={value} value={value}>
                      {label}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            )}
          </FormField>
        )}
      </div>

      {lines.fields.map((field, index) => {
        const line = values.lines[index]
        const item = items.data.find((i) => i.id === line?.stockItemId)
        const onReceipt = Boolean(line?.goodsReceiptLineId)
        const batch = item?.holdingKind === 'batch'
        const unit = onReceipt ? line?.unitCode : item?.unitCode
        const lineErrors = errors.lines?.[index]
        const input = (name: keyof NonNullable<typeof lineErrors> & keyof BillValues['lines'][number], label: string, props: React.ComponentProps<typeof Input> = {}, required?: boolean) => (
          <FormField label={label} required={required} error={lineErrors?.[name]?.message}>
            {(control) => <Input {...control} {...text(`lines.${index}.${name}`)} {...props} />}
          </FormField>
        )
        return (
          <fieldset key={field.id} className="grid min-w-0 items-start gap-4 rounded-lg border p-4 sm:grid-cols-4">
            <legend className="px-1 font-medium">{onReceipt ? `Line ${index + 1}: ${line?.itemName}` : `Line ${index + 1}`}</legend>
            {!onReceipt &&
              choice(
                `lines.${index}.stockItemId`,
                'Item',
                'Choose an item',
                items.data.map((i) => [i.id ?? '', i.code ? `${i.name} (${i.code})` : (i.name ?? '')]),
                { message: lineErrors?.stockItemId?.message, onPicked: (value) => void pickItem(index, value) },
              )}
            {input('quantity', unit ? `Quantity (${unit})` : 'Quantity', { inputMode: 'decimal', maxLength: 11 }, true)}
            {input('rate', 'Rate (₹)', { inputMode: 'decimal', maxLength: 13 }, true)}
            {input('discount', 'Discount (₹)', { inputMode: 'decimal', maxLength: 11 })}
            {choice(`lines.${index}.igstRate`, 'GST rate', 'Choose a rate', rateOptions, { message: lineErrors?.igstRate?.message })}
            {!onReceipt && item && (
              <>
                {input('number', batch ? 'Batch number' : 'Lot number', { maxLength: 30, placeholder: 'Automatic if empty' })}
                {batch && input('manufacturedOn', 'Manufactured', { type: 'date' })}
                {input('expiryDate', 'Expiry date', { type: 'date' }, batch)}
                {batch && input('mrp', 'MRP', { inputMode: 'decimal', placeholder: 'From the product' })}
                {batch && input('sellingPrice', 'Selling price', { inputMode: 'decimal', placeholder: 'From the product' })}
              </>
            )}
            {lines.fields.length > 1 && (
              <div>
                <Button type="button" variant="outline" disabled={disabled} onClick={() => lines.remove(index)} aria-label={`Remove line ${index + 1}`}>
                  Remove line
                </Button>
              </div>
            )}
          </fieldset>
        )
      })}
      {!goodsReceiptId && (
        <Button type="button" variant="outline" className="justify-self-start" disabled={disabled || lines.fields.length >= MAX_BILL_LINES} onClick={() => lines.append(emptyBillLine())}>
          Add line
        </Button>
      )}

      <div className="grid items-start gap-4 sm:grid-cols-4">
        <FormField label="Freight (₹)" error={errors.freight?.message}>
          {(control) => <Input {...control} {...text('freight')} inputMode="decimal" maxLength={11} />}
        </FormField>
        {choice('freightIgstRate', 'GST rate on freight', 'Choose a rate', rateOptions, { message: errors.freightIgstRate?.message, required: false })}
        <FormField label="Other charges (₹)" error={errors.otherCharges?.message}>
          {(control) => <Input {...control} {...text('otherCharges')} inputMode="decimal" maxLength={11} />}
        </FormField>
        {choice('otherChargesIgstRate', 'GST rate on other charges', 'Choose a rate', rateOptions, { message: errors.otherChargesIgstRate?.message, required: false })}
        <FormField label="Round-off (₹)" hint="-0.99 to 0.99" error={errors.roundOff?.message}>
          {(control) => <Input {...control} {...text('roundOff')} maxLength={5} />}
        </FormField>
      </div>

      {/* A scroll container without focusable content must itself be reachable (WCAG 2.1.1). */}
      {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex */}
      <div className="overflow-x-auto rounded-lg border" tabIndex={0} role="region" aria-label="Tax estimate">
        <table className="w-full text-right text-sm">
          <caption className="p-2 text-left font-medium">Estimate (the saved bill shows the final figures)</caption>
          <thead>
            <tr>
              {['Part', 'Taxable', ...taxColumns.map(([label]) => label), 'Total'].map((heading) => (
                <th key={heading} scope="col" className="p-2 first:text-left">
                  {heading}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {estimate.rows.map((row) => (
              <tr key={row.label} className="border-t">
                <th scope="row" className="p-2 text-left font-normal">
                  {row.label}
                </th>
                <td className="p-2">{formatMoney(row.taxable)}</td>
                {taxColumns.map(([label, key]) => (
                  <td key={label} className="p-2">
                    {formatMoney(row[key])}
                  </td>
                ))}
                <td className="p-2">{formatMoney(row.total)}</td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr className="border-t font-semibold">
              <th scope="row" className="p-2 text-left">
                All parts
              </th>
              <td className="p-2">{formatMoney(estimate.totals.taxable)}</td>
              {taxColumns.map(([label, key]) => (
                <td key={label} className="p-2">
                  {formatMoney(estimate.totals[key])}
                </td>
              ))}
              <td className="p-2">{formatMoney(estimate.totals.total)}</td>
            </tr>
          </tfoot>
        </table>
        <p className="border-t p-2 text-right font-semibold">Bill total with round-off: {formatMoney(estimate.grandTotal)}</p>
      </div>

      <AttachBill attached={attached} disabled={disabled} onChange={setAttached} onBusyChange={setUploading} />

      {failure && !unknown && failure.code !== 'bill-number-taken' && <SaveProblem problem={failure} onReload={() => void draft.refetch()} prefix="The bill was not saved." />}
      {failure && unknown && (
        <FormError>
          {writeMessage(failure)} The result is unknown: the bill may have been saved. Check the <TextLink to={LIST}>purchase bills</TextLink>, or press Save bill again without changes.
        </FormError>
      )}
      {fieldMessages.length > 0 && <FormError>{fieldMessages.join(' ')}</FormError>}
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="lg" disabled={disabled || uploading || picking}>
          {create.isPending ? 'Saving…' : 'Save bill'}
        </Button>
        <Button asChild variant="outline" size="lg">
          <Link to={LIST}>Cancel</Link>
        </Button>
      </div>
      <UnsavedGuard when={(isDirty || Boolean(attached)) && !created} />
    </form>
  )
}
