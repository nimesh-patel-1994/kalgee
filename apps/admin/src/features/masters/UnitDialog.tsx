// UI-038: create or change a unit and, if wanted, what one of it converts to. A conversion is a record of its own:
// it is changed by deleting it and creating the new one (OQ-28).
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { useIdempotencyKey } from '@/api/idempotency'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { formatQuantity } from '@/shared/lib/format'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { useCreateConversionMutation, useCreateUnitMutation, useDeleteConversionMutation, useFetchUnit, useUpdateUnitMutation, type Unit } from './api'
import { NO_CONVERSION, unitSchema, type UnitValues } from './schemas'

const toValues = (unit: Unit | undefined): UnitValues => ({
  code: unit?.code ?? '',
  name: unit?.name ?? '',
  decimals: String(unit?.decimals ?? 0) as UnitValues['decimals'],
  toUnitId: unit?.conversion?.toUnitId ?? NO_CONVERSION,
  factor: unit?.conversion ? String(unit.conversion.factor) : '',
})

/** A refused request is finished; a retry of it would be a new submission. */
const isRefused = ({ status, code }: AppProblem) => status >= 400 && status < 500 && status !== 429 && code !== 'idempotency-in-progress'

export function UnitDialog({
  unit,
  units,
  onClose,
  onCloseAutoFocus,
}: {
  /** Absent for a new one. */
  unit?: Unit
  units: Unit[]
  onClose: () => void
  onCloseAutoFocus: (event: Event) => void
}) {
  /** The record as stored: it moves on when only a part of a save went through. */
  const [stored, setStored] = useState(unit)
  const [problem, setProblem] = useState<{ failure: AppProblem; conversion?: boolean }>()
  const createUnit = useCreateUnitMutation()
  const updateUnit = useUpdateUnitMutation()
  const createConversion = useCreateConversionMutation()
  const deleteConversion = useDeleteConversionMutation()
  const fetchUnit = useFetchUnit()
  const submission = useIdempotencyKey()
  const conversionSubmission = useIdempotencyKey()
  /** The conversion this dialog deleted to replace it. */
  const [removed, setRemoved] = useState(false)
  const canCreate = usePermission('units', 'create')
  const canDelete = usePermission('units', 'delete')

  const form = useForm<UnitValues>({ resolver: zodResolver(unitSchema), mode: 'onTouched', defaultValues: toValues(unit) })
  const { errors, isSubmitting: pending } = form.formState
  const toUnitId = useWatch({ control: form.control, name: 'toUnitId' })

  // Base units are leaves: a unit with a conversion of its own is no target, and a target gets no conversion.
  const bases = units.filter((other) => !other.conversion && other.id !== stored?.id)
  const isBase = Boolean(stored) && units.some((other) => other.conversion?.toUnitId === stored?.id)
  const mayChange = stored?.conversion ? canDelete : canCreate
  // Another target or factor is a delete and a create; without the second one a conversion can only be removed.
  const removeOnly = Boolean(stored?.conversion) && canDelete && !canCreate
  const locked = isBase
    ? 'Other units convert to this one, so it has no conversion of its own.'
    : mayChange
      ? undefined
      : 'You may not change this conversion.'

  /** The unit itself; answers it as stored. */
  async function saveUnit(values: UnitValues) {
    const body = { code: values.code, name: values.name, decimals: Number(values.decimals) }
    if (!stored) {
      const created = await createUnit.mutateAsync({ body, idempotencyKey: submission.keyFor(body) })
      setStored(created)
      return created
    }
    if (body.code === stored.code && body.name === stored.name && body.decimals === stored.decimals) return stored
    const updated = await updateUnit.mutateAsync({ unitId: stored.id, body: { ...body, version: stored.version } })
    setStored(updated)
    return updated
  }

  async function saveConversion(saved: Unit, values: UnitValues) {
    const current = saved.conversion
    const wanted = values.toUnitId === NO_CONVERSION ? undefined : { toUnitId: values.toUnitId, factor: Number(values.factor) }
    if (current?.toUnitId === wanted?.toUnitId && current?.factor === wanted?.factor) return
    if (current) {
      await deleteConversion.mutateAsync(current.id)
      setRemoved(true)
      setStored({ ...saved, conversion: null })
    }
    if (!wanted) return
    const body = { fromUnitId: saved.id, ...wanted }
    try {
      await createConversion.mutateAsync({ body, idempotencyKey: conversionSubmission.keyFor(body) })
    } catch (error) {
      if (isRefused(problemOf(error))) conversionSubmission.renew()
      throw error
    }
  }

  const onSubmit = form.handleSubmit(async (values) => {
    setProblem(undefined)
    let saved: Unit
    try {
      saved = await saveUnit(values)
    } catch (error) {
      const failure = problemOf(error)
      if (isRefused(failure)) submission.renew()
      if (failure.code === 'unit-code-taken') form.setError('code', { type: 'server', message: 'Another unit already uses this code.' })
      else {
        setProblem({ failure })
        applyFieldErrors(form, failure)
      }
      return
    }
    try {
      await saveConversion(saved, values)
    } catch (error) {
      const failure = problemOf(error)
      setProblem({ failure, conversion: true })
      applyFieldErrors(form, failure)
      return
    }
    toast.success(unit ? 'Unit saved.' : 'Unit created.')
    onClose()
  })

  const reload = async () => {
    if (!stored) return
    const latest = await fetchUnit(stored.id).catch(() => undefined)
    if (!latest) return
    setStored(latest)
    form.reset(toValues(latest))
    setProblem(undefined)
  }

  const conversionFailure = removed ? 'The unit was saved and its previous conversion was removed, but the new one was not saved.' : 'The unit was saved, but its conversion was not.'

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>{unit ? 'Edit unit' : 'New unit'}</DialogTitle>
          <DialogDescription>Quantities of products and materials are given in these units.</DialogDescription>
        </DialogHeader>
        <form noValidate onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid gap-4">
          {problem && <SaveProblem problem={problem.failure} prefix={problem.conversion ? conversionFailure : undefined} onReload={() => void reload()} />}
          <FormField label="Code" required hint="For example kg or box." error={errors.code?.message}>
            {(control) => <Input {...control} {...form.register('code')} maxLength={10} autoComplete="off" disabled={pending} />}
          </FormField>
          <FormField label="Name" required error={errors.name?.message}>
            {(control) => <Input {...control} {...form.register('name')} maxLength={50} autoComplete="off" disabled={pending} />}
          </FormField>
          <Controller
            control={form.control}
            name="decimals"
            render={({ field }) => (
              <FormField label="Decimals" required hint="Decimals allowed in a quantity: 0 for pieces, 3 for kilograms." error={errors.decimals?.message}>
                {(control) => (
                  <Select value={field.value} onValueChange={field.onChange} disabled={pending}>
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {['0', '1', '2', '3'].map((value) => (
                        <SelectItem key={value} value={value}>
                          {value}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              </FormField>
            )}
          />
          <Controller
            control={form.control}
            name="toUnitId"
            render={({ field }) => (
              <FormField label="Converts to" hint={locked ?? (removeOnly ? 'You may remove this conversion, not change it.' : 'Optional.')} error={errors.toUnitId?.message}>
                {(control) => (
                  <Select value={field.value} onValueChange={field.onChange} disabled={pending || Boolean(locked)}>
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value={NO_CONVERSION}>No conversion</SelectItem>
                      {bases.filter((base) => !removeOnly || base.id === stored?.conversion?.toUnitId).map((base) => (
                        <SelectItem key={base.id} value={base.id}>
                          {base.name} ({base.code})
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              </FormField>
            )}
          />
          {toUnitId !== NO_CONVERSION && (
            <FormField
              label="Factor"
              required
              hint={`How many ${units.find((other) => other.id === toUnitId)?.code ?? 'base units'} make one of this unit, for example ${formatQuantity(12)}.`}
              error={errors.factor?.message}
            >
              {(control) => <Input {...control} {...form.register('factor')} inputMode="decimal" maxLength={14} autoComplete="off" disabled={pending || Boolean(locked) || removeOnly} />}
            </FormField>
          )}
          <DialogFooter>
            <Button type="submit" disabled={pending}>
              {unit ? 'Save unit' : 'Create unit'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
