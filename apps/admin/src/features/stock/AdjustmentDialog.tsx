// UI-047: add or reduce the stock of one item with a reason; reduce shows the FEFO preview. The server decides whether the
// adjustment needs the Company Admin's approval (202) or is applied (201); the form never reads the approval value.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { formatDay, formatMoney, formatQuantity } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Textarea } from '@/shared/ui/textarea'
import { useDebounced } from '@/shared/use-debounced'
import { useRefusedFocus } from '@/shared/use-refused-focus'
import { useAllocationPreviewQuery, useCreateAdjustmentMutation, useSupplierChoices, type StockHolding, type StockItemDetail } from './api'
import { LineFields } from './LineFields'
import { adjustmentSchema, emptyLine, FEFO, NEW_HOLDING, quantityIssue, shortageText, toAdjustmentBody, type AdjustmentValues, type HoldingKind } from './values'

const holdingText = (holding: StockHolding, unitCode: string) =>
  `${holding.number}: ${formatQuantity(holding.quantity)} ${unitCode}${holding.expiryDate ? `, expires ${formatDay(holding.expiryDate)}` : ''}`

function FefoPreview({ item, quantity, holdingId }: { item: StockItemDetail; quantity: number | undefined; holdingId: string | undefined }) {
  const preview = useAllocationPreviewQuery(item.id, quantity, holdingId)
  const unitCode = item.unitCode ?? ''
  if (quantity === undefined) return null
  if (preview.isPending) return <p className="text-sm text-muted-foreground">Working out which stock is used…</p>
  if (!preview.data) return <p className="text-sm text-muted-foreground">The preview could not be loaded; the stock is still checked when you save.</p>
  const { data } = preview
  if (!data.sufficient) return <FormError>{shortageText({ itemName: item.name ?? '', available: data.available, unitCode }, formatQuantity)}</FormError>
  return (
    <section aria-label="Stock used" className="grid gap-1 rounded-md border p-3 text-sm">
      <p className="font-medium">Taken from (first to expire first)</p>
      <ul className="grid gap-1">
        {data.lines.map((line) => (
          <li key={line.holdingId}>
            {line.number}
            {line.expiryDate && `, expires ${formatDay(line.expiryDate)}`}: {formatQuantity(line.quantity)} {unitCode} at {formatMoney(line.unitCost)}
          </li>
        ))}
      </ul>
      {data.value != null && <p>Value: {formatMoney(data.value)}</p>}
    </section>
  )
}

export function AdjustmentDialog({ item, onClose, onCloseAutoFocus }: { item: StockItemDetail; onClose: () => void; onCloseAutoFocus: (event: Event) => void }) {
  const kind: HoldingKind = item.holdingKind ?? 'lot'
  const unit = { code: item.unitCode ?? '', decimals: item.unitDecimals ?? 0 }
  const create = useCreateAdjustmentMutation()
  const submit = useCreateSubmit(create.mutate)
  const suppliers = useSupplierChoices(kind)
  const [failure, setFailure] = useState<AppProblem>()
  const form = useForm<AdjustmentValues>({
    resolver: zodResolver(adjustmentSchema(kind, unit)),
    mode: 'onTouched',
    defaultValues: { direction: 'reduce', quantity: '', reason: '', holding: FEFO, line: emptyLine() },
  })
  const { errors } = form.formState
  const pending = create.isPending
  const setRefused = useRefusedFocus(form.setFocus, pending)
  const [direction, holding, quantityText] = useWatch({ control: form.control, name: ['direction', 'holding', 'quantity'] })
  const typed = useDebounced(quantityText.trim())
  const previewQuantity = direction === 'reduce' && typed && !quantityIssue(typed, unit) ? Number(typed) : undefined
  const holdings = item.holdings.filter((h) => direction === 'add' || h.quantity > 0)
  const newLabel = kind === 'batch' ? 'New batch' : 'New lot'

  const onSubmit = form.handleSubmit((values) => {
    setFailure(undefined)
    setRefused(undefined)
    submit(
      toAdjustmentBody(values, item.id, kind),
      (adjustment) => {
        if (adjustment.status === 'pending-approval') toast.success('Sent for approval; stock changes after the Company Admin approves.')
        else toast.success('Stock adjusted.')
        onClose()
      },
      (problem) => {
        const fields = Object.keys(problem.fieldErrors)
        if (fields.length > 0) {
          applyFieldErrors(form, { ...problem, fieldErrors: Object.fromEntries(Object.entries(problem.fieldErrors).map(([path, messages]) => [path.replace(/^newHolding\./, 'line.').replace(/^holdingId$/, 'holding'), messages])) })
          setRefused(fields[0] === 'reason' || fields[0] === 'quantity' ? fields[0] : undefined)
        } else setFailure(problem)
      },
    )
  })

  function failureText(problem: AppProblem) {
    if (problem.shortage) return shortageText(problem.shortage, formatQuantity)
    if (problem.code === 'stock-busy') return 'The stock of this item is busy. Try again.'
    return writeMessage(problem)
  }

  return (
    <Dialog open onOpenChange={(open) => !open && !pending && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Adjust stock</DialogTitle>
          <DialogDescription>
            {item.name}: on hand {formatQuantity(item.onHandQty ?? 0)} {unit.code}. Large adjustments wait for the Company Admin's approval.
          </DialogDescription>
        </DialogHeader>
        <form noValidate aria-label="Adjust stock" onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid gap-4">
          {failure && (
            <FormError className="flex flex-wrap items-center justify-between gap-3">
              <span>{failureText(failure)}</span>
              {(failure.code === 'stock-busy' || failure.code === 'network' || failure.status >= 500) && (
                // The same values go again with the same key, so a posting that did go through is not made twice.
                <Button type="submit" variant="outline" disabled={pending}>
                  Retry
                </Button>
              )}
            </FormError>
          )}
          <div className="grid items-start gap-4 sm:grid-cols-2">
            <Controller
              control={form.control}
              name="direction"
              render={({ field }) => (
                <FormField label="Direction" required>
                  {(control) => (
                    <Select
                      value={field.value}
                      onValueChange={(value) => {
                        field.onChange(value)
                        form.setValue('holding', value === 'reduce' ? FEFO : '')
                      }}
                      disabled={pending}
                    >
                      <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                        <SelectValue />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="reduce">Reduce</SelectItem>
                        <SelectItem value="add">Add</SelectItem>
                      </SelectContent>
                    </Select>
                  )}
                </FormField>
              )}
            />
            <FormField label={`Quantity (${unit.code})`} required error={errors.quantity?.message}>
              {(control) => <Input {...control} {...form.register('quantity')} inputMode="decimal" maxLength={13} autoComplete="off" disabled={pending} />}
            </FormField>
            <Controller
              control={form.control}
              name="holding"
              render={({ field }) => (
                <FormField label={kind === 'batch' ? 'Batch' : 'Lot'} required error={errors.holding?.message} className="sm:col-span-2">
                  {(control) => (
                    <Select key={direction} value={field.value || undefined} onValueChange={field.onChange} disabled={pending}>
                      <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                        <SelectValue placeholder={kind === 'batch' ? 'Choose a batch' : 'Choose a lot'} />
                      </SelectTrigger>
                      <SelectContent>
                        {direction === 'reduce' && <SelectItem value={FEFO}>FEFO (recommended)</SelectItem>}
                        {holdings.map((entry) => (
                          <SelectItem key={entry.id} value={entry.id}>
                            {holdingText(entry, unit.code)}
                          </SelectItem>
                        ))}
                        {direction === 'add' && <SelectItem value={NEW_HOLDING}>{newLabel}</SelectItem>}
                      </SelectContent>
                    </Select>
                  )}
                </FormField>
              )}
            />
          </div>
          {direction === 'add' && holding === NEW_HOLDING && (
            <fieldset className="grid gap-3 rounded-lg border p-4" disabled={pending}>
              <legend className="px-1 font-medium">{newLabel}</legend>
              <LineFields form={form} name={(field) => `line.${field}`} errors={errors.line} kind={kind} unitCode={unit.code} disabled={pending} suppliers={suppliers} withQuantity={false} />
            </fieldset>
          )}
          {direction === 'reduce' && <FefoPreview item={item} quantity={previewQuantity} holdingId={holding === FEFO ? undefined : holding} />}
          <FormField label="Reason" required error={errors.reason?.message}>
            {(control) => <Textarea {...control} {...form.register('reason')} rows={2} maxLength={500} disabled={pending} />}
          </FormField>
          <DialogFooter>
            <Button type="button" variant="outline" disabled={pending} onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" disabled={pending}>
              {pending ? 'Saving…' : 'Save adjustment'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
