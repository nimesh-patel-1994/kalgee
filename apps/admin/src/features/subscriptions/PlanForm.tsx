// UI-020: the plan form: name, type and up to three billing cycles.
import { useEffect, useId, useState } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useForm, useWatch, type Path, type UseFormReturn } from 'react-hook-form'
import { Link } from 'react-router'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { useModulesQuery } from '@/features/access/api'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Checkbox } from '@/shared/ui/checkbox'
import { FieldTitle, FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import type { BillingCycle, Plan, PlanWrite } from './api'
import { CYCLE_ORDER, CYCLES, EXTRA_MODULES, PLAN_TYPES } from './labels'
import { planSchema, toPlanBody, toPlanValues, type PlanValues } from './schemas'

interface ModuleOption {
  code: string
  name: string
}

/** The server names a cycle by its place in the request (`cycles[0].price`); the form names it by the cycle. */
function toFormProblem(problem: AppProblem, sent: PlanWrite): AppProblem {
  const fieldErrors = Object.entries(problem.fieldErrors).map(([path, messages]): [string, string[]] => {
    const match = /^cycles\[(\d+)\]\.(\w+)/.exec(path)
    const cycle = match && sent.cycles[Number(match[1])]?.cycle
    return [match && cycle ? `cycles.${cycle}.${match[2]}` : path, messages]
  })
  return { ...problem, fieldErrors: Object.fromEntries(fieldErrors) }
}

function Check({ label, checked, disabled, invalid, describedBy, onChange, inputRef }: { label: string; checked: boolean; disabled?: boolean; invalid?: boolean; describedBy?: string; onChange: (checked: boolean) => void; inputRef?: React.Ref<HTMLButtonElement> }) {
  const id = useId()
  return (
    <div className="flex min-h-6 items-center gap-2">
      <Checkbox id={id} ref={inputRef} checked={checked} disabled={disabled} aria-invalid={invalid || undefined} aria-describedby={describedBy} onCheckedChange={(next) => onChange(next === true)} />
      <Label htmlFor={id}>{label}</Label>
    </div>
  )
}

const NUMBERS = [
  ['price', 'Price (INR)', undefined, true],
  ['trialDays', 'Trial days', undefined, true],
  ['graceDays', 'Grace days', undefined, true],
  ['maxStaff', 'Staff limit', 'Empty means unlimited.', false],
  ['maxProducts', 'Product limit', 'Empty means unlimited.', false],
  ['maxOrdersPerMonth', 'Orders per month limit', 'Empty means unlimited.', false],
  ['apiRequestsPerMinute', 'API requests per minute', 'Optional, 60 or more. Empty means unlimited.', false],
] as const

function CycleFields({ form, cycle, modules, pending, choiceId }: { form: UseFormReturn<PlanValues>; cycle: BillingCycle; modules: ModuleOption[]; pending: boolean; choiceId: string }) {
  const errorId = useId()
  const offered = useWatch({ control: form.control, name: `cycles.${cycle}.offered` })
  const inventory = useWatch({ control: form.control, name: 'planType' }) === 'inventory'
  const errors = form.formState.errors.cycles?.[cycle]
  const modulesError = errors?.modules?.message
  // The schema reports "no cycle offered" on the monthly one; the choice is highlighted on all three.
  const noneOffered = Boolean(form.formState.errors.cycles?.monthly?.offered)

  return (
    <fieldset className="grid gap-4 rounded-lg border p-4">
      <legend className="px-1 font-medium">{CYCLES[cycle]}</legend>
      <Controller
        control={form.control}
        name={`cycles.${cycle}.offered`}
        render={({ field }) => (
          <Check
            label={`Offer the ${cycle} cycle`}
            inputRef={field.ref}
            invalid={noneOffered}
            describedBy={noneOffered ? `${choiceId}-hint ${choiceId}-error` : `${choiceId}-hint`}
            checked={field.value}
            disabled={pending}
            onChange={(checked) => {
              field.onChange(checked)
              if (form.formState.isSubmitted) void form.trigger('cycles')
            }}
          />
        )}
      />
      {offered && (
        <>
          <div className="grid items-start gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {NUMBERS.map(([name, label, hint, required]) => (
              <FormField key={name} label={label} required={required} hint={hint} error={errors?.[name]?.message}>
                {(control) => (
                  <Input
                    {...control}
                    {...form.register(`cycles.${cycle}.${name}`)}
                    disabled={pending}
                    inputMode={name === 'price' ? 'decimal' : 'numeric'}
                    placeholder={hint ? 'Unlimited' : undefined}
                    autoComplete="off"
                  />
                )}
              </FormField>
            ))}
          </div>
          <Controller
            control={form.control}
            name={`cycles.${cycle}.ecommerce`}
            render={({ field }) => (
              <div className="grid gap-1">
                <Check label="eCommerce website" inputRef={field.ref} checked={!inventory && field.value} disabled={pending || inventory} onChange={field.onChange} />
                {inventory && <p className="text-sm text-muted-foreground">Not available for the Inventory Panel type.</p>}
              </div>
            )}
          />
          <Controller
            control={form.control}
            name={`cycles.${cycle}.modules`}
            render={({ field }) => (
              <fieldset className="grid gap-2" aria-describedby={modulesError ? errorId : undefined}>
                <legend className="mb-2 text-sm font-medium">Modules</legend>
                <div className="grid gap-2 sm:grid-cols-2 lg:grid-cols-3">
                  {modules.map((module, index) => (
                    <Check
                      key={module.code}
                      // A refused module list focuses its first checkbox.
                      inputRef={index === 0 ? field.ref : undefined}
                      label={module.name}
                      checked={field.value.includes(module.code)}
                      disabled={pending}
                      onChange={(checked) => field.onChange(checked ? [...field.value, module.code] : field.value.filter((code) => code !== module.code))}
                    />
                  ))}
                </div>
                {modulesError && (
                  <p id={errorId} className="text-sm text-destructive">
                    {modulesError}
                  </p>
                )}
              </fieldset>
            )}
          />
        </>
      )}
    </fieldset>
  )
}

export function PlanForm({
  plan,
  pending,
  problem,
  onReload,
  onSave,
}: {
  /** Left out for a new plan. */
  plan?: Plan
  pending: boolean
  problem?: AppProblem
  /** Replaces the form with the latest record (after a version conflict). */
  onReload?: () => void
  /** `opened` is the record the form was built from: its version is sent. */
  onSave: (body: PlanWrite, onError: (failure: AppProblem) => void, opened?: Plan) => void
}) {
  const catalogue = useModulesQuery()
  const [opened] = useState(plan)
  const form = useForm<PlanValues>({ resolver: zodResolver(planSchema), mode: 'onTouched', defaultValues: toPlanValues(opened) })
  const { errors } = form.formState
  const choiceId = useId()
  const noneOffered = errors.cycles?.monthly?.offered?.message
  const modules = catalogue.data && [
    ...catalogue.data.items,
    ...EXTRA_MODULES.filter((extra) => !catalogue.data.items.some((module) => module.code === extra.code)),
  ]

  // The fields are disabled while the request runs, so the focus moves to the first refused field when it ends.
  const [refusedField, setRefusedField] = useState<Path<PlanValues>>()
  const { setFocus } = form
  useEffect(() => {
    if (refusedField && !pending) setFocus(refusedField)
  }, [refusedField, pending, setFocus])

  const onSubmit = form.handleSubmit((values) => {
    const body = toPlanBody(values)
    setRefusedField(undefined)
    onSave(
      body,
      (failure) => {
        if (failure.code === 'plan-name-taken') {
          form.setError('name', { type: 'server', message: 'Another plan already has this name.' })
          setRefusedField('name')
          return
        }
        const mapped = toFormProblem(failure, body)
        applyFieldErrors(form, mapped)
        setRefusedField(Object.keys(mapped.fieldErrors)[0] as Path<PlanValues> | undefined)
      },
      opened,
    )
  })

  const conflict = problem?.code === 'conflict-version'

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid max-w-4xl gap-4">
      {conflict ? (
        <FormError className="flex flex-wrap items-center justify-between gap-3">
          <span>This plan was changed by someone else. Reload.</span>
          <Button type="button" variant="outline" onClick={onReload}>
            Reload
          </Button>
        </FormError>
      ) : (
        problem && problem.code !== 'plan-name-taken' && <FormError>{writeMessage(problem)}</FormError>
      )}
      <div className="grid items-start gap-4 lg:grid-cols-2">
        <FormField label="Plan name" required error={errors.name?.message}>
          {(control) => <Input {...control} {...form.register('name')} disabled={pending} maxLength={80} autoComplete="off" />}
        </FormField>
        <Controller
          control={form.control}
          name="planType"
          render={({ field }) => (
            <FormField label="Plan type" required error={errors.planType?.message}>
              {(control) => (
                <Select value={field.value} onValueChange={field.onChange} disabled={pending}>
                  <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {Object.entries(PLAN_TYPES).map(([key, label]) => (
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
      </div>
      {catalogue.isPending && <LoadingRows label="Loading modules" />}
      {catalogue.isError && (
        <ErrorWithRetry message={`The module list could not be loaded. ${writeMessage(problemOf(catalogue.error))}`} onRetry={() => void catalogue.refetch()} />
      )}
      {/* Without the module list a cycle cannot be filled in completely, so nothing is saved either. */}
      {modules && (
        <fieldset className="grid min-w-0 gap-4">
          <legend className="font-medium">
            <FieldTitle required>Billing cycles</FieldTitle>
          </legend>
          <p id={`${choiceId}-hint`} className="mt-1 text-sm text-muted-foreground">
            Choose at least one.
          </p>
          {noneOffered && <FormError id={`${choiceId}-error`}>{noneOffered}</FormError>}
          {CYCLE_ORDER.map((cycle) => (
            <CycleFields key={cycle} form={form} cycle={cycle} modules={modules} pending={pending} choiceId={choiceId} />
          ))}
        </fieldset>
      )}
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="lg" disabled={pending || !modules}>
          {pending ? 'Saving…' : plan ? 'Save changes' : 'Create plan'}
        </Button>
        <Button asChild variant="outline" size="lg">
          <Link to="/platform/plans">Cancel</Link>
        </Button>
      </div>
    </form>
  )
}
