// UI-068: quantities per order line, split into batches or lots, found by scanning a code.
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useState } from 'react'
import { useFieldArray, useForm, type UseFormReturn } from 'react-hook-form'
import { useNavigate } from 'react-router'
import { toast } from 'sonner'
import type { AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { formatQuantity } from '@/shared/lib/format'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { TextLink } from '@/shared/ui/text-link'
import { Textarea } from '@/shared/ui/textarea'
import { UnsavedGuard } from '@/shared/unsaved-guard'
import { useCreateReceiptMutation, type GoodsReceipt, type GoodsReceiptCreate, type PurchaseOrder } from './api'
import { AddPhotos, PhotoList } from './DeliveryPhotos'
import { companyToday, emptySplit, lineForCode, MAX_RECEIPT_LINES, overMessage, receiveSchema, toReceiptBody, toReceiveValues, type OrderLine, type ReceiveValues } from './receive-values'

/** Only a 4xx is a refusal; "in progress" means an earlier send of this receipt is still running. */
const isUnknown = ({ status, code }: AppProblem) => status < 400 || status >= 500 || code === 'idempotency-in-progress'

function ReceiveLine({ form, index, line }: { form: UseFormReturn<ReceiveValues>; index: number; line: OrderLine }) {
  const splits = useFieldArray({ control: form.control, name: `lines.${index}.splits` })
  const batch = line.holdingKind === 'batch'
  const kind = batch ? 'Batch' : 'Lot'
  const errors = form.formState.errors.lines?.[index]?.splits

  const field = (position: number, name: keyof ReturnType<typeof emptySplit>, label: string, props: React.ComponentProps<typeof Input>, required?: boolean) => (
    <FormField label={label} required={required} error={errors?.[position]?.[name]?.message}>
      {(control) => <Input {...control} {...props} {...form.register(`lines.${index}.splits.${position}.${name}`)} />}
    </FormField>
  )

  return (
    <fieldset className="grid min-w-0 gap-3 rounded-lg border p-4">
      <legend className="px-1 font-semibold">{line.itemName}</legend>
      <p className="text-sm text-muted-foreground">
        {line.itemCode ? `${line.itemCode}. ` : ''}Ordered {formatQuantity(line.quantity)}, received {formatQuantity(line.receivedQty)},{' '}
        <strong>
          open {formatQuantity(line.openQty)} {line.unitCode}
        </strong>
      </p>
      {splits.fields.map((split, position) => (
        <div key={split.id} role="group" aria-label={`${kind} ${position + 1} of ${line.itemName}`} className="grid items-start gap-3 sm:grid-cols-3">
          {field(position, 'quantity', `Quantity (${line.unitCode})`, { inputMode: 'decimal' })}
          {field(position, 'number', `${kind} number`, { maxLength: 30, placeholder: 'Automatic if empty' })}
          {batch && field(position, 'manufacturedOn', 'Manufactured', { type: 'date' })}
          {field(position, 'expiryDate', 'Expiry date', { type: 'date' }, batch)}
          {batch && field(position, 'mrp', 'MRP', { inputMode: 'decimal', placeholder: 'From the product' })}
          {batch && field(position, 'sellingPrice', 'Selling price', { inputMode: 'decimal', placeholder: 'From the product' })}
          {splits.fields.length > 1 && (
            <Button type="button" variant="outline" className="justify-self-start" aria-label={`Remove ${kind.toLowerCase()} ${position + 1} of ${line.itemName}`} onClick={() => splits.remove(position)}>
              Remove
            </Button>
          )}
        </div>
      ))}
      <Button type="button" variant="outline" className="justify-self-start" aria-label={`Add another ${kind.toLowerCase()} for ${line.itemName}`} onClick={() => splits.append(emptySplit())}>
        Add another {kind.toLowerCase()}
      </Button>
    </fieldset>
  )
}

export function ReceiveForm({ order, onRefused }: { order: PurchaseOrder; onRefused: () => void }) {
  const navigate = useNavigate()
  const create = useCreateReceiptMutation()
  const submit = useCreateSubmit<GoodsReceiptCreate, GoodsReceipt>(create.mutate)
  const [photos, setPhotos] = useState<string[]>([])
  const [uploading, setUploading] = useState(false)
  /** The submission whose result is unknown (network or server failure). */
  const [unresolved, setUnresolved] = useState<string>()
  const signature = (values: unknown) => JSON.stringify([values, photos])
  const schema = receiveSchema(order.lines, (values) => signature(values) === unresolved)
  const form = useForm<ReceiveValues>({ resolver: zodResolver(schema), mode: 'onTouched', defaultValues: toReceiveValues(order) })
  const { errors, isDirty } = form.formState
  const [code, setCode] = useState('')
  const [unknownCode, setUnknownCode] = useState(false)
  const [message, setMessage] = useState<string>()
  const [created, setCreated] = useState<string>()
  // The lines the form was opened with; their figures follow the latest order.
  const [lineIds] = useState(() => form.getValues('lines').map((line) => line.lineId))
  const disabled = create.isPending || Boolean(created)
  const failure = create.error ? problemOf(create.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)
  const fieldMessages = Object.values(failure?.fieldErrors ?? {}).flat()

  // Leaves once the guard knows that nothing is unsaved any more.
  useEffect(() => {
    if (created) void navigate(`/purchasing/receipts/${created}`, { replace: true })
  }, [created, navigate])

  const find = () => {
    if (!code.trim()) return
    const line = lineForCode(
      order.lines.filter((l) => lineIds.includes(l.id)),
      code,
    )
    setUnknownCode(!line)
    setCode('')
    if (line) form.setFocus(`lines.${lineIds.indexOf(line.id)}.splits.0.quantity`)
  }

  const refused = (problem: AppProblem) => {
    const over = problem.overReceipt
    if (over) {
      const index = lineIds.indexOf(over.purchaseOrderLineId)
      const line = order.lines.find((l) => l.id === over.purchaseOrderLineId)
      if (index >= 0) form.setError(`lines.${index}.splits.0.quantity`, { type: 'server', message: overMessage(over.open, line?.unitCode ?? '') })
    }
    // The open quantities or the order's status have changed.
    if (over || problem.code === 'po-not-receivable') onRefused()
  }

  const onSubmit = form.handleSubmit((values) => {
    const body = toReceiptBody(order.id, values, order.lines, photos)
    const problem =
      body.lines.length === 0
        ? 'Enter the quantity received on at least one line.'
        : body.lines.length > MAX_RECEIPT_LINES
          ? `Receive at most ${MAX_RECEIPT_LINES} entries at once.`
          : undefined
    setMessage(problem)
    if (problem) return
    submit(
      body,
      (receipt) => {
        toast.success(`Goods received: ${receipt.number}.`)
        setCreated(receipt.id)
      },
      (problem) => {
        // A refusal settles it: the check applies again.
        setUnresolved(isUnknown(problem) ? signature(values) : undefined)
        refused(problem)
      },
    )
  })

  return (
    <div className="grid max-w-4xl gap-4">
      <UnsavedGuard when={(isDirty || photos.length > 0) && !created} />
      {/* Outside the form: Enter from a scanner finds the line and submits nothing. */}
      <FormField label="Scan or type code" hint="Barcode, SKU or code, then Enter." error={unknownCode ? 'No line for this code.' : undefined} className="max-w-sm">
        {(control) => (
          <Input
            {...control}
            value={code}
            autoComplete="off"
            onChange={(event) => setCode(event.target.value)}
            onKeyDown={(event) => {
              if (event.key !== 'Enter') return
              event.preventDefault()
              find()
            }}
          />
        )}
      </FormField>
      <form noValidate className="grid gap-4" onSubmit={(event) => void onSubmit(event)}>
        {lineIds.map((lineId, index) => {
          const line = order.lines.find((l) => l.id === lineId)
          return line && <ReceiveLine key={lineId} form={form} index={index} line={line} />
        })}
        <div className="grid items-start gap-3 sm:grid-cols-2">
          <FormField label="Received on" hint="Today if empty." error={errors.receivedOn?.message}>
            {(control) => <Input {...control} type="date" max={companyToday()} {...form.register('receivedOn')} />}
          </FormField>
          <FormField label="Challan number" error={errors.challanNumber?.message}>
            {(control) => <Input {...control} maxLength={40} {...form.register('challanNumber')} />}
          </FormField>
        </div>
        <FormField label="Notes" error={errors.notes?.message}>
          {(control) => <Textarea {...control} maxLength={1000} {...form.register('notes')} />}
        </FormField>
        {photos.length > 0 && <PhotoList fileIds={photos} onRemove={(id) => setPhotos((all) => all.filter((other) => other !== id))} />}
        <AddPhotos count={photos.length} disabled={disabled} onUploaded={(ids) => setPhotos((all) => [...all, ...ids])} onBusyChange={setUploading} />
        {message && <FormError>{message}</FormError>}
        {failure && !unknown && <SaveProblem problem={failure} onReload={onRefused} prefix="Nothing was received." />}
        {failure && unknown && (
          <FormError>
            {writeMessage(failure)} The result is unknown: the goods may have been received. Check the{' '}
            <TextLink to={`/purchasing/orders/${order.id}`}>goods receipts of this order</TextLink>, or press Receive goods again without changes.
          </FormError>
        )}
        {fieldMessages.length > 0 && <FormError>{fieldMessages.join(' ')}</FormError>}
        <div>
          <Button type="submit" disabled={disabled || uploading}>
            {create.isPending ? 'Receiving…' : 'Receive goods'}
          </Button>
        </div>
      </form>
    </div>
  )
}
