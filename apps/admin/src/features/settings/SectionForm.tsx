// UI-029: one settings section. A save sends the version plus only what changed; secrets are write-only (REQ-016).
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useId, useState } from 'react'
import { useForm, useWatch } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import type { PlatformSettings } from '@/features/billing/api'
import { Button } from '@/shared/ui/button'
import { FormError, FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { PasswordInput } from '@/shared/ui/password-input'
import { useSaveSettingsMutation, type SecretName, type SettingsUpdate } from './api'
import type { Section } from './sections'

interface Values {
  fields: Record<string, string>
  secrets: Record<string, string>
}

/** `saved` holds the field values as the server has them. */
function schemaOf(section: Section, saved: Record<string, string>) {
  return z.object({ fields: z.record(z.string(), z.string()), secrets: z.record(z.string(), z.string()) }).superRefine(({ fields, secrets }, context) => {
    // Unchanged fields are not sent, so secrets can be saved alone, also for a section that is still empty.
    if (section.fields.some(({ name }) => fields[name] !== saved[name])) {
      for (const field of section.fields) {
        const message = field.check?.(fields[field.name])
        if (message) context.addIssue({ code: 'custom', path: ['fields', field.name], message })
      }
    }
    for (const [name] of section.secrets) {
      const length = secrets[name]?.length ?? 0
      if (length > 0 && (length < 4 || length > 500)) context.addIssue({ code: 'custom', path: ['secrets', name], message: 'Use 4 to 500 characters.' })
    }
  })
}

export function SectionForm({ section, settings }: { section: Section; settings: PlatformSettings }) {
  const save = useSaveSettingsMutation()
  const baseId = useId()
  const [replacing, setReplacing] = useState<SecretName[]>([])
  const [nothing, setNothing] = useState(false)
  const toValues = (source: PlatformSettings): Values => ({
    fields: section.read(source),
    secrets: Object.fromEntries(section.secrets.map(([name]) => [name, ''])),
  })
  const form = useForm<Values>({ resolver: zodResolver(schemaOf(section, section.read(settings))), mode: 'onTouched', values: toValues(settings), resetOptions: { keepDirtyValues: true } })
  const { errors, dirtyFields } = form.formState
  const pending = save.isPending
  // The same condition as the schema: the checks apply once a field is changed. A section that holds saved values, or one
  // without secrets (nothing else to save), always needs its fields; an empty one with secrets only once a field is typed.
  const saved = section.read(settings)
  const typed = useWatch({ control: form.control, name: 'fields' })
  const fieldsApply = section.secrets.length === 0 || section.fields.some(({ name }) => saved[name] !== '' || (typed?.[name] ?? '') !== saved[name])
  const { clearErrors } = form
  useEffect(() => {
    if (!fieldsApply) clearErrors('fields')
  }, [fieldsApply, clearErrors])

  const onSubmit = form.handleSubmit((values) => {
    const changed = Object.values(dirtyFields.fields ?? {}).some(Boolean)
    const secrets = section.secrets.filter(([name]) => values.secrets[name]).map(([name]) => ({ name, value: values.secrets[name] }))
    const body: SettingsUpdate = {
      version: settings.version,
      ...(changed ? section.write?.(values.fields) : undefined),
      ...(secrets.length > 0 && { secrets }),
    }
    const empty = Object.keys(body).length === 1
    setNothing(empty)
    if (empty) return
    save.mutate(body, {
      onSuccess: (saved) => {
        // Drops the typed secret values from the form and from the finished request.
        // `keepDirtyValues` off: otherwise the typed secrets would survive the reset.
        form.reset(toValues(saved), { keepDirtyValues: false })
        setReplacing([])
        save.reset()
        toast.success(`${section.title} settings saved.`)
      },
      onError: (error) => {
        // Server paths: `email.host`, `retentionDays`, and `secrets[0].value` by position in the request.
        for (const [path, messages] of Object.entries(problemOf(error).fieldErrors)) {
          const position = /^secrets\[(\d+)\]/.exec(path)
          const secret = position ? secrets[Number(position[1])]?.name : undefined
          const field = section.fields.find((f) => path === `${section.key}.${f.name}` || path === f.name)
          const target = secret ? (`secrets.${secret}` as const) : field ? (`fields.${field.name}` as const) : undefined
          if (target) form.setError(target, { type: 'server', message: messages.join(' ') })
        }
      },
    })
  })

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid max-w-3xl gap-4">
      {save.isError && <FormError>{writeMessage(problemOf(save.error))}</FormError>}
      {nothing && <FormNotice>Nothing has changed.</FormNotice>}
      {section.fields.length > 0 && (
        <div className="grid gap-4 lg:grid-cols-2">
          {section.fields.map((field) => (
            <FormField key={field.name} label={field.label} required={fieldsApply && Boolean(field.check)} hint={field.hint} error={errors.fields?.[field.name]?.message}>
              {(control) => (
                <Input
                  {...control}
                  {...form.register(`fields.${field.name}`)}
                  maxLength={field.maxLength}
                  inputMode={field.numeric ? 'numeric' : undefined}
                  autoComplete="off"
                  disabled={pending}
                />
              )}
            </FormField>
          ))}
        </div>
      )}
      {section.secrets.map(([name, label]) => {
        const state = settings.secrets.find((s) => s.name === name)
        const replaceId = `${baseId}-${name}`
        if (state?.configured && !replacing.includes(name)) {
          return (
            <div key={name} className="flex flex-wrap items-center justify-between gap-3 rounded-md border p-3">
              <div>
                <p className="font-medium">{label}</p>
                <p className="text-sm text-muted-foreground">{state.last4 ? `Saved, ends in ${state.last4}` : 'Saved'}</p>
              </div>
              <Button
                id={replaceId}
                type="button"
                variant="outline"
                aria-label={`Replace ${label}`}
                onClick={() => {
                  setReplacing((names) => [...names, name])
                  // After the field has appeared.
                  requestAnimationFrame(() => form.setFocus(`secrets.${name}`))
                }}
              >
                Replace
              </Button>
            </div>
          )
        }
        return (
          <div key={name} className="flex flex-wrap items-start gap-3">
            <FormField
              className="min-w-0 flex-1"
              label={label}
              hint={state?.configured ? 'Replaces the saved value.' : 'Not saved yet. It cannot be read back after saving.'}
              error={errors.secrets?.[name]?.message}
            >
              {(control) => <PasswordInput {...control} {...form.register(`secrets.${name}`)} maxLength={500} autoComplete="new-password" disabled={pending} />}
            </FormField>
            {state?.configured && (
              <Button
                type="button"
                variant="ghost"
                className="mt-6"
                aria-label={`Keep saved value of ${label}`}
                onClick={() => {
                  form.resetField(`secrets.${name}`)
                  setReplacing((names) => names.filter((n) => n !== name))
                  requestAnimationFrame(() => document.getElementById(replaceId)?.focus())
                }}
              >
                Keep saved value
              </Button>
            )}
          </div>
        )
      })}
      <Button type="submit" size="lg" disabled={pending} className="justify-self-start">
        {pending ? 'Saving…' : `Save ${section.title} settings`}
      </Button>
    </form>
  )
}
