// A pop-up that asks for the reason of an action before it runs (status change, 'login as').
import { useState } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm, useWatch } from 'react-hook-form'
import { applyFieldErrors } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle, DialogTrigger } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { REASON_MIN, reasonSchema, type ReasonValues } from './schemas'

interface Props {
  title: string
  description: string
  confirmLabel: string
  destructive?: boolean
  /** Rejects with the request error, which the dialog shows; resolving closes it. */
  onConfirm: (reason: string) => Promise<unknown>
}

function ReasonForm({ confirmLabel, destructive, onConfirm, onDone }: Pick<Props, 'confirmLabel' | 'destructive' | 'onConfirm'> & { onDone: () => void }) {
  const form = useForm<ReasonValues>({ resolver: zodResolver(reasonSchema), mode: 'onTouched', defaultValues: { reason: '' } })
  const [failure, setFailure] = useState<string>()
  const { errors, isSubmitting } = form.formState
  const reason = useWatch({ control: form.control, name: 'reason' })

  const onSubmit = form.handleSubmit(async (values) => {
    setFailure(undefined)
    try {
      await onConfirm(values.reason)
      onDone()
    } catch (error) {
      const problem = problemOf(error)
      applyFieldErrors(form, problem)
      setFailure(writeMessage(problem))
    }
  })

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={isSubmitting} className="grid gap-4">
      {failure && <FormError>{failure}</FormError>}
      <FormField label="Reason" required hint={`At least ${REASON_MIN} characters. Kept with the record.`} error={errors.reason?.message}>
        {(control) => <Input {...control} {...form.register('reason')} maxLength={500} autoComplete="off" />}
      </FormField>
      <DialogFooter>
        <Button type="submit" variant={destructive ? 'destructive' : 'default'} disabled={isSubmitting || reason.trim().length < REASON_MIN}>
          {confirmLabel}
        </Button>
      </DialogFooter>
    </form>
  )
}

export function ReasonDialog({ label, title, description, variant = 'outline', disabled, ...form }: Props & { label: string; variant?: 'outline' | 'default'; disabled?: boolean }) {
  const [open, setOpen] = useState(false)
  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild>
        <Button type="button" variant={variant} disabled={disabled}>
          {label}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>{description}</DialogDescription>
        </DialogHeader>
        <ReasonForm {...form} onDone={() => setOpen(false)} />
      </DialogContent>
    </Dialog>
  )
}
