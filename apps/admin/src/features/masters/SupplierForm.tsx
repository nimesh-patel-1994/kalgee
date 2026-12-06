// UI-039: the supplier form. A valid GSTIN fills and locks the state; the server derives it again.
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useId, useState } from 'react'
import { Controller, useForm, useWatch, type Path } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { useGstStatesQuery } from '@/features/platform-companies/api'
import { gstinError } from '@/shared/lib/gstin'
import { SaveProblem } from '@/shared/save-problem'
import { ErrorWithRetry } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Switch } from '@/shared/ui/switch'
import { UnsavedGuard } from '@/shared/unsaved-guard'
import { useRefusedFocus } from '@/shared/use-refused-focus'
import { useCreateSupplierMutation, useUpdateSupplierMutation, type Supplier, type SupplierWrite } from './api'
import { supplierSchema, type SupplierValues } from './schemas'

const LIST = '/masters/suppliers'

const TAKEN: Record<string, ['name' | 'gstin', string]> = {
  'supplier-name-taken': ['name', 'Another supplier already has this name.'],
  'supplier-gstin-taken': ['gstin', 'Another supplier already has this GSTIN.'],
}

const toValues = (supplier: Supplier | undefined): SupplierValues => ({
  name: supplier?.name ?? '',
  gstin: supplier?.gstin ?? '',
  stateCode: supplier?.stateCode ?? '',
  contactPerson: supplier?.contactPerson ?? '',
  phone: supplier?.phone ?? '',
  email: supplier?.email ?? '',
  address: {
    line1: supplier?.address?.line1 ?? '',
    line2: supplier?.address?.line2 ?? '',
    city: supplier?.address?.city ?? '',
    pincode: supplier?.address?.pincode ?? '',
  },
  paymentTermsDays: String(supplier?.paymentTermsDays ?? 0),
  active: supplier?.active ?? true,
})

const toBody = ({ address, ...values }: SupplierValues): SupplierWrite => ({
  name: values.name,
  gstin: values.gstin || null,
  stateCode: values.stateCode,
  contactPerson: values.contactPerson || null,
  phone: values.phone || null,
  email: values.email || null,
  address: { line1: address.line1 || null, line2: address.line2 || null, city: address.city || null, pincode: address.pincode || null },
  paymentTermsDays: Number(values.paymentTermsDays),
  active: values.active,
})

export function SupplierForm({
  supplier,
  readOnly = false,
  refetch,
}: {
  /** Left out for a new one. */
  supplier?: Supplier
  readOnly?: boolean
  /** The latest record, for a reload after a version conflict. */
  refetch?: () => Promise<Supplier | undefined>
}) {
  const navigate = useNavigate()
  const activeId = useId()
  const states = useGstStatesQuery()
  const create = useCreateSupplierMutation()
  const update = useUpdateSupplierMutation()
  const submit = useCreateSubmit(create.mutate)
  /** The record the form was built from; the version is taken from it. */
  const [stored, setStored] = useState(supplier)
  const [saved, setSaved] = useState(false)
  const form = useForm<SupplierValues>({ resolver: zodResolver(supplierSchema), mode: 'onTouched', defaultValues: toValues(supplier) })
  const { errors, isDirty } = form.formState
  const gstin = useWatch({ control: form.control, name: 'gstin' })
  const fromGstin = gstinError(gstin) === null
  const pending = create.isPending || update.isPending
  const disabled = pending || saved || readOnly
  const setRefused = useRefusedFocus(form.setFocus, pending)
  const error = create.error ?? update.error
  const failure = error ? problemOf(error) : undefined

  // Leaves once the guard knows that nothing is unsaved any more (its effect runs before this one).
  useEffect(() => {
    if (saved) void navigate(LIST)
  }, [saved, navigate])

  const onSubmit = form.handleSubmit((values) => {
    setRefused(undefined)
    const body = toBody(values)
    const done = () => {
      toast.success(stored ? 'Supplier saved.' : 'Supplier added.')
      setSaved(true)
    }
    const refused = (problem: AppProblem) => {
      const taken = TAKEN[problem.code]
      if (taken) form.setError(taken[0], { type: 'server', message: taken[1] })
      else applyFieldErrors(form, problem)
      setRefused(taken?.[0] ?? (Object.keys(problem.fieldErrors)[0] as Path<SupplierValues> | undefined))
    }
    if (stored) update.mutate({ supplierId: stored.id, body: { ...body, version: stored.version } }, { onSuccess: done, onError: (cause) => refused(problemOf(cause)) })
    else submit(body, done, refused)
  })

  const reload = async () => {
    const latest = await refetch?.()
    if (!latest) return
    setStored(latest)
    form.reset(toValues(latest))
    update.reset()
  }

  const text = (name: Path<SupplierValues>) => ({ ...form.register(name), disabled })
  const required = !readOnly

  return (
    <form noValidate aria-label="Supplier" onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid max-w-3xl gap-4">
      {readOnly && <FormNotice>You can see this supplier but not change it.</FormNotice>}
      {failure && !TAKEN[failure.code] && <SaveProblem problem={failure} onReload={() => void reload()} />}
      {states.isError && !states.data && (
        <ErrorWithRetry message={`The states could not be loaded. ${writeMessage(problemOf(states.error))}`} onRetry={() => void states.refetch()} />
      )}
      <div className="grid items-start gap-4 lg:grid-cols-2">
        <FormField label="Name" required={required} error={errors.name?.message} className="lg:col-span-2">
          {(control) => <Input {...control} {...text('name')} maxLength={200} autoComplete="off" />}
        </FormField>
        <FormField label="GSTIN" hint="Leave empty for an unregistered supplier." error={errors.gstin?.message}>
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
                  const input = event.target
                  const caret = input.selectionStart
                  input.value = input.value.toUpperCase()
                  input.setSelectionRange(caret, caret)
                  void field.onChange(event)
                  if (gstinError(input.value) === null) {
                    form.setValue('stateCode', input.value.trim().slice(0, 2), { shouldDirty: true, shouldValidate: true })
                  }
                }}
              />
            )
          }}
        </FormField>
        <Controller
          control={form.control}
          name="stateCode"
          render={({ field }) => (
            <FormField label="State" required={required} hint={fromGstin ? 'Taken from the GSTIN.' : undefined} error={errors.stateCode?.message}>
              {(control) => (
                // A select whose value has no item yet would empty itself, so it waits for the list.
                <Select key={states.data ? 'ready' : 'loading'} value={field.value} onValueChange={field.onChange} disabled={disabled || fromGstin || !states.data}>
                  <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                    <SelectValue placeholder={states.data ? 'Choose a state' : 'Loading states'} />
                  </SelectTrigger>
                  <SelectContent>
                    {[...(states.data ?? [])].map(([code, name]) => (
                      <SelectItem key={code} value={code}>
                        {name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              )}
            </FormField>
          )}
        />
        <FormField label="Contact person" error={errors.contactPerson?.message}>
          {(control) => <Input {...control} {...text('contactPerson')} maxLength={120} autoComplete="off" />}
        </FormField>
        <FormField label="Phone" error={errors.phone?.message}>
          {(control) => <Input {...control} {...text('phone')} type="tel" maxLength={16} autoComplete="off" />}
        </FormField>
        <FormField label="Email" error={errors.email?.message}>
          {(control) => <Input {...control} {...text('email')} type="email" maxLength={254} autoComplete="off" />}
        </FormField>
        <FormField label="Payment terms (days)" hint="0 to 365." error={errors.paymentTermsDays?.message}>
          {(control) => <Input {...control} {...text('paymentTermsDays')} inputMode="numeric" maxLength={3} autoComplete="off" />}
        </FormField>
        <FormField label="Address line 1" error={errors.address?.line1?.message}>
          {(control) => <Input {...control} {...text('address.line1')} maxLength={200} autoComplete="off" />}
        </FormField>
        <FormField label="Address line 2" error={errors.address?.line2?.message}>
          {(control) => <Input {...control} {...text('address.line2')} maxLength={200} autoComplete="off" />}
        </FormField>
        <FormField label="City" error={errors.address?.city?.message}>
          {(control) => <Input {...control} {...text('address.city')} maxLength={100} autoComplete="off" />}
        </FormField>
        <FormField label="Pincode" error={errors.address?.pincode?.message}>
          {(control) => <Input {...control} {...text('address.pincode')} inputMode="numeric" maxLength={6} autoComplete="off" />}
        </FormField>
      </div>
      <Controller
        control={form.control}
        name="active"
        render={({ field }) => (
          <div className="flex flex-wrap items-center gap-3">
            <Switch id={activeId} ref={field.ref} checked={field.value} onCheckedChange={field.onChange} onBlur={field.onBlur} disabled={disabled} />
            <Label htmlFor={activeId}>Active</Label>
            <span className="text-sm text-muted-foreground">An inactive supplier is kept but no longer offered.</span>
          </div>
        )}
      />
      <div className="flex flex-wrap gap-2">
        {!readOnly && (
          <Button type="submit" size="lg" disabled={pending || saved}>
            {pending ? 'Saving…' : supplier ? 'Save supplier' : 'Create supplier'}
          </Button>
        )}
        <Button asChild variant="outline" size="lg">
          <Link to={LIST}>{readOnly ? 'Back' : 'Cancel'}</Link>
        </Button>
      </div>
      <UnsavedGuard when={isDirty && !saved} />
    </form>
  )
}
