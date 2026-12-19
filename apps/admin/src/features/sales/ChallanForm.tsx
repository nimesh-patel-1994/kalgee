// UI-082: sends stock out on a delivery challan (exhibition, on approval, other). Batches are first-expiry-first as chosen by the server; no tax.
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useState } from 'react'
import { useFieldArray, useForm, useWatch } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { usePermission } from '@/features/access/permissions'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { isUnknown } from '@/features/purchasing/payment-values'
import { companyToday } from '@/features/purchasing/receive-values'
import { ChoiceField } from '@/shared/choice-field'
import { formatQuantity } from '@/shared/lib/format'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Textarea } from '@/shared/ui/textarea'
import { TextLink } from '@/shared/ui/text-link'
import { UnsavedGuard } from '@/shared/unsaved-guard'
import { useBatchesQuery, type Customer, type SellableProduct } from './api'
import { challanLineOf, challanSchema, emptyChallan, PURPOSES, toChallanBody, type ChallanValues } from './challan-values'
import { CustomerPicker } from './CustomerPicker'
import { MAX_LINES, batchLabel } from './invoice-values'
import { ProductSearch } from './ProductSearch'
import { useCreateChallanMutation, type DeliveryChallan, type DeliveryChallanCreate } from './returns-api'

const LIST = '/sales/challans'
const FEFO = 'fefo'

function ChallanLine({ form, index, disabled, error, onRemove }: { form: ReturnType<typeof useForm<ChallanValues>>; index: number; disabled: boolean; error?: string; onRemove: () => void }) {
  const line = useWatch({ control: form.control, name: `lines.${index}` })
  const [choosing, setChoosing] = useState(false)
  const batches = useBatchesQuery(line?.stockItemId ?? '', choosing)
  if (!line) return null
  const errors = form.formState.errors.lines?.[index]
  return (
    <fieldset className="grid min-w-0 items-start gap-4 rounded-lg border p-4 sm:grid-cols-3">
      <legend className="px-1 font-medium">
        Line {index + 1}: {line.name}
      </legend>
      <FormField label={`Quantity (${line.unitCode})`} required error={error ?? errors?.quantity?.message}>
        {(control) => <Input {...control} {...form.register(`lines.${index}.quantity`)} disabled={disabled} inputMode="decimal" maxLength={11} autoComplete="off" />}
      </FormField>
      {choosing && (
        <FormField label="Batch" className="sm:col-span-2">
          {(control) => (
            <Select value={line.batchId || FEFO} onValueChange={(value) => form.setValue(`lines.${index}.batchId`, value === FEFO ? '' : value, { shouldDirty: true })} disabled={disabled}>
              <SelectTrigger {...control} className="w-full min-w-0">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value={FEFO}>Earliest expiry first</SelectItem>
                {(batches.data ?? []).map((b) => (
                  <SelectItem key={b.batchId} value={b.batchId}>
                    {batchLabel(b)}, {formatQuantity(b.quantity)} {line.unitCode}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          )}
        </FormField>
      )}
      {batches.isError && (
        <p role="alert" className="text-sm text-destructive sm:col-span-3">
          The batches could not be loaded.
        </p>
      )}
      <div className="flex flex-wrap gap-2 sm:col-span-3">
        {!choosing && (
          <Button type="button" variant="outline" disabled={disabled} onClick={() => setChoosing(true)} aria-label={`Choose batch for line ${index + 1}`}>
            Choose batch
          </Button>
        )}
        <Button type="button" variant="outline" disabled={disabled} onClick={onRemove} aria-label={`Remove line ${index + 1}`}>
          Remove line
        </Button>
      </div>
    </fieldset>
  )
}

export function ChallanForm() {
  const navigate = useNavigate()
  const [today] = useState(companyToday)
  const canViewCustomers = usePermission('customers', 'view')
  const create = useCreateChallanMutation()
  const submit = useCreateSubmit<DeliveryChallanCreate, DeliveryChallan>(create.mutate)
  const [customer, setCustomer] = useState<Customer>()
  const [created, setCreated] = useState<string>()
  const [lineErrors, setLineErrors] = useState<Record<number, string>>({})
  const form = useForm<ChallanValues>({ resolver: zodResolver(challanSchema(today)), mode: 'onTouched', defaultValues: emptyChallan(today) })
  const { errors, isDirty, isSubmitted, dirtyFields } = form.formState
  const lines = useFieldArray({ control: form.control, name: 'lines' })
  const values = useWatch({ control: form.control }) as ChallanValues
  const disabled = create.isPending || Boolean(created)
  const failure = create.error ? problemOf(create.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)
  const shown = failure && !unknown && !(failure.lineIndex !== undefined && Object.keys(lineErrors).length > 0)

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
      form.setValue(`lines.${index}.quantity`, String(Math.round((Number(found.quantity) + 1) * 1000) / 1000), { shouldDirty: true, shouldValidate: isSubmitted })
    } else if (current.length < MAX_LINES) lines.append(challanLineOf(product), { shouldFocus: false })
    if (isSubmitted) form.clearErrors('lines')
  }

  const pickCustomer = (next: Customer | undefined) => {
    setCustomer(next)
    form.setValue('customerId', next?.id ?? '', { shouldDirty: true, shouldValidate: isSubmitted })
  }

  const refused = (problem: AppProblem) => {
    if (problem.lineIndex !== undefined) {
      const available = problem.shortage?.available
      setLineErrors({ [problem.lineIndex]: problem.code === 'insufficient-stock' && available != null ? `Only ${formatQuantity(available)} left` : (problem.detail ?? problem.title) })
    } else if (problem.code === 'customer-inactive') form.setError('customerId', { type: 'server', message: problem.detail ?? problem.title })
    else applyFieldErrors(form, problem)
  }

  const onSubmit = form.handleSubmit((entered) => {
    setLineErrors({})
    submit(
      toChallanBody(entered, Boolean(dirtyFields.challanDate)),
      (challan) => {
        toast.success(`Delivery challan saved: ${challan.number}.`)
        setCreated(challan.id)
      },
      refused,
    )
  })

  return (
    <form noValidate aria-label="Delivery challan" onSubmit={(event) => void onSubmit(event)} aria-busy={create.isPending} className="grid max-w-4xl grid-cols-1 gap-4">
      <div className="grid grid-cols-1 items-start gap-4 sm:grid-cols-2">
        <ChoiceField form={form} name="purpose" label="Purpose" required options={PURPOSES} disabled={disabled} error={errors.purpose?.message} />
        <FormField label="Challan date" required error={errors.challanDate?.message}>
          {(control) => <Input {...control} {...form.register('challanDate')} type="date" max={today} disabled={disabled} />}
        </FormField>
      </div>
      {canViewCustomers && <CustomerPicker customer={customer} required={false} error={errors.customerId?.message} disabled={disabled} onPick={pickCustomer} />}
      {!customer && (
        <fieldset className="grid min-w-0 items-start gap-4 rounded-lg border p-4 sm:grid-cols-2">
          <legend className="px-1 font-medium">Consignee</legend>
          <FormField label="Consignee name" required error={errors.consigneeName?.message}>
            {(control) => <Input {...control} {...form.register('consigneeName')} maxLength={120} autoComplete="off" disabled={disabled} />}
          </FormField>
          <FormField label="Consignee address" error={errors.consigneeAddress?.message}>
            {(control) => <Textarea {...control} {...form.register('consigneeAddress')} rows={2} maxLength={400} disabled={disabled} />}
          </FormField>
        </fieldset>
      )}
      <ProductSearch disabled={disabled} error={errors.lines?.message ?? errors.lines?.root?.message} onPick={addProduct} />
      {lines.fields.map((field, index) => (
        <ChallanLine key={field.id} form={form} index={index} disabled={disabled} error={lineErrors[index]} onRemove={() => lines.remove(index)} />
      ))}
      {values.lines.length > 0 && <p className="text-sm text-muted-foreground">The stock leaves your available stock now. The value is shown on the saved challan for information only; no tax is charged.</p>}
      <FormField label="Notes" error={errors.notes?.message}>
        {(control) => <Textarea {...control} {...form.register('notes')} rows={2} maxLength={500} disabled={disabled} />}
      </FormField>
      {shown && <SaveProblem problem={failure} onReload={() => undefined} prefix="The challan was not saved." />}
      {failure && unknown && (
        <FormError className="flex flex-wrap items-center justify-between gap-3">
          <span>
            Not sure it was saved. Check the <TextLink to={LIST}>challan list</TextLink> before trying again.
          </span>
          <Button type="submit" variant="outline" disabled={disabled}>
            Try again
          </Button>
        </FormError>
      )}
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="lg" disabled={disabled}>
          {create.isPending ? 'Saving…' : 'Save challan'}
        </Button>
        <Button asChild variant="outline" size="lg">
          <Link to={LIST}>Cancel</Link>
        </Button>
      </div>
      <UnsavedGuard when={isDirty && !created} />
    </form>
  )
}
