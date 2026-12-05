// UI-034 / SEC-UI-008: the fields and write-only keys of one feature.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { Controller, useFieldArray, useForm, type Path } from 'react-hook-form'
import { toast } from 'sonner'
import type { AppProblem } from '@/api/problem'
import { problemOf } from '@/features/auth/messages'
import { SaveProblem } from '@/shared/save-problem'
import { SecretField } from '@/shared/secret-field'
import { Button } from '@/shared/ui/button'
import { Checkbox } from '@/shared/ui/checkbox'
import { FormError, FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from '@/shared/ui/sheet'
import { useSaveFeatureMutation, type Feature, type FeatureSecretName } from './api'
import { FEATURE_FIELDS, featureSchema, featureSettings, featureValues, hasCaEmails, MAX_CA_EMAILS, reasonText, SECRET_LABELS, secretRule, type FeatureValues } from './features'

/** The server's field paths (`settings.port`, `secrets[0].value`) on the fields of the form. */
function targetOf(path: string, sent: { name: FeatureSecretName }[]): Path<FeatureValues> | undefined {
  const secret = /^secrets\[(\d+)\]/.exec(path)
  if (secret) {
    const name = sent[Number(secret[1])]?.name
    return name && `secrets.${name}`
  }
  const name = path.replace(/^settings\./, '').replace(/\[(\d+)\]/g, '.$1')
  return /^(provider|senderId|host|port|fromAddress|username|domain|caName|firmName|caMobile|caEmails(\.\d+\.address)?)$/.test(name)
    ? (name as Path<FeatureValues>)
    : undefined
}

export function FeatureSheet({
  feature,
  secretStoreConfigured,
  reload,
  onClose,
  onCloseAutoFocus,
}: {
  feature: Feature
  secretStoreConfigured: boolean
  reload: () => Promise<Feature | undefined>
  onClose: () => void
  onCloseAutoFocus: (event: Event) => void
}) {
  const save = useSaveFeatureMutation()
  const [problem, setProblem] = useState<AppProblem>()
  const [replacing, setReplacing] = useState<FeatureSecretName[]>([])
  const form = useForm<FeatureValues>({ resolver: zodResolver(featureSchema), mode: 'onTouched', defaultValues: featureValues(feature) })
  const rows = useFieldArray({ control: form.control, name: 'caEmails' })
  const { errors, isSubmitting: pending } = form.formState
  const fields = FEATURE_FIELDS[feature.code] ?? []
  const emailsError = errors.caEmails?.message ?? errors.caEmails?.root?.message

  const onSubmit = form.handleSubmit(async (values) => {
    setProblem(undefined)
    const secrets = feature.secrets.filter(({ name }) => values.secrets[name]).map(({ name }) => ({ name, value: values.secrets[name] }))
    const settings = featureSettings(feature.code, values)
    try {
      const saved = await save.mutateAsync({
        code: feature.code,
        body: { enabled: feature.enabled, version: feature.version, ...(settings && { settings }), ...(secrets.length > 0 && { secrets }) },
      })
      const reason = saved.enabled && saved.inactiveReason ? ` Still inactive: ${reasonText(saved.inactiveReason, saved)}.` : ''
      toast.success(`${saved.name} saved.${reason}`)
      onClose()
    } catch (error) {
      const failure = problemOf(error)
      // The typed keys do not outlive the request.
      form.resetField('secrets')
      setProblem(failure)
      for (const [path, messages] of Object.entries(failure.fieldErrors)) {
        const target = targetOf(path, secrets)
        if (target) form.setError(target, { type: 'server', message: messages.join(' ') })
      }
    } finally {
      save.reset()
    }
  })

  return (
    <Sheet open onOpenChange={(open) => !open && onClose()}>
      <SheetContent className="overflow-y-auto data-[side=right]:w-full" onCloseAutoFocus={onCloseAutoFocus}>
        <SheetHeader>
          <SheetTitle>Configure {feature.name}</SheetTitle>
          <SheetDescription>The feature stays inactive until everything it needs is saved. Saved keys are never shown again.</SheetDescription>
        </SheetHeader>
        <form noValidate onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid gap-4 px-4 pb-4">
          {problem && (
            <SaveProblem
              problem={problem}
              onReload={() =>
                void reload().then((latest) => {
                  if (!latest) return
                  form.reset(featureValues(latest))
                  setReplacing([])
                  setProblem(undefined)
                })
              }
            />
          )}
          {fields.map((field) => (
            <FormField key={field.name} label={field.label} hint={field.optional ? 'Optional.' : 'Needed for the feature to be active.'} error={errors[field.name]?.message}>
              {(control) => (
                <Input
                  {...control}
                  {...form.register(field.name)}
                  maxLength={field.maxLength}
                  inputMode={field.name === 'port' ? 'numeric' : undefined}
                  autoComplete="off"
                  disabled={pending}
                />
              )}
            </FormField>
          ))}
          {hasCaEmails(feature.code) && (
            <fieldset className="grid gap-3">
              <legend className="mb-1 font-medium">CA email addresses</legend>
              <p className="text-muted-foreground">Up to {MAX_CA_EMAILS}. At least one must not be a copy (CC).</p>
              {emailsError && <FormError>{emailsError}</FormError>}
              {rows.fields.map((row, index) => (
                <div key={row.id} className="grid gap-2 rounded-md border p-3">
                  <FormField label={`Email ${index + 1}`} required error={errors.caEmails?.[index]?.address?.message}>
                    {(control) => <Input {...control} {...form.register(`caEmails.${index}.address`)} type="email" maxLength={254} autoComplete="off" disabled={pending} />}
                  </FormField>
                  <div className="flex flex-wrap items-center justify-between gap-3">
                    <Controller
                      control={form.control}
                      name={`caEmails.${index}.cc`}
                      render={({ field }) => (
                        <Label className="flex min-h-6 items-center gap-2">
                          <Checkbox checked={field.value} onCheckedChange={(checked) => field.onChange(checked === true)} disabled={pending} />
                          Copy (CC) only<span className="sr-only">, email {index + 1}</span>
                        </Label>
                      )}
                    />
                    <Button type="button" variant="outline" aria-label={`Remove email ${index + 1}`} disabled={pending} onClick={() => rows.remove(index)}>
                      Remove
                    </Button>
                  </div>
                </div>
              ))}
              <Button type="button" variant="outline" className="justify-self-start" disabled={pending || rows.fields.length >= MAX_CA_EMAILS} onClick={() => rows.append({ address: '', cc: false })}>
                Add email
              </Button>
            </fieldset>
          )}
          {feature.secrets.length > 0 && !secretStoreConfigured && <FormNotice>Keys cannot be saved yet: the platform's secret store is not set up.</FormNotice>}
          {feature.secrets.map((state) => (
            <SecretField
              key={state.name}
              label={SECRET_LABELS[state.name]}
              rule={secretRule(state.name)}
              saved={state}
              replacing={replacing.includes(state.name)}
              onReplace={() => {
                setReplacing((names) => [...names, state.name])
                requestAnimationFrame(() => form.setFocus(`secrets.${state.name}`))
              }}
              onKeep={() => {
                form.resetField(`secrets.${state.name}`)
                setReplacing((names) => names.filter((name) => name !== state.name))
              }}
              disabled={pending || !secretStoreConfigured}
              error={errors.secrets?.[state.name]?.message}
              field={form.register(`secrets.${state.name}`)}
              maxLength={500}
            />
          ))}
          <Button type="submit" size="lg" disabled={pending} className="justify-self-start">
            {pending ? 'Saving…' : 'Save'}
          </Button>
        </form>
      </SheetContent>
    </Sheet>
  )
}
