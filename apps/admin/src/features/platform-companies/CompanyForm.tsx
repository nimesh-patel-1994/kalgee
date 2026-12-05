// UI-016: the company form. An edit sends only what differs from the record the form was opened with.
import { useEffect, useState } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { useIsMutating } from '@tanstack/react-query'
import { Controller, useForm, useWatch, type Path } from 'react-hook-form'
import { Link } from 'react-router'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { fileKeys } from '@/features/files/api'
import { PhotoField } from '@/features/files/PhotoField'
import { isGstStateCode, panOfGstin } from '@/shared/lib/gstin'
import { Button } from '@/shared/ui/button'
import { FormError, FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { useGstStatesQuery, type Company } from './api'
import { EMPTY, toValues } from './company-values'
import { companySchema, type CompanyValues } from './schemas'

const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December']

const TAKEN: Record<string, ['gstin' | 'pan', string]> = {
  'gstin-taken': ['gstin', 'Another company already uses this GSTIN.'],
  'pan-taken': ['pan', 'Another company already uses this PAN.'],
}

const CORRECTION = 'Corrections are recorded in the audit trail.'

export function CompanyForm({
  company,
  pending,
  problem,
  onReload,
  onSave,
}: {
  /** Left out for a new company. */
  company?: Company
  pending: boolean
  problem?: AppProblem
  /** Replaces the form with the latest record (after a version conflict). */
  onReload?: () => void
  /** `opened` is the record the form was built from: changes and the version are taken against it. */
  onSave: (values: CompanyValues, onError: (failure: AppProblem) => void, opened?: Company) => void
}) {
  const uploading = useIsMutating({ mutationKey: fileKeys.upload }) > 0
  const states = useGstStatesQuery()
  const [opened] = useState(company)
  const form = useForm<CompanyValues>({ resolver: zodResolver(companySchema), mode: 'onTouched', defaultValues: opened ? toValues(opened) : EMPTY })
  const { errors } = form.formState
  const stateCode = useWatch({ control: form.control, name: 'gstin' }).trim().slice(0, 2)
  const stateName = isGstStateCode(stateCode) ? (states.data?.get(stateCode) ?? stateCode) : ''

  // The fields are disabled while the request runs, so the focus moves to the first refused field when it ends.
  const refusedField = problem && (TAKEN[problem.code]?.[0] ?? (Object.keys(problem.fieldErrors)[0] as Path<CompanyValues> | undefined))
  const { setFocus } = form
  useEffect(() => {
    if (refusedField && !pending) setFocus(refusedField)
  }, [refusedField, pending, setFocus])

  const onSubmit = form.handleSubmit((values) =>
    onSave(
      values,
      (failure) => {
        const taken = TAKEN[failure.code]
        if (taken) form.setError(taken[0], { type: 'server', message: taken[1] })
        else applyFieldErrors(form, failure)
      },
      opened,
    ),
  )

  const text = (name: Path<CompanyValues>) => ({ ...form.register(name), disabled: pending })
  const conflict = problem?.code === 'conflict-version'

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid max-w-3xl gap-4">
      {conflict ? (
        <FormError className="flex flex-wrap items-center justify-between gap-3">
          <span>This company was changed by someone else. Reload.</span>
          <Button type="button" variant="outline" onClick={onReload}>
            Reload
          </Button>
        </FormError>
      ) : (
        problem && !TAKEN[problem.code] && <FormError>{writeMessage(problem)}</FormError>
      )}
      <Controller
        control={form.control}
        name="logoFileId"
        render={({ field }) => (
          <PhotoField purpose="company-logo" value={field.value} onChange={field.onChange} disabled={pending} error={errors.logoFileId?.message} />
        )}
      />
      <div className="grid items-start gap-4 lg:grid-cols-2">
        <FormField label="Company name" required error={errors.name?.message} className="lg:col-span-2">
          {(control) => <Input {...control} {...text('name')} />}
        </FormField>
        <FormField label="GSTIN" required error={errors.gstin?.message} hint={company ? CORRECTION : undefined}>
          {(control) => {
            const field = form.register('gstin')
            return (
              <Input
                {...control}
                {...field}
                disabled={pending}
                autoCapitalize="characters"
                maxLength={15}
                onChange={(event) => {
                  const input = event.target
                  const caret = input.selectionStart
                  const before = form.getValues('gstin')
                  input.value = input.value.toUpperCase()
                  input.setSelectionRange(caret, caret)
                  void field.onChange(event)
                  // The PAN follows the GSTIN until the user types a different one.
                  const pan = form.getValues('pan')
                  if (input.value.length >= 12 && (pan === '' || pan === panOfGstin(before))) {
                    form.setValue('pan', panOfGstin(input.value), { shouldDirty: true, shouldValidate: form.formState.isSubmitted || form.getFieldState('pan').invalid })
                  }
                }}
              />
            )
          }}
        </FormField>
        <FormField label="PAN" required error={errors.pan?.message} hint={company ? CORRECTION : 'Filled in from the GSTIN.'}>
          {(control) => <Input {...control} {...text('pan')} autoCapitalize="characters" maxLength={10} />}
        </FormField>
        <FormField label="State" hint="Taken from the GSTIN.">
          {(control) => <Input {...control} readOnly value={stateName} />}
        </FormField>
        <FormField label="Address line 1" required error={errors.address?.line1?.message}>
          {(control) => <Input {...control} {...text('address.line1')} />}
        </FormField>
        <FormField label="Address line 2" hint="Optional." error={errors.address?.line2?.message}>
          {(control) => <Input {...control} {...text('address.line2')} />}
        </FormField>
        <FormField label="City" required error={errors.address?.city?.message}>
          {(control) => <Input {...control} {...text('address.city')} />}
        </FormField>
        <FormField label="Pincode" required error={errors.address?.pincode?.message}>
          {(control) => <Input {...control} {...text('address.pincode')} inputMode="numeric" maxLength={6} />}
        </FormField>
        <FormField label="Contact email" required error={errors.contactEmail?.message}>
          {(control) => <Input {...control} {...text('contactEmail')} type="email" />}
        </FormField>
        <FormField label="Contact phone" required error={errors.contactPhone?.message}>
          {(control) => <Input {...control} {...text('contactPhone')} type="tel" maxLength={16} />}
        </FormField>
        <FormField label="Currency" required error={errors.currency?.message}>
          {(control) => <Input {...control} {...text('currency')} maxLength={3} />}
        </FormField>
        <FormField label="Time zone" required error={errors.timezone?.message}>
          {(control) => <Input {...control} {...text('timezone')} />}
        </FormField>
        <Controller
          control={form.control}
          name="fyStartMonth"
          render={({ field }) => (
            <FormField label="Financial year starts in" required error={errors.fyStartMonth?.message}>
              {(control) => (
                <Select value={field.value} onValueChange={field.onChange} disabled={pending}>
                  <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {MONTHS.map((month, index) => (
                      <SelectItem key={month} value={String(index + 1)}>
                        {month}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              )}
            </FormField>
          )}
        />
        {!company && (
          <Controller
            control={form.control}
            name="initialStatus"
            render={({ field }) => (
              <FormField label="Initial status" required error={errors.initialStatus?.message}>
                {(control) => (
                  <Select value={field.value} onValueChange={field.onChange} disabled={pending}>
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="trial">Trial</SelectItem>
                      <SelectItem value="active">Active</SelectItem>
                    </SelectContent>
                  </Select>
                )}
              </FormField>
            )}
          />
        )}
      </div>
      {states.isError && <FormNotice>State names could not be loaded; the state code is shown instead.</FormNotice>}
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="lg" disabled={pending || uploading}>
          {pending ? 'Saving…' : company ? 'Save changes' : 'Create company'}
        </Button>
        <Button asChild variant="outline" size="lg">
          <Link to={company ? `/platform/companies/${company.id}` : '/platform/companies'}>Cancel</Link>
        </Button>
      </div>
    </form>
  )
}
