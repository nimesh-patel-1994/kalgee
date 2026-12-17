// UI-076: one product line of the invoice form, with the batches the server's preview took for it.
import { useState } from 'react'
import { useWatch, type UseFormReturn } from 'react-hook-form'
import { formatQuantity, formatUnitPrice } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { useBatchesQuery, type SalesInvoicePreview } from './api'
import { batchLabel, type InvoiceValues } from './invoice-values'

const FEFO = 'fefo'

export function InvoiceLine({
  form,
  index,
  parts,
  problems,
  disabled,
  onRemove,
}: {
  form: UseFormReturn<InvoiceValues>
  index: number
  /** The preview's batch parts of this line. */
  parts: SalesInvoicePreview['lines']
  problems: string[]
  disabled: boolean
  onRemove: () => void
}) {
  const line = useWatch({ control: form.control, name: `lines.${index}` })
  const errors = form.formState.errors.lines?.[index]
  const [choosing, setChoosing] = useState(false)
  const [percent, setPercent] = useState('')
  const batches = useBatchesQuery(line?.stockItemId ?? '', choosing)
  if (!line) return null
  const first = parts[0]
  const rate = form.register(`lines.${index}.rate`)

  // The percentage is a helper only: the amount is what is sent.
  const applyPercent = (value: string) => {
    setPercent(value)
    const share = Number(value)
    const price = Number(form.getValues(`lines.${index}.rate`))
    const quantity = Number(form.getValues(`lines.${index}.quantity`))
    // shortcut(UI-076): worked out once, on the first batch's rate; upgrade when the discount should follow later changes.
    if (!value.trim() || !(share >= 0 && share <= 100) || !(price > 0) || !(quantity > 0)) return
    form.setValue(`lines.${index}.discount`, (Math.round(quantity * price * share) / 100).toFixed(2), { shouldDirty: true, shouldValidate: true })
  }

  return (
    <fieldset className="grid min-w-0 items-start gap-4 rounded-lg border p-4 sm:grid-cols-4">
      <legend className="px-1 font-medium">
        Line {index + 1}: {line.name}
      </legend>
      <p className="text-sm text-muted-foreground sm:col-span-4">
        HSN {line.hsnCode}, GST {line.igstRate} %{line.taxType !== 'taxable' && ` (${line.taxType})`}
      </p>
      <FormField label={`Quantity (${line.unitCode})`} required error={errors?.quantity?.message}>
        {(control) => <Input {...control} {...form.register(`lines.${index}.quantity`)} disabled={disabled} inputMode="decimal" maxLength={11} autoComplete="off" />}
      </FormField>
      <FormField label="Rate (₹)" error={errors?.rate?.message}>
        {(control) => (
          <Input
            {...control}
            {...rate}
            disabled={disabled}
            inputMode="decimal"
            maxLength={13}
            autoComplete="off"
            onChange={(event) => {
              form.setValue(`lines.${index}.rateEdited`, true)
              void rate.onChange(event)
            }}
            onBlur={(event) => {
              void rate.onBlur(event)
              // An emptied rate goes back to the batch's price.
              if (event.target.value.trim()) return
              form.setValue(`lines.${index}.rateEdited`, false)
              if (first) form.setValue(`lines.${index}.rate`, String(first.rate))
            }}
          />
        )}
      </FormField>
      <FormField label="Discount (₹)" error={errors?.discount?.message}>
        {(control) => <Input {...control} {...form.register(`lines.${index}.discount`)} disabled={disabled} inputMode="decimal" maxLength={11} autoComplete="off" />}
      </FormField>
      <FormField label="Discount %">
        {(control) => <Input {...control} value={percent} onChange={(event) => applyPercent(event.target.value)} disabled={disabled} inputMode="decimal" maxLength={5} autoComplete="off" />}
      </FormField>

      <div className="grid grid-cols-1 gap-2 sm:col-span-4">
        {parts.length === 1 && first && <p>{batchLabel(first)}</p>}
        {parts.length > 1 && (
          <ul aria-label={`Batches of line ${index + 1}`} className="grid gap-1">
            {parts.map((part) => (
              <li key={part.batchId}>
                {batchLabel(part)}: {formatQuantity(part.quantity)} {line.unitCode} at {formatUnitPrice(part.rate)}
              </li>
            ))}
          </ul>
        )}
        {choosing && (
          // As wide as the line, so a long batch label does not widen the page on a phone.
          <FormField label="Batch">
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
          <p role="alert" className="text-sm text-destructive">
            The batches could not be loaded.
          </p>
        )}
        {problems.length > 0 && <FormError>{problems.join(' ')}</FormError>}
        <div className="flex flex-wrap gap-2">
          {!choosing && (
            <Button type="button" variant="outline" disabled={disabled} onClick={() => setChoosing(true)} aria-label={`Choose batch for line ${index + 1}`}>
              Choose batch
            </Button>
          )}
          <Button type="button" variant="outline" disabled={disabled} onClick={onRemove} aria-label={`Remove line ${index + 1}`}>
            Remove line
          </Button>
        </div>
      </div>
    </fieldset>
  )
}
