// UI-052: record wastage, spoilage, misprint (labels only) or damage of one item. As for an adjustment, the server decides whether
// it waits for the Company Admin's approval (202) or is posted (201).
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { formatQuantity } from '@/shared/lib/format'
import { ChoiceField } from '@/shared/choice-field'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Textarea } from '@/shared/ui/textarea'
import { useRecordWastageMutation, type StockItemDetail } from './api'
import { FEFO, holdingText, shortageText, toWastageBody, WASTAGE_REASONS, wastageSchema, type WastageValues } from './values'

export function WastageDialog({ item, onClose, onCloseAutoFocus }: { item: StockItemDetail; onClose: () => void; onCloseAutoFocus: (event: Event) => void }) {
  const unit = { code: item.unitCode ?? '', decimals: item.unitDecimals ?? 0 }
  const record = useRecordWastageMutation()
  const submit = useCreateSubmit(record.mutate)
  const [failure, setFailure] = useState<AppProblem>()
  const form = useForm<WastageValues>({
    resolver: zodResolver(wastageSchema(unit)),
    mode: 'onTouched',
    defaultValues: { reason: '', quantity: '', holding: FEFO, note: '' },
  })
  const { errors } = form.formState
  const pending = record.isPending

  const onSubmit = form.handleSubmit((values) => {
    setFailure(undefined)
    submit(
      toWastageBody(values, item.id),
      (result) => {
        if (result.status === 'pending-approval') toast.success('Sent for approval; stock changes after the Company Admin approves.')
        else toast.success('Wastage recorded.')
        onClose()
      },
      (problem) => {
        if (Object.keys(problem.fieldErrors).length > 0) applyFieldErrors(form, problem)
        else setFailure(problem)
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
      <DialogContent className="max-h-[90vh] overflow-y-auto" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Record wastage</DialogTitle>
          <DialogDescription>
            {item.name}: on hand {formatQuantity(item.onHandQty ?? 0)} {unit.code}. A large value waits for the Company Admin's approval.
          </DialogDescription>
        </DialogHeader>
        <form noValidate aria-label="Record wastage" onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid gap-4">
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
          <ChoiceField
            form={form}
            name="reason"
            label="Reason"
            required
            placeholder="Choose a reason"
            options={WASTAGE_REASONS.filter(([code]) => code !== 'misprint' || item.itemType === 'label')}
            error={errors.reason?.message}
            disabled={pending}
          />
          <FormField label={`Quantity (${unit.code})`} required error={errors.quantity?.message}>
            {(control) => <Input {...control} {...form.register('quantity')} inputMode="decimal" maxLength={13} autoComplete="off" disabled={pending} />}
          </FormField>
          <ChoiceField
            form={form}
            name="holding"
            label={item.holdingKind === 'batch' ? 'Batch' : 'Lot'}
            options={[
              [FEFO, 'FEFO (recommended)'],
              ...item.holdings.filter((entry) => entry.quantity > 0).map((entry): [string, string] => [entry.id, holdingText(entry, unit.code)]),
            ]}
            disabled={pending}
          />
          <FormField label="Note" error={errors.note?.message}>
            {(control) => <Textarea {...control} {...form.register('note')} rows={2} maxLength={500} disabled={pending} />}
          </FormField>
          <DialogFooter>
            <Button type="button" variant="outline" disabled={pending} onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" disabled={pending}>
              {pending ? 'Saving…' : 'Save wastage'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
