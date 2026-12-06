// UI-040: the company's default tax. The Company Admin saves it; everyone else reads it.
import { zodResolver } from '@hookform/resolvers/zod'
import { useId, useRef, useState } from 'react'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { problemOf } from '@/features/auth/messages'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Switch } from '@/shared/ui/switch'
import { UnsavedGuard } from '@/shared/unsaved-guard'
import { useRefusedFocus } from '@/shared/use-refused-focus'
import { useSaveTaxDefaultsMutation, type TaxDefaults, type TaxRate } from './api'
import { TaxDefaultDialog } from './TaxDefaultDialog'
import { splitOf, taxSchema, toValues, workedExample, type TaxValues } from './tax-values'

export function TaxDefaultsForm({
  defaults,
  rates,
  readOnly,
  refetch,
}: {
  defaults: TaxDefaults
  rates: TaxRate[]
  readOnly: boolean
  refetch: () => Promise<TaxDefaults | undefined>
}) {
  const includeId = useId()
  const save = useSaveTaxDefaultsMutation()
  const [problem, setProblem] = useState<AppProblem>()
  const form = useForm<TaxValues>({
    resolver: zodResolver(taxSchema),
    mode: 'onTouched',
    defaultValues: toValues(defaults),
    // A newer record updates the fields that were not touched, so a save never sends back an old value.
    values: toValues(defaults),
    resetOptions: { keepDirtyValues: true },
  })
  const { errors, isDirty } = form.formState
  const pending = form.formState.isSubmitting || save.isPending
  const disabled = pending || readOnly
  const setRefused = useRefusedFocus(form.setFocus, pending)
  const [rate, pricesIncludeTax] = useWatch({ control: form.control, name: ['rate', 'pricesIncludeTax'] })
  const chosen = rates.find((entry) => String(entry.ratePercent) === rate)
  const split = chosen && splitOf(chosen)

  /** A changed default rate waiting for its confirmation, with the record it was compared with. */
  const [asking, setAsking] = useState<{ values: TaxValues; entry: TaxRate; from: TaxDefaults }>()
  /** Products that followed the last saved rate change. */
  const [followed, setFollowed] = useState<number>()
  const saveButton = useRef<HTMLButtonElement>(null)

  const onSubmit = form.handleSubmit(async (values) => {
    setProblem(undefined)
    setRefused(undefined)
    setFollowed(undefined)
    const entry = rates.find((item) => String(item.ratePercent) === values.rate)
    if (!entry) {
      form.setError('rate', { message: 'Choose a rate of the tax system.' })
      setRefused('rate')
      return
    }
    if (defaults.configured && entry.ratePercent !== defaults.igstRate) setAsking({ values, entry, from: defaults })
    else await commit(values, entry, defaults.version)
  })

  async function commit(values: TaxValues, entry: TaxRate, version: number, rateChange = false) {
    try {
      const next = await save.mutateAsync({ ...splitOf(entry), pricesIncludeTax: values.pricesIncludeTax, version })
      form.reset(toValues(next), { keepDirtyValues: false })
      if (rateChange) setFollowed(next.productsUpdated)
      toast.success('Tax defaults saved.')
    } catch (error) {
      const failure = problemOf(error)
      if (failure.code === 'rate-not-in-tax-master') {
        form.setError('rate', { type: 'server', message: 'This rate is not part of the tax system. Choose another one.' })
        setRefused('rate')
      } else {
        setProblem(failure)
        applyFieldErrors(form, failure)
      }
    }
  }

  const reload = async () => {
    const latest = await refetch()
    if (!latest) return
    form.reset(toValues(latest), { keepDirtyValues: false })
    setProblem(undefined)
  }

  const part = (label: string, value: number | undefined) => (
    <FormField label={label} hint="From the default rate.">
      {(control) => <Input {...control} readOnly value={value ?? ''} />}
    </FormField>
  )

  return (
    <form noValidate aria-label="Default tax" onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid max-w-3xl gap-4">
      {problem && <SaveProblem problem={problem} onReload={() => void reload()} />}
      {!defaults.configured && (
        <FormNotice>
          <span className="font-medium">Tax defaults not set.</span> {readOnly ? 'The Company Admin has not saved them yet.' : 'Choose a default rate and save.'}
        </FormNotice>
      )}
      {followed !== undefined && (
        <FormNotice>
          Default rate changed. Products that followed it: <span className="font-medium">{followed}</span>.
        </FormNotice>
      )}
      {readOnly && <FormNotice>Only the Company Admin can change the default tax.</FormNotice>}
      <Controller
        control={form.control}
        name="rate"
        render={({ field }) => (
          <FormField label="Default rate" required={!readOnly} error={errors.rate?.message}>
            {(control) => (
              <Select value={field.value} onValueChange={field.onChange} disabled={disabled}>
                <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full sm:w-64">
                  <SelectValue placeholder="Choose a rate" />
                </SelectTrigger>
                <SelectContent>
                  {rates.map((entry) => (
                    <SelectItem key={entry.id} value={String(entry.ratePercent)}>
                      {entry.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            )}
          </FormField>
        )}
      />
      <div className="grid items-start gap-4 sm:grid-cols-3">
        {part('CGST (%)', split?.cgstRate)}
        {part('SGST (%)', split?.sgstRate)}
        {part('IGST (%)', split?.igstRate)}
      </div>
      <Controller
        control={form.control}
        name="pricesIncludeTax"
        render={({ field }) => (
          <div className="flex items-center gap-3">
            <Switch id={includeId} ref={field.ref} checked={field.value} onCheckedChange={field.onChange} onBlur={field.onBlur} disabled={disabled} />
            <Label htmlFor={includeId}>Prices include tax</Label>
          </div>
        )}
      />
      {chosen && (
        <p className="rounded-md border bg-muted px-3 py-2 text-sm">
          <span className="font-medium">Example of a sale within your state: </span>
          <span>{workedExample(chosen.ratePercent, pricesIncludeTax)}</span>
        </p>
      )}
      {!readOnly && (
        <Button ref={saveButton} type="submit" size="lg" disabled={pending} className="justify-self-start">
          {pending ? 'Saving…' : 'Save tax defaults'}
        </Button>
      )}
      {asking && (
        <TaxDefaultDialog
          from={asking.from}
          to={splitOf(asking.entry)}
          pending={save.isPending}
          onCancel={() => setAsking(undefined)}
          onConfirm={() => void commit(asking.values, asking.entry, asking.from.version, true).then(() => setAsking(undefined))}
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            if (form.getFieldState('rate').error) form.setFocus('rate')
            else saveButton.current?.focus()
          }}
        />
      )}
      <UnsavedGuard when={isDirty && !readOnly} />
    </form>
  )
}
