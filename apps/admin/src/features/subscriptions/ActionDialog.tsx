// UI-021: the pop-up of one subscription action: plan and cycle where needed, and always a reason.
import { useState } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { Link } from 'react-router'
import { toast } from 'sonner'
import { applyFieldErrors } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { formatMoney } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import {
  useAssignablePlansQuery,
  useSubscriptionActionMutation,
  type BillingCycle,
  type Plan,
  type Subscription,
  type SubscriptionAction,
  type SubscriptionActionRequest,
} from './api'
import { actionText, CYCLES, doneText } from './labels'
import { actionSchema, type ActionValues } from './schemas'

interface Props {
  companyId: string
  action: SubscriptionAction
  /** The subscription as it is; left out when the company has none. Its version guards every action but `assign`. */
  subscription?: Subscription
  /** Today in the company time zone (`yyyy-mm-dd`). */
  today: string
  /** `done` is true after a successful action, false when the dialog was dismissed. */
  onClose: (done: boolean) => void
}

type FormProps = Props & {
  /** Takes the latest record, after a version conflict. */
  onReload: () => Promise<void>
}

function ActionForm({ companyId, action, subscription, today, onClose, onReload, plans }: FormProps & { plans?: Plan[] }) {
  const mutation = useSubscriptionActionMutation(companyId)
  const submit = useCreateSubmit(mutation.mutate)
  const form = useForm<ActionValues>({
    resolver: zodResolver(actionSchema(action)),
    mode: 'onTouched',
    // An upgrade or downgrade keeps the current cycle unless another one is chosen.
    defaultValues: { planId: '', cycle: (action !== 'assign' && subscription?.cycle) || '', startDate: '', reason: '' },
  })
  const { errors } = form.formState
  const planId = useWatch({ control: form.control, name: 'planId' })
  const cycles = plans?.find((plan) => plan.id === planId)?.cycles ?? []
  const pending = mutation.isPending
  const failure = mutation.isError ? problemOf(mutation.error) : undefined

  /** Keeps the chosen cycle when the new plan offers it, and takes the only one of a plan with one. */
  const keepCycle = (nextPlan: string) => {
    const offered = plans?.find((plan) => plan.id === nextPlan)?.cycles.map((entry) => entry.cycle) ?? []
    const current = form.getValues('cycle') as BillingCycle
    form.setValue('cycle', offered.includes(current) ? current : offered.length === 1 ? offered[0] : '', { shouldValidate: form.formState.isSubmitted || form.getFieldState('cycle').invalid })
  }

  const onSubmit = form.handleSubmit((values) => {
    const body: SubscriptionActionRequest = {
      action,
      reason: values.reason,
      ...(plans && { planId: values.planId, cycle: values.cycle as BillingCycle }),
      ...(action === 'assign' ? values.startDate && { startDate: values.startDate } : { version: subscription?.version }),
    }
    submit(
      body,
      (result) => {
        toast.success(doneText(action, result.subscription?.status))
        onClose(true)
      },
      (refusal) => applyFieldErrors(form, refusal),
    )
  })

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid gap-4">
      {failure?.code === 'conflict-version' ? (
        <FormError className="flex flex-wrap items-center justify-between gap-3">
          <span>This subscription was changed by someone else. Reload.</span>
          <Button
            type="button"
            variant="outline"
            onClick={async () => {
              await onReload()
              mutation.reset()
              form.setFocus('reason')
            }}
          >
            Reload
          </Button>
        </FormError>
      ) : (
        failure && <FormError>{writeMessage(failure)}</FormError>
      )}
      {plans && (
        <>
          <Controller
            control={form.control}
            name="planId"
            render={({ field }) => (
              <FormField label="Plan" required error={errors.planId?.message}>
                {(control) => (
                  <Select
                    value={field.value}
                    disabled={pending}
                    onValueChange={(value) => {
                      field.onChange(value)
                      keepCycle(value)
                    }}
                  >
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue placeholder="Choose a plan" />
                    </SelectTrigger>
                    <SelectContent>
                      {plans.map((plan) => (
                        <SelectItem key={plan.id} value={plan.id}>
                          {plan.name}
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
            name="cycle"
            render={({ field }) => (
              <FormField label="Billing cycle" required hint={planId ? undefined : 'Choose a plan first.'} error={errors.cycle?.message}>
                {(control) => (
                  // Remounted per plan, so the shown value follows the offered cycles.
                  <Select key={planId} value={field.value} onValueChange={field.onChange} disabled={pending || cycles.length === 0}>
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue placeholder="Choose a billing cycle" />
                    </SelectTrigger>
                    <SelectContent>
                      {cycles.map((entry) => (
                        <SelectItem key={entry.cycle} value={entry.cycle}>
                          {CYCLES[entry.cycle]} ({formatMoney(entry.price)})
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              </FormField>
            )}
          />
        </>
      )}
      {action === 'assign' && (
        <FormField label="Start date" hint="Optional. Empty means today in the company's time zone." error={errors.startDate?.message}>
          {(control) => <Input {...control} {...form.register('startDate')} type="date" disabled={pending} />}
        </FormField>
      )}
      <FormField label="Reason" required hint="Kept with the record." error={errors.reason?.message}>
        {(control) => <Input {...control} {...form.register('reason')} maxLength={500} autoComplete="off" disabled={pending} />}
      </FormField>
      <DialogFooter>
        <Button type="submit" variant={action === 'cancel' ? 'destructive' : 'default'} disabled={pending}>
          {actionText(action, subscription, today).confirm}
        </Button>
      </DialogFooter>
    </form>
  )
}

/** Assign, upgrade and downgrade choose from the plans that can be assigned. */
function PlanChoiceForm(props: FormProps) {
  const plans = useAssignablePlansQuery()
  // A failed refetch keeps the plans already loaded, and with them what was typed.
  if (plans.isError && !plans.data) {
    return <ErrorWithRetry message={`The plans could not be loaded. ${writeMessage(problemOf(plans.error))}`} onRetry={() => void plans.refetch()} />
  }
  if (!plans.data) return <LoadingRows label="Loading plans" />
  if (plans.data.items.length === 0) {
    return (
      <FormNotice>
        No plan can be assigned.{' '}
        <Link to="/platform/plans/new" className="font-medium underline">
          Create a plan
        </Link>{' '}
        first.
      </FormNotice>
    )
  }
  return <ActionForm {...props} plans={plans.data.items} />
}

export function ActionDialog({
  onCloseAutoFocus,
  reload,
  subscription,
  ...rest
}: Props & { reload: () => Promise<Subscription | undefined>; onCloseAutoFocus: (event: Event) => void }) {
  // The record as it was when the dialog opened: a retry after a lost response then sends the same body and
  // Idempotency-Key, whatever was refetched meanwhile.
  const [opened, setOpened] = useState(subscription)
  const props: FormProps = { ...rest, subscription: opened, onReload: async () => setOpened(await reload()) }
  const { action, today, onClose } = props
  const text = actionText(action, opened, today)
  const choosesPlan = action === 'assign' || action === 'upgrade' || action === 'downgrade'
  return (
    <Dialog open onOpenChange={(open) => !open && onClose(false)}>
      <DialogContent className="max-h-[90vh] overflow-y-auto" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>{text.title}</DialogTitle>
          <DialogDescription>{text.description}</DialogDescription>
        </DialogHeader>
        {choosesPlan ? <PlanChoiceForm {...props} /> : <ActionForm {...props} />}
      </DialogContent>
    </Dialog>
  )
}
