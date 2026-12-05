// UI-029: the two sections that are not text fields: file storage and the tax templates.
import { zodResolver } from '@hookform/resolvers/zod'
import { useFieldArray, useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import type { PlatformSettings } from '@/features/billing/api'
import { Button } from '@/shared/ui/button'
import { FormError, FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useSaveSettingsMutation } from './api'

export function StorageForm({ settings }: { settings: PlatformSettings }) {
  const save = useSaveSettingsMutation()
  const saved = settings.storageProvider !== undefined
  return (
    <div className="grid max-w-3xl justify-items-start gap-4">
      {save.isError && <FormError>{writeMessage(problemOf(save.error))}</FormError>}
      <p>
        <span className="font-medium">File storage:</span> local disk of the server. It is the only choice for now.
      </p>
      {saved ? (
        <FormNotice>Saved.</FormNotice>
      ) : (
        <Button
          type="button"
          size="lg"
          disabled={save.isPending}
          onClick={() =>
            save.mutate({ version: settings.version, storageProvider: 'local' }, { onSuccess: () => toast.success('File storage settings saved.') })
          }
        >
          Save File storage settings
        </Button>
      )}
    </div>
  )
}

const RATE = /^\d{1,3}(\.\d{1,2})?$/
const schema = z.object({
  templates: z
    .array(
      z.object({
        name: z.string().trim().min(1, 'Enter a name.').max(50, 'Use at most 50 characters.'),
        // Kept as text, so an empty field is not read as 0.
        rate: z
          .string()
          .trim()
          .refine((value) => RATE.test(value) && Number(value) <= 100, 'Enter a rate from 0 to 100.'),
      }),
    )
    .max(20),
})
type Values = z.infer<typeof schema>

const toValues = ({ taxTemplates }: PlatformSettings): Values => ({
  templates: (taxTemplates ?? []).map(({ name, rate }) => ({ name, rate: String(rate) })),
})

export function TaxTemplatesForm({ settings }: { settings: PlatformSettings }) {
  const save = useSaveSettingsMutation()
  const form = useForm<Values>({ resolver: zodResolver(schema), mode: 'onTouched', values: toValues(settings), resetOptions: { keepDirtyValues: true } })
  const rows = useFieldArray({ control: form.control, name: 'templates' })
  const { errors, isDirty } = form.formState
  const pending = save.isPending

  const onSubmit = form.handleSubmit(({ templates }) =>
    save.mutate(
      { version: settings.version, taxTemplates: templates.map(({ name, rate }) => ({ name, rate: Number(rate) })) },
      {
        onSuccess: (saved) => {
          form.reset(toValues(saved), { keepDirtyValues: false })
          toast.success('Tax templates saved.')
        },
        onError: (error) => {
          // Server paths: `taxTemplates[0].name`.
          for (const [path, messages] of Object.entries(problemOf(error).fieldErrors)) {
            const match = /^taxTemplates\[(\d+)\]\.(name|rate)$/.exec(path)
            if (match) form.setError(`templates.${Number(match[1])}.${match[2] as 'name' | 'rate'}`, { type: 'server', message: messages.join(' ') })
          }
        },
      },
    ),
  )

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid max-w-3xl gap-4">
      {save.isError && <FormError>{writeMessage(problemOf(save.error))}</FormError>}
      {rows.fields.length === 0 && <p className="text-muted-foreground">No tax templates.</p>}
      {rows.fields.map((row, index) => (
        <fieldset key={row.id} className="flex flex-wrap items-start gap-3">
          <legend className="sr-only">Tax template {index + 1}</legend>
          <FormField className="min-w-40 flex-1" label="Name" required error={errors.templates?.[index]?.name?.message}>
            {(control) => <Input {...control} {...form.register(`templates.${index}.name`)} maxLength={50} autoComplete="off" disabled={pending} />}
          </FormField>
          <FormField className="w-28" label="Rate (%)" required error={errors.templates?.[index]?.rate?.message}>
            {(control) => <Input {...control} {...form.register(`templates.${index}.rate`)} inputMode="decimal" autoComplete="off" disabled={pending} />}
          </FormField>
          <Button type="button" variant="outline" className="mt-6" aria-label={`Remove tax template ${index + 1}`} disabled={pending} onClick={() => rows.remove(index)}>
            Remove
          </Button>
        </fieldset>
      ))}
      <div className="flex flex-wrap gap-3">
        <Button type="button" variant="outline" size="lg" disabled={pending || rows.fields.length >= 20} onClick={() => rows.append({ name: '', rate: '' })}>
          Add tax template
        </Button>
        <Button type="submit" size="lg" disabled={pending || !isDirty}>
          {pending ? 'Saving…' : 'Save tax templates'}
        </Button>
      </div>
    </form>
  )
}
