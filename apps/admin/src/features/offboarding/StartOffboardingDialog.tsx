// UI-031: starting an offboarding needs the company name typed and a reason.
import { useRef, useState, type RefObject } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { applyFieldErrors } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import type { Company } from '@/features/platform-companies/api'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle, DialogTrigger } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useStartOffboardingMutation } from './api'

const schemaOf = (name: string) =>
  z.object({
    // Compared exactly, as the server does.
    confirmName: z.string().refine((value) => value === name, 'Type the company name exactly as it is shown.'),
    reason: z.string().trim().min(1, 'Enter the reason.').max(500, 'Use at most 500 characters.'),
    retentionDays: z
      .string()
      .trim()
      .refine((value) => !value || (/^\d+$/.test(value) && Number(value) >= 30 && Number(value) <= 3650), 'Enter a whole number from 30 to 3650.'),
  })
type Values = z.infer<ReturnType<typeof schemaOf>>

function StartForm({ company, onDone }: { company: Company; onDone: () => void }) {
  const mutation = useStartOffboardingMutation(company.id)
  const submit = useCreateSubmit(mutation.mutate)
  const form = useForm<Values>({ resolver: zodResolver(schemaOf(company.name)), mode: 'onTouched', defaultValues: { confirmName: '', reason: '', retentionDays: '' } })
  const { errors } = form.formState
  const pending = mutation.isPending

  const onSubmit = form.handleSubmit(({ confirmName, reason, retentionDays }) =>
    submit(
      { confirmName, reason, ...(retentionDays && { retentionDays: Number(retentionDays) }) },
      () => {
        toast.success(`Offboarding of ${company.name} has started.`)
        onDone()
      },
      (refusal) => {
        if (refusal.code === 'name-mismatch') form.setError('confirmName', { type: 'server', message: writeMessage(refusal) })
        else applyFieldErrors(form, refusal)
      },
    ),
  )

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid gap-4">
      {mutation.isError && <FormError>{writeMessage(problemOf(mutation.error))}</FormError>}
      <FormField label="Company name" required hint={`Type "${company.name}" to confirm.`} error={errors.confirmName?.message}>
        {(control) => <Input {...control} {...form.register('confirmName')} maxLength={200} autoComplete="off" disabled={pending} />}
      </FormField>
      <FormField label="Reason" required hint="Kept with the record." error={errors.reason?.message}>
        {(control) => <Input {...control} {...form.register('reason')} maxLength={500} autoComplete="off" disabled={pending} />}
      </FormField>
      <FormField label="Days to keep the data (optional)" hint="From 30 to 3650. Empty uses the platform setting." error={errors.retentionDays?.message}>
        {(control) => <Input {...control} {...form.register('retentionDays')} inputMode="numeric" maxLength={4} autoComplete="off" disabled={pending} />}
      </FormField>
      <DialogFooter>
        <Button type="submit" variant="destructive" disabled={pending}>
          Start offboarding
        </Button>
      </DialogFooter>
    </form>
  )
}

export function StartOffboardingDialog({ company, focusAfterStart }: { company: Company; focusAfterStart: RefObject<HTMLElement | null> }) {
  const [open, setOpen] = useState(false)
  const started = useRef(false)
  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild>
        <Button type="button" variant="outline">
          Offboard
        </Button>
      </DialogTrigger>
      <DialogContent
        className="max-h-[90vh] overflow-y-auto"
        // After a start the trigger goes away, so the focus goes to a target that stays.
        onCloseAutoFocus={(event) => {
          if (!started.current) return
          event.preventDefault()
          focusAfterStart.current?.focus()
        }}
      >
        <DialogHeader>
          <DialogTitle>Offboard {company.name}?</DialogTitle>
          <DialogDescription>
            The company is suspended at once and its data is exported. After the retention date the data is deleted for good. Until then you can cancel.
          </DialogDescription>
        </DialogHeader>
        <StartForm
          company={company}
          onDone={() => {
            started.current = true
            setOpen(false)
          }}
        />
      </DialogContent>
    </Dialog>
  )
}
