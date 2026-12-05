// UI-027: create or change an announcement. Times are typed in the browser's time zone and sent as UTC.
import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Textarea } from '@/shared/ui/textarea'
import { useCreateAnnouncementMutation, useUpdateAnnouncementMutation, type Announcement, type AnnouncementWrite } from './api'
import { KINDS } from './labels'

const text = (message: string, max: number) => z.string().trim().min(1, message).max(max, `Use at most ${max} characters.`)
const schema = z
  .object({
    kind: z.enum(['announcement', 'maintenance']),
    title: text('Enter a title.', 120),
    body: text('Enter the message.', 2000),
    startsAt: z.string().min(1, 'Enter the start date and time.'),
    endsAt: z.string(),
  })
  .refine((values) => !values.endsAt || values.endsAt > values.startsAt, { path: ['endsAt'], message: 'The end must be after the start.' })
type Values = z.infer<typeof schema>

/** A server date-time as the value of a `datetime-local` input (local time, to the minute). */
function toLocalInput(iso: string) {
  const date = new Date(iso)
  return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 16)
}

/** An untouched time keeps the server's own value, seconds included. */
const toServer = (local: string, saved?: string | null) => (saved && toLocalInput(saved) === local ? saved : new Date(local).toISOString())

const toValues = (announcement: Announcement): Values => ({
  kind: announcement.kind,
  title: announcement.title,
  body: announcement.body,
  startsAt: toLocalInput(announcement.startsAt),
  endsAt: announcement.endsAt ? toLocalInput(announcement.endsAt) : '',
})

export function AnnouncementDialog({
  announcement,
  onClose,
  onCloseAutoFocus,
}: {
  /** Absent for a new one. */
  announcement?: Announcement
  onClose: () => void
  onCloseAutoFocus: (event: Event) => void
}) {
  const create = useCreateAnnouncementMutation()
  const update = useUpdateAnnouncementMutation()
  const submit = useCreateSubmit(create.mutate)
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    mode: 'onTouched',
    defaultValues: { kind: 'announcement', title: '', body: '', startsAt: toLocalInput(new Date().toISOString()), endsAt: '' },
    // A re-read (after a 409) updates untouched fields and keeps what the user typed.
    values: announcement && toValues(announcement),
    resetOptions: { keepDirtyValues: true },
  })
  const { errors } = form.formState
  const pending = create.isPending || update.isPending
  const error = create.error ?? update.error

  const onSubmit = form.handleSubmit((values) => {
    const body: AnnouncementWrite = {
      ...values,
      startsAt: toServer(values.startsAt, announcement?.startsAt),
      endsAt: values.endsAt ? toServer(values.endsAt, announcement?.endsAt) : null,
    }
    const saved = () => {
      toast.success(announcement ? 'Announcement saved.' : 'Announcement created.')
      onClose()
    }
    const refused = (problem: AppProblem) => applyFieldErrors(form, problem)
    if (announcement) {
      update.mutate(
        { id: announcement.id, body: { ...body, version: announcement.version } },
        { onSuccess: saved, onError: (failure) => refused(problemOf(failure)) },
      )
    } else submit(body, saved, refused)
  })

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>{announcement ? 'Edit announcement' : 'New announcement'}</DialogTitle>
          <DialogDescription>Shown to every company user between the start and the end, until they dismiss it. Plain text only.</DialogDescription>
        </DialogHeader>
        <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid gap-4">
          {error && <FormError>{writeMessage(problemOf(error))}</FormError>}
          <Controller
            control={form.control}
            name="kind"
            render={({ field }) => (
              <FormField label="Type" required error={errors.kind?.message}>
                {(control) => (
                  <Select value={field.value} onValueChange={field.onChange} disabled={pending}>
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {Object.entries(KINDS).map(([key, label]) => (
                        <SelectItem key={key} value={key}>
                          {label}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              </FormField>
            )}
          />
          <FormField label="Title" required error={errors.title?.message}>
            {(control) => <Input {...control} {...form.register('title')} maxLength={120} autoComplete="off" disabled={pending} />}
          </FormField>
          <FormField label="Message" required error={errors.body?.message}>
            {(control) => <Textarea {...control} {...form.register('body')} maxLength={2000} disabled={pending} />}
          </FormField>
          <FormField label="Starts" required error={errors.startsAt?.message}>
            {(control) => <Input {...control} {...form.register('startsAt')} type="datetime-local" disabled={pending} />}
          </FormField>
          <FormField label="Ends (optional)" error={errors.endsAt?.message}>
            {(control) => <Input {...control} {...form.register('endsAt')} type="datetime-local" disabled={pending} />}
          </FormField>
          <DialogFooter>
            <Button type="submit" disabled={pending}>
              {announcement ? 'Save announcement' : 'Create announcement'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
