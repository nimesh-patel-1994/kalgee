// UI-024: the supplier details printed on every subscription invoice. Nothing is pre-filled until saved (OQ-14).
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { applyFieldErrors } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useSaveBillingSettingsMutation, useSettingsQuery, type PlatformSettings } from './api'
import { billingSettingsSchema, type BillingSettingsValues } from './schemas'

const FIELDS: { name: keyof BillingSettingsValues; label: string; hint?: string; maxLength: number }[] = [
  { name: 'legalName', label: 'Legal name', maxLength: 200 },
  { name: 'gstin', label: 'GSTIN', maxLength: 15 },
  { name: 'address', label: 'Address', maxLength: 500 },
  { name: 'sac', label: 'SAC code', maxLength: 8 },
  { name: 'taxRate', label: 'GST rate (%)', maxLength: 6 },
  { name: 'invoicePrefix', label: 'Invoice number prefix', hint: '1 to 5 letters or digits.', maxLength: 5 },
]

function toValues({ billing }: PlatformSettings): BillingSettingsValues {
  return {
    legalName: billing?.legalName ?? '',
    gstin: billing?.gstin ?? '',
    address: billing?.address ?? '',
    sac: billing?.sac ?? '',
    taxRate: billing ? String(billing.taxRate) : '',
    invoicePrefix: billing?.invoicePrefix ?? '',
  }
}

function SettingsFields({ settings }: { settings: PlatformSettings }) {
  const save = useSaveBillingSettingsMutation()
  const form = useForm<BillingSettingsValues>({
    resolver: zodResolver(billingSettingsSchema),
    mode: 'onTouched',
    values: toValues(settings),
    resetOptions: { keepDirtyValues: true },
  })
  const { errors } = form.formState
  const pending = save.isPending

  const onSubmit = form.handleSubmit((values) =>
    save.mutate(
      { billing: { ...values, taxRate: Number(values.taxRate) }, version: settings.version },
      {
        onSuccess: (saved) => {
          form.reset(toValues(saved))
          toast.success('Billing settings saved.')
        },
        onError: (error) => {
          const failure = problemOf(error)
          // The server names nested fields `billing.gstin`.
          const fieldErrors = Object.fromEntries(Object.entries(failure.fieldErrors).map(([path, text]) => [path.replace(/^billing\./, ''), text]))
          applyFieldErrors(form, { ...failure, fieldErrors })
        },
      },
    ),
  )

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid max-w-3xl gap-4">
      {save.isError && <FormError>{writeMessage(problemOf(save.error))}</FormError>}
      <div className="grid gap-4 lg:grid-cols-2">
        {FIELDS.map(({ name, label, hint, maxLength }) => (
          <FormField key={name} label={label} required hint={hint} error={errors[name]?.message}>
            {(control) => (
              <Input
                {...control}
                {...form.register(name)}
                maxLength={maxLength}
                inputMode={name === 'taxRate' ? 'decimal' : undefined}
                autoComplete="off"
                disabled={pending}
              />
            )}
          </FormField>
        ))}
      </div>
      <Button type="submit" size="lg" disabled={pending} className="justify-self-start">
        {pending ? 'Saving…' : 'Save billing settings'}
      </Button>
    </form>
  )
}

export function BillingSettingsForm() {
  const settings = useSettingsQuery()
  if (!settings.data) {
    if (!settings.isError) return <LoadingRows label="Loading billing settings" />
    return (
      <ErrorWithRetry message={`The billing settings could not be loaded. ${writeMessage(problemOf(settings.error))}`} onRetry={() => void settings.refetch()} />
    )
  }
  return <SettingsFields settings={settings.data} />
}
