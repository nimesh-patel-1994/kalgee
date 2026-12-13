// UI-066, UI-067: refusing a pending purchase order needs a note; the order returns to an editable draft.
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Textarea } from '@/shared/ui/textarea'
import { useRejectOrderMutation, type PurchaseOrderSummary } from './api'

const noteSchema = z.object({ note: z.string().trim().min(3, 'Enter a note of at least 3 characters.').max(500, 'Use up to 500 characters.') })

export function RejectOrderDialog({
  order,
  onClose,
  onDecided,
}: {
  order: Pick<PurchaseOrderSummary, 'id' | 'number' | 'supplierName' | 'version'>
  onClose: () => void
  /** Another decision came first. */
  onDecided: () => void
}) {
  const reject = useRejectOrderMutation()
  const form = useForm<{ note: string }>({ resolver: zodResolver(noteSchema), mode: 'onTouched', defaultValues: { note: '' } })
  const { errors } = form.formState
  const failure = reject.error ? problemOf(reject.error) : undefined

  const onSubmit = form.handleSubmit(({ note }) =>
    reject.mutate(
      { purchaseOrderId: order.id, version: order.version, note: note.trim() },
      {
        onSuccess: () => {
          toast.success('Purchase order rejected.')
          onClose()
        },
        onError: (cause) => {
          const problem = problemOf(cause)
          if (problem.code === 'approval-already-decided') onDecided()
          else if (problem.fieldErrors.note) form.setError('note', { type: 'server', message: problem.fieldErrors.note.join(' ') })
        },
      },
    ),
  )

  return (
    <Dialog open onOpenChange={(open) => !open && !reject.isPending && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Reject this purchase order?</DialogTitle>
          <DialogDescription>
            {order.number}, {order.supplierName}. It returns to a draft; the requester sees your note.
          </DialogDescription>
        </DialogHeader>
        <form noValidate aria-label="Reject purchase order" onSubmit={(event) => void onSubmit(event)} aria-busy={reject.isPending} className="grid gap-4">
          {failure && failure.code !== 'approval-already-decided' && !failure.fieldErrors.note && <FormError>{writeMessage(failure)}</FormError>}
          <FormField label="Note" required error={errors.note?.message}>
            {(control) => <Textarea {...control} {...form.register('note')} rows={3} maxLength={500} disabled={reject.isPending} />}
          </FormField>
          <DialogFooter>
            <Button type="button" variant="outline" disabled={reject.isPending} onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" variant="destructive" disabled={reject.isPending}>
              {reject.isPending ? 'Rejecting…' : 'Reject order'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
