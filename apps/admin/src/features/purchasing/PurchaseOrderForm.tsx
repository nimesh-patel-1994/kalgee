// UI-066: the draft form: supplier, dates and lines of any stock type, with a tax estimate until the server's figures.
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useState } from 'react'
import { Controller, useFieldArray, useForm, useWatch, type Path } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { useTaxRatesQuery } from '@/features/tax/api'
import { formatMoney } from '@/shared/lib/format'
import { SaveProblem } from '@/shared/save-problem'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Textarea } from '@/shared/ui/textarea'
import { UnsavedGuard } from '@/shared/unsaved-guard'
import {
  useCreateOrderMutation,
  useEveryStockItemQuery,
  useEverySupplierQuery,
  useFetchProductRate,
  useSupplyTypeQuery,
  useUpdateOrderMutation,
  type PurchaseOrder,
  type PurchaseOrderWrite,
} from './api'
import { emptyLine, estimateLine, MAX_ORDER_LINES, orderSchema, round2, toOrderBody, toOrderValues, type OrderValues } from './values'

const LIST = '/purchasing/orders'

export function PurchaseOrderForm({
  order,
  onDone,
  refetch,
}: {
  /** Left out for a new one. */
  order?: PurchaseOrder
  onDone?: () => void
  refetch?: () => Promise<PurchaseOrder | undefined>
}) {
  const navigate = useNavigate()
  const suppliers = useEverySupplierQuery()
  const items = useEveryStockItemQuery()
  const rates = useTaxRatesQuery('IN-GST')
  const fetchProductRate = useFetchProductRate()
  const create = useCreateOrderMutation()
  const update = useUpdateOrderMutation()
  const submit = useCreateSubmit<PurchaseOrderWrite, PurchaseOrder>(create.mutate)
  const [stored, setStored] = useState(order)
  const [created, setCreated] = useState<string>()
  const form = useForm<OrderValues>({ resolver: zodResolver(orderSchema), mode: 'onTouched', defaultValues: toOrderValues(order) })
  const { errors, isDirty } = form.formState
  const lines = useFieldArray({ control: form.control, name: 'lines' })
  const supplierId = useWatch({ control: form.control, name: 'supplierId' })
  const watched = useWatch({ control: form.control, name: 'lines' })
  const supplier = suppliers.data?.find((s) => s.id === supplierId)
  const supplyType = useSupplyTypeQuery(supplier?.stateCode ?? undefined).data
  const pending = create.isPending || update.isPending
  const disabled = pending || Boolean(created)
  const error = create.error ?? update.error
  const failure = error ? problemOf(error) : undefined

  // Leaves once the guard knows that nothing is unsaved any more.
  useEffect(() => {
    if (created) void navigate(`${LIST}/${created}`, { replace: true })
  }, [created, navigate])

  /** The server does not name the line of a refused rate: mark those whose rate has left the tax master, else all. */
  const markRates = async () => {
    const latest = (await rates.refetch()).data?.items.map((rate) => rate.ratePercent) ?? []
    const all = form.getValues('lines').map((line, index) => ({ index, known: latest.includes(Number(line.igstRate)) }))
    const unknown = all.filter((line) => !line.known)
    for (const { index } of unknown.length ? unknown : all) {
      form.setError(`lines.${index}.igstRate`, { type: 'server', message: 'This GST rate is not in the tax master.' })
    }
  }

  const refused = (problem: AppProblem) => {
    if (problem.code === 'rate-not-in-tax-master') void markRates()
    else applyFieldErrors(form, problem)
  }

  const onSubmit = form.handleSubmit((values) => {
    const body = toOrderBody(values)
    if (stored) {
      update.mutate(
        { purchaseOrderId: stored.id, body: { ...body, version: stored.version } },
        {
          onSuccess: () => {
            toast.success('Purchase order saved.')
            onDone?.()
          },
          onError: (cause) => refused(problemOf(cause)),
        },
      )
    } else {
      submit(
        body,
        (saved) => {
          toast.success('Draft purchase order created.')
          setCreated(saved.id)
        },
        refused,
      )
    }
  })

  const reload = async () => {
    const latest = await refetch?.()
    if (!latest) return
    setStored(latest)
    form.reset(toOrderValues(latest))
    update.reset()
  }

  if (suppliers.isError || items.isError || rates.isError) {
    return (
      <ErrorWithRetry
        message="The suppliers, items or GST rates could not be loaded."
        onRetry={() => void Promise.all([suppliers.refetch(), items.refetch(), rates.refetch()])}
      />
    )
  }
  // A select whose value has no item yet would empty itself, so the form waits for the choices.
  if (!suppliers.data || !items.data || !rates.data) return <LoadingRows label="Loading the order form" />

  const text = (name: Path<OrderValues>) => ({ ...form.register(name), disabled })
  const choice = (
    name: Path<OrderValues>,
    label: string,
    placeholder: string,
    options: [string, string][],
    { message, hint, onPicked }: { message?: string; hint?: string; onPicked?: (value: string) => void },
  ) => (
    <Controller
      control={form.control}
      name={name}
      render={({ field }) => (
        <FormField label={label} required error={message} hint={hint}>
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

  const pickItem = async (index: number, stockItemId: string) => {
    const item = items.data.find((i) => i.id === stockItemId)
    if (item?.itemType !== 'finished-good' || !item.refId) return
    const rate = await fetchProductRate(item.refId)
    if (rate !== undefined && form.getValues(`lines.${index}.stockItemId`) === stockItemId) {
      form.setValue(`lines.${index}.igstRate`, String(rate), { shouldDirty: true, shouldValidate: true })
    }
  }

  const estimates = watched.map(estimateLine)
  const sum = (key: keyof (typeof estimates)[number]) => formatMoney(round2(estimates.reduce((total, line) => total + line[key], 0)))
  const taxColumns: [string, 'igst' | 'cgst' | 'sgst'][] =
    supplyType === 'inter-state'
      ? [['IGST', 'igst']]
      : [
          ['CGST', 'cgst'],
          ['SGST', 'sgst'],
        ]

  return (
    <form noValidate aria-label="Purchase order" onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid max-w-4xl gap-4">
      {failure && !['rate-not-in-tax-master', 'duplicate-item'].includes(failure.code) && <SaveProblem problem={failure} onReload={() => void reload()} />}
      {failure?.code === 'duplicate-item' && <FormError>Each item can be on one line only.</FormError>}
      <div className="grid items-start gap-4 sm:grid-cols-3">
        {choice(
          'supplierId',
          'Supplier',
          'Choose a supplier',
          suppliers.data.filter((s) => s.active || s.id === stored?.supplierId).map((s) => [s.id, s.name]),
          {
            message: errors.supplierId?.message,
            hint: supplyType && `${supplyType === 'inter-state' ? 'Inter-state (IGST)' : 'Intra-state (CGST and SGST)'} supply, from ${supplier?.stateName}.`,
          },
        )}
        <FormField label="Order date" hint="Empty: today." error={errors.orderDate?.message}>
          {(control) => <Input {...control} {...text('orderDate')} type="date" />}
        </FormField>
        <FormField label="Expected date" error={errors.expectedDate?.message}>
          {(control) => <Input {...control} {...text('expectedDate')} type="date" />}
        </FormField>
      </div>
      {lines.fields.map((line, index) => {
        const item = items.data.find((i) => i.id === watched[index]?.stockItemId)
        const lineErrors = errors.lines?.[index]
        return (
          <fieldset key={line.id} className="grid items-start gap-4 rounded-lg border p-4 sm:grid-cols-4">
            <legend className="px-1 font-medium">Line {index + 1}</legend>
            {choice(
              `lines.${index}.stockItemId`,
              'Item',
              'Choose an item',
              items.data.map((i) => [i.id, i.code ? `${i.name} (${i.code})` : (i.name ?? '')]),
              { message: lineErrors?.stockItemId?.message, onPicked: (value) => void pickItem(index, value) },
            )}
            <FormField label={item ? `Quantity (${item.unitCode})` : 'Quantity'} required error={lineErrors?.quantity?.message}>
              {(control) => <Input {...control} {...text(`lines.${index}.quantity`)} inputMode="decimal" maxLength={11} autoComplete="off" />}
            </FormField>
            <FormField label="Rate (₹)" required error={lineErrors?.rate?.message}>
              {(control) => <Input {...control} {...text(`lines.${index}.rate`)} inputMode="decimal" maxLength={13} autoComplete="off" />}
            </FormField>
            {choice(
              `lines.${index}.igstRate`,
              'GST rate',
              'Choose a rate',
              rates.data.items.map((rate) => [String(rate.ratePercent), `${rate.ratePercent} %`]),
              { message: lineErrors?.igstRate?.message },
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
      <Button type="button" variant="outline" className="justify-self-start" disabled={disabled || lines.fields.length >= MAX_ORDER_LINES} onClick={() => lines.append(emptyLine())}>
        Add line
      </Button>
      {/* A scroll container without focusable content must itself be reachable (WCAG 2.1.1). */}
      {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex */}
      <div className="overflow-x-auto rounded-lg border" tabIndex={0} role="region" aria-label="Tax estimate">
        <table className="w-full text-right text-sm">
          <caption className="p-2 text-left font-medium">Estimate (the saved order shows the final figures)</caption>
          <thead>
            <tr>
              {['Line', 'Taxable', ...taxColumns.map(([label]) => label), 'Total'].map((heading) => (
                <th key={heading} scope="col" className="p-2 first:text-left">
                  {heading}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {estimates.map((estimate, index) => (
              <tr key={lines.fields[index]?.id ?? index} className="border-t">
                <th scope="row" className="p-2 text-left font-normal">{index + 1}</th>
                <td className="p-2">{formatMoney(estimate.taxable)}</td>
                {taxColumns.map(([label, key]) => (
                  <td key={label} className="p-2">{formatMoney(estimate[key])}</td>
                ))}
                <td className="p-2">{formatMoney(estimate.total)}</td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr className="border-t font-semibold">
              <th scope="row" className="p-2 text-left">All lines</th>
              <td className="p-2">{sum('taxable')}</td>
              {taxColumns.map(([label, key]) => (
                <td key={label} className="p-2">{sum(key)}</td>
              ))}
              <td className="p-2">{sum('total')}</td>
            </tr>
          </tfoot>
        </table>
      </div>
      <FormField label="Notes" error={errors.notes?.message}>
        {(control) => <Textarea {...control} {...text('notes')} rows={3} maxLength={1000} />}
      </FormField>
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="lg" disabled={disabled}>
          {pending ? 'Saving…' : 'Save draft'}
        </Button>
        {onDone ? (
          <Button type="button" variant="outline" size="lg" onClick={onDone}>
            Cancel
          </Button>
        ) : (
          <Button asChild variant="outline" size="lg">
            <Link to={LIST}>Cancel</Link>
          </Button>
        )}
      </div>
      <UnsavedGuard when={isDirty && !created} />
    </form>
  )
}
