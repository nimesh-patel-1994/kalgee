// UI-074: the customer form, on its own page and as the quick add of the invoice form. A valid GSTIN fills and locks the state.
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useId, useRef, useState } from 'react'
import { Controller, useForm, useWatch, type Path } from 'react-hook-form'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { useGstStatesQuery } from '@/features/platform-companies/api'
import { ChoiceField } from '@/shared/choice-field'
import { gstinError } from '@/shared/lib/gstin'
import { SaveProblem } from '@/shared/save-problem'
import { ErrorWithRetry } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Checkbox } from '@/shared/ui/checkbox'
import { FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Switch } from '@/shared/ui/switch'
import { UnsavedGuard } from '@/shared/unsaved-guard'
import { useRefusedFocus } from '@/shared/use-refused-focus'
import { useCreateCustomerMutation, useUpdateCustomerMutation, type Customer, type CustomerWrite } from './api'
import { CUSTOMER_TYPES, customerSchema, toCustomerBody, toCustomerValues, type CustomerValues } from './customer-values'

export function CustomerForm({
  customer,
  readOnly = false,
  guard = false,
  refetch,
  onSaved,
  onCancel,
}: {
  /** Left out for a new one. */
  customer?: Customer
  readOnly?: boolean
  /** Asks before unsaved changes are lost (on the page, not in the quick add). */
  guard?: boolean
  refetch?: () => Promise<Customer | undefined>
  onSaved: (customer: Customer) => void
  onCancel: () => void
}) {
  const activeId = useId()
  const shipId = useId()
  const states = useGstStatesQuery()
  const create = useCreateCustomerMutation()
  const update = useUpdateCustomerMutation()
  const submit = useCreateSubmit<CustomerWrite, Customer>(create.mutate)
  /** The record the form was built from; the version is taken from it. */
  const [stored, setStored] = useState(customer)
  const [saved, setSaved] = useState<Customer>()
  const left = useRef(false)
  const form = useForm<CustomerValues>({ resolver: zodResolver(customerSchema), mode: 'onTouched', defaultValues: toCustomerValues(customer) })
  const { errors, isDirty } = form.formState
  const gstin = useWatch({ control: form.control, name: 'gstin' })
  const shipDifferent = useWatch({ control: form.control, name: 'shipDifferent' })
  const fromGstin = gstinError(gstin) === null
  const pending = create.isPending || update.isPending
  const disabled = pending || Boolean(saved) || readOnly
  const setRefused = useRefusedFocus(form.setFocus, pending)
  const error = create.error ?? update.error
  const failure = error ? problemOf(error) : undefined

  // Leaves once the guard knows that nothing is unsaved any more (its effect runs before this one).
  useEffect(() => {
    if (!saved || left.current) return
    left.current = true
    onSaved(saved)
  }, [saved, onSaved])

  const onSubmit = form.handleSubmit((values) => {
    setRefused(undefined)
    const body = toCustomerBody(values)
    const refused = (problem: AppProblem) => {
      applyFieldErrors(form, problem)
      setRefused(Object.keys(problem.fieldErrors)[0] as Path<CustomerValues> | undefined)
    }
    if (stored) {
      update.mutate({ customerId: stored.id, body: { ...body, active: values.active, version: stored.version } }, { onSuccess: setSaved, onError: (cause) => refused(problemOf(cause)) })
    } else submit(body, setSaved, refused)
  })

  const reload = async () => {
    const latest = await refetch?.()
    if (!latest) return
    setStored(latest)
    form.reset(toCustomerValues(latest))
    update.reset()
  }

  const text = (name: Path<CustomerValues>) => ({ ...form.register(name), disabled, autoComplete: 'off' })
  const required = !readOnly
  const stateOptions = [...(states.data ?? [])].map(([code, name]): [string, string] => [code, `${name} (${code})`])

  const address = (prefix: 'billingAddress' | 'shippingAddress', title: string) => (
    <fieldset className="grid min-w-0 items-start gap-4 rounded-lg border p-4 sm:grid-cols-2">
      <legend className="px-1 font-medium">{title}</legend>
      {(
        [
          ['line1', 'Address line 1', 120],
          ['line2', 'Address line 2', 120],
          ['city', 'City', 60],
          ['pincode', 'Pincode', 6],
        ] as const
      ).map(([name, label, max]) => (
        <FormField key={name} label={label} error={errors[prefix]?.[name]?.message}>
          {(control) => <Input {...control} {...text(`${prefix}.${name}`)} maxLength={max} />}
        </FormField>
      ))}
      {prefix === 'shippingAddress' && (
        <ChoiceField form={form} name="shippingStateCode" label="Shipping state" required={required} options={stateOptions} placeholder="Choose a state" error={errors.shippingStateCode?.message} disabled={disabled} />
      )}
    </fieldset>
  )

  return (
    <form noValidate aria-label="Customer" onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid max-w-3xl grid-cols-1 gap-4">
      {readOnly && <FormNotice>You can see this customer but not change it.</FormNotice>}
      {failure && <SaveProblem problem={failure} onReload={() => void reload()} />}
      {states.isError && !states.data && (
        <ErrorWithRetry message={`The states could not be loaded. ${writeMessage(problemOf(states.error))}`} onRetry={() => void states.refetch()} />
      )}
      <div className="grid items-start gap-4 sm:grid-cols-2">
        <FormField label="Name" required={required} error={errors.name?.message} className="sm:col-span-2">
          {(control) => <Input {...control} {...text('name')} maxLength={120} />}
        </FormField>
        <FormField label="Mobile" error={errors.mobile?.message}>
          {(control) => <Input {...control} {...text('mobile')} inputMode="tel" maxLength={13} />}
        </FormField>
        <FormField label="Email" error={errors.email?.message}>
          {(control) => <Input {...control} {...text('email')} type="email" maxLength={254} />}
        </FormField>
        <FormField label="GSTIN" hint="Leave empty for an unregistered customer." error={errors.gstin?.message}>
          {(control) => {
            const field = form.register('gstin')
            return (
              <Input
                {...control}
                {...field}
                disabled={disabled}
                maxLength={15}
                autoCapitalize="characters"
                autoComplete="off"
                onChange={(event) => {
                  const value = event.target.value.toUpperCase()
                  event.target.value = value
                  void field.onChange(event)
                  if (gstinError(value) === null) form.setValue('stateCode', value.slice(0, 2), { shouldDirty: true, shouldValidate: true })
                }}
              />
            )
          }}
        </FormField>
        <ChoiceField
          form={form}
          name="stateCode"
          label="State"
          required={required}
          options={stateOptions}
          placeholder="Choose a state"
          hint={fromGstin ? 'Taken from the GSTIN.' : undefined}
          error={errors.stateCode?.message}
          disabled={disabled || fromGstin}
        />
        <ChoiceField form={form} name="customerType" label="Customer type" options={CUSTOMER_TYPES} disabled={disabled} />
        <FormField label="Payment terms (days)" error={errors.paymentTermsDays?.message}>
          {(control) => <Input {...control} {...text('paymentTermsDays')} inputMode="numeric" maxLength={3} />}
        </FormField>
      </div>
      {address('billingAddress', 'Billing address')}
      <Controller
        control={form.control}
        name="shipDifferent"
        render={({ field }) => (
          <div className="flex items-center gap-2">
            <Checkbox id={shipId} checked={field.value} onCheckedChange={(value) => field.onChange(value === true)} disabled={disabled} />
            <Label htmlFor={shipId}>Ship to a different address</Label>
          </div>
        )}
      />
      {shipDifferent && address('shippingAddress', 'Shipping address')}
      {stored && (
        <Controller
          control={form.control}
          name="active"
          render={({ field }) => (
            <div className="flex items-center gap-2">
              <Switch id={activeId} checked={field.value} onCheckedChange={field.onChange} disabled={disabled} />
              <Label htmlFor={activeId}>Active</Label>
            </div>
          )}
        />
      )}
      <p className="text-sm text-muted-foreground">More customer details arrive with the customer master.</p>
      <div className="flex flex-wrap gap-2">
        {!readOnly && (
          <Button type="submit" size="lg" disabled={disabled}>
            {pending ? 'Saving…' : 'Save customer'}
          </Button>
        )}
        <Button type="button" variant="outline" size="lg" disabled={pending} onClick={onCancel}>
          {readOnly ? 'Back' : 'Cancel'}
        </Button>
      </div>
      {guard && <UnsavedGuard when={isDirty && !saved} />}
    </form>
  )
}
