// UI-082: brings the unsold stock of a challan back to the batches it left; each quantity is at most what is still open.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { isUnknown } from '@/features/purchasing/payment-values'
import { writeMessage } from '@/features/access/messages'
import { formatQuantity } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { batchLabel } from './invoice-values'
import { useReturnChallanStockMutation, type ChallanReturnRequest, type DeliveryChallan } from './returns-api'

const QUANTITY = /^[0-9]{1,9}(\.[0-9]{1,3})?$/

export function ReturnUnsoldDialog({ challan, onClose, onReload, onCloseAutoFocus }: { challan: DeliveryChallan; onClose: () => void; onReload: () => Promise<unknown>; onCloseAutoFocus: (event: Event) => void }) {
  const returns = useReturnChallanStockMutation(challan.id)
  const submit = useCreateSubmit<ChallanReturnRequest, DeliveryChallan>(returns.mutate)
  // The lines are fixed when the dialog opens.
  const [open] = useState(() => challan.lines.filter((line) => line.openQty > 0))
  const [lineErrors, setLineErrors] = useState<Record<string, string>>({})
  const schema = z.object({
    lines: z
      .array(z.object({ deliveryChallanLineId: z.string(), quantity: z.string().trim() }))
      .superRefine((lines, context) => {
        let any = false
        for (const [index, { quantity }] of lines.entries()) {
          if (quantity === '' || Number(quantity) === 0) continue
          any = true
          const line = open[index]!
          if (!QUANTITY.test(quantity)) context.addIssue({ code: 'custom', path: [index, 'quantity'], message: 'Enter a quantity with at most 3 decimals.' })
          else if (Number(quantity) > line.openQty) context.addIssue({ code: 'custom', path: [index, 'quantity'], message: `Only ${formatQuantity(line.openQty)} ${line.unitCode} are still open.` })
        }
        if (!any) context.addIssue({ code: 'custom', message: 'Enter a quantity for at least one line.' })
      }),
  })
  type Values = z.infer<typeof schema>
  const form = useForm<Values>({ resolver: zodResolver(schema), mode: 'onTouched', defaultValues: { lines: open.map((line) => ({ deliveryChallanLineId: line.id, quantity: '' })) } })
  const { errors } = form.formState
  const failure = returns.error ? problemOf(returns.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)
  const rootMessage = errors.lines?.root?.message ?? errors.lines?.message

  const onSubmit = form.handleSubmit((values) => {
    const chosen = values.lines.filter((line) => line.quantity !== '' && Number(line.quantity) !== 0)
    setLineErrors({})
    submit(
      { lines: chosen.map((line) => ({ deliveryChallanLineId: line.deliveryChallanLineId, quantity: Number(line.quantity) })) },
      () => {
        toast.success('Unsold stock returned.')
        onClose()
      },
      (problem) => {
        if (problem.code !== 'challan-quantity-exceeded') return
        // Part of it was invoiced or returned meanwhile: show the open quantities again.
        const named = problem.lineIndex === undefined ? undefined : chosen[problem.lineIndex]
        if (named) setLineErrors({ [named.deliveryChallanLineId]: problem.detail ?? 'More than is still open.' })
        void onReload()
      },
    )
  })

  const disabled = returns.isPending
  const shown = failure && !unknown && !(failure.code === 'challan-quantity-exceeded' && Object.keys(lineErrors).length > 0)

  return (
    <Dialog open onOpenChange={(next) => !next && !disabled && onClose()}>
      <DialogContent className="max-h-screen overflow-y-auto sm:max-w-2xl" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Return unsold stock</DialogTitle>
          <DialogDescription>{challan.number}: the quantities go back into the batches they were sent from. The challan closes when nothing is left open.</DialogDescription>
        </DialogHeader>
        <form noValidate aria-label="Return unsold stock" onSubmit={(event) => void onSubmit(event)} aria-busy={disabled} className="grid gap-4">
          {open.map((line, index) => (
            <FormField
              key={line.id}
              label={`${line.itemName}, ${batchLabel(line)}: quantity to return (${line.unitCode}, ${formatQuantity(line.openQty)} open)`}
              error={lineErrors[line.id] ?? errors.lines?.[index]?.quantity?.message}
            >
              {(control) => <Input {...control} {...form.register(`lines.${index}.quantity`)} inputMode="decimal" maxLength={13} autoComplete="off" disabled={disabled} />}
            </FormField>
          ))}
          {rootMessage && <FormError>{rootMessage}</FormError>}
          {shown && <FormError>The stock was not returned. {writeMessage(failure)}</FormError>}
          {failure && unknown && <FormError>{writeMessage(failure)} The result is unknown: the stock may have been returned. Check the challan, or press Return stock again without changes.</FormError>}
          <DialogFooter>
            <Button type="button" variant="outline" disabled={disabled} onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" disabled={disabled}>
              {disabled ? 'Returning…' : 'Return stock'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
