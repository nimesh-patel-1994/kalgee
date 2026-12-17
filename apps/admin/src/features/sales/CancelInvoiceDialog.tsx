// UI-077: cancelling an invoice needs a reason; the server decides whether it may still be cancelled.
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Textarea } from '@/shared/ui/textarea'
import { useCancelInvoiceMutation, type CancelInvoice, type SalesInvoice } from './api'

const schema = z.object({ reason: z.string().trim().min(3, 'Enter a reason of at least 3 characters.').max(500, 'Use up to 500 characters.') })

export function CancelInvoiceDialog({ invoice, onClose, onReload }: { invoice: SalesInvoice; onClose: () => void; onReload: () => void }) {
  const cancel = useCancelInvoiceMutation()
  const submit = useCreateSubmit<CancelInvoice, SalesInvoice>(cancel.mutate)
  const form = useForm<{ reason: string }>({ resolver: zodResolver(schema), mode: 'onTouched', defaultValues: { reason: '' } })
  const { errors } = form.formState
  const failure = cancel.error ? problemOf(cancel.error) : undefined

  const onSubmit = form.handleSubmit(({ reason }) =>
    submit(
      { salesInvoiceId: invoice.id, version: invoice.version, reason: reason.trim() },
      () => {
        toast.success('Invoice cancelled.')
        onClose()
      },
      (problem) => {
        if (problem.code === 'conflict-version') onReload()
        else if (problem.fieldErrors.reason) form.setError('reason', { type: 'server', message: problem.fieldErrors.reason.join(' ') })
      },
    ),
  )

  return (
    <Dialog open onOpenChange={(open) => !open && !cancel.isPending && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Cancel this invoice?</DialogTitle>
          <DialogDescription>{invoice.number} keeps its number and is shown as cancelled. Its stock returns to the same batches.</DialogDescription>
        </DialogHeader>
        <form noValidate aria-label="Cancel invoice" onSubmit={(event) => void onSubmit(event)} aria-busy={cancel.isPending} className="grid gap-4">
          {failure && !failure.fieldErrors.reason && <FormError>{writeMessage(failure)}</FormError>}
          <FormField label="Reason" required error={errors.reason?.message}>
            {(control) => <Textarea {...control} {...form.register('reason')} rows={3} maxLength={500} disabled={cancel.isPending} />}
          </FormField>
          <DialogFooter>
            <Button type="button" variant="outline" disabled={cancel.isPending} onClick={onClose}>
              Keep invoice
            </Button>
            <Button type="submit" variant="destructive" disabled={cancel.isPending}>
              {cancel.isPending ? 'Cancelling…' : 'Cancel invoice'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
