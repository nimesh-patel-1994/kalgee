// UI-071: records a full, partial or advance payment; the amounts per open bill are optional and what is left stays as an advance.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Textarea } from '@/shared/ui/textarea'
import { useEverySupplierQuery } from './api'
import { AllocationTable } from './AllocationTable'
import { MODES, allocationProblems, isUnknown, toAllocations, toPaise, type Amounts } from './payment-values'
import { useCreatePaymentMutation, useOpenBillsQuery, type PaymentMode, type SupplierPayment, type SupplierPaymentCreate } from './payables-api'
import { companyToday } from './receive-values'

const schema = z.object({
  supplierId: z.string().min(1, 'Choose a supplier.'),
  paidOn: z.string().refine((value) => value !== '' && value <= companyToday(), 'Enter a date that is not in the future.'),
  amount: z
    .string()
    .trim()
    .refine((value) => /^[0-9]{1,8}(\.[0-9]{1,2})?$/.test(value) && toPaise(value) > 0, 'Enter an amount above 0 with at most 2 decimals.'),
  mode: z.string().min(1, 'Choose how it was paid.'),
  reference: z.string().trim().max(40, 'Use up to 40 characters.'),
  note: z.string().trim().max(500, 'Use up to 500 characters.'),
})
type Values = z.infer<typeof schema>

export function PaymentForm({ onSaved, onCancel }: { onSaved: (payment: SupplierPayment) => void; onCancel: () => void }) {
  const suppliers = useEverySupplierQuery()
  const create = useCreatePaymentMutation()
  const submit = useCreateSubmit<SupplierPaymentCreate, SupplierPayment>(create.mutate)
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    mode: 'onTouched',
    defaultValues: { supplierId: '', paidOn: companyToday(), amount: '', mode: '', reference: '', note: '' },
  })
  const { errors } = form.formState
  const values = useWatch({ control: form.control })
  const supplierId = values.supplierId ?? ''
  const bills = useOpenBillsQuery(supplierId)
  const [amounts, setAmounts] = useState<Amounts>({})
  const [problems, setProblems] = useState<{ rows: Record<string, string>; total?: string }>({ rows: {} })
  const limit = /^[0-9]+(\.[0-9]{1,2})?$/.test(values.amount ?? '') ? Number(values.amount) : 0
  const failure = create.error ? problemOf(create.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)

  const onSubmit = form.handleSubmit((entered) => {
    const check = allocationProblems(bills.data ?? [], amounts, Number(entered.amount))
    setProblems(check)
    if (!check.ok) return
    const allocations = toAllocations(amounts)
    const body: SupplierPaymentCreate = {
      supplierId: entered.supplierId,
      paidOn: entered.paidOn,
      amount: Number(entered.amount),
      mode: entered.mode as PaymentMode,
      reference: entered.reference || null,
      note: entered.note || null,
      ...(allocations.length > 0 && { allocations }),
    }
    submit(
      body,
      (payment) => {
        toast.success(`Payment recorded: ${payment.number}.`)
        onSaved(payment)
      },
      (problem) => {
        // A bill was paid or returned meanwhile: read the open bills again and show which rows are now too high.
        if (problem.code === 'allocation-exceeds-outstanding') {
          void bills.refetch().then((fresh) => setProblems(allocationProblems(fresh.data ?? [], amounts, Number(entered.amount))))
        }
      },
    )
  })

  if (suppliers.isError) return <FormError>The suppliers could not be loaded.</FormError>
  if (!suppliers.data) return null
  const disabled = create.isPending

  return (
    <form noValidate aria-label="Supplier payment" onSubmit={(event) => void onSubmit(event)} aria-busy={create.isPending} className="mb-6 grid max-w-4xl gap-4 rounded-lg border p-4">
      <h2 className="text-lg font-semibold">Record payment</h2>
      <div className="grid items-start gap-4 sm:grid-cols-2">
        <Controller
          control={form.control}
          name="supplierId"
          render={({ field }) => (
            <FormField label="Supplier" required error={errors.supplierId?.message}>
              {(control) => (
                <Select
                  value={field.value}
                  onValueChange={(value) => {
                    field.onChange(value)
                    setAmounts({})
                    setProblems({ rows: {} })
                  }}
                  disabled={disabled}
                >
                  <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                    <SelectValue placeholder="Choose a supplier" />
                  </SelectTrigger>
                  <SelectContent>
                    {suppliers.data.map((s) => (
                      <SelectItem key={s.id} value={s.id}>
                        {s.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              )}
            </FormField>
          )}
        />
        <FormField label="Payment date" required error={errors.paidOn?.message}>
          {(control) => <Input {...control} {...form.register('paidOn')} type="date" max={companyToday()} disabled={disabled} />}
        </FormField>
        <FormField label="Amount (₹)" required error={errors.amount?.message}>
          {(control) => <Input {...control} {...form.register('amount')} inputMode="decimal" maxLength={11} autoComplete="off" disabled={disabled} />}
        </FormField>
        <Controller
          control={form.control}
          name="mode"
          render={({ field }) => (
            <FormField label="Mode" required error={errors.mode?.message}>
              {(control) => (
                <Select value={field.value} onValueChange={field.onChange} disabled={disabled}>
                  <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                    <SelectValue placeholder="Choose a mode" />
                  </SelectTrigger>
                  <SelectContent>
                    {MODES.map(([value, label]) => (
                      <SelectItem key={value} value={value}>
                        {label}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              )}
            </FormField>
          )}
        />
        <FormField label="Reference" error={errors.reference?.message}>
          {(control) => <Input {...control} {...form.register('reference')} maxLength={40} autoComplete="off" disabled={disabled} />}
        </FormField>
        <FormField label="Note" error={errors.note?.message}>
          {(control) => <Textarea {...control} {...form.register('note')} maxLength={500} rows={2} disabled={disabled} />}
        </FormField>
      </div>

      {supplierId &&
        (bills.isError ? (
          <FormError>The open bills could not be loaded.</FormError>
        ) : bills.data ? (
          <AllocationTable bills={bills.data} limit={limit} amounts={amounts} rowErrors={problems.rows} total={problems.total} disabled={disabled} onChange={(next) => {
              setAmounts(next)
              // Once a message is shown, keep it in step with what is typed.
              if (Object.keys(problems.rows).length > 0 || problems.total) setProblems(allocationProblems(bills.data, next, Number(values.amount)))
            }}
          />
        ) : (
          <p className="text-muted-foreground">Loading the open bills…</p>
        ))}

      {failure && !unknown && <SaveProblem problem={failure} onReload={() => void bills.refetch()} prefix="The payment was not saved." />}
      {failure && unknown && (
        <FormError>{writeMessage(failure)} The result is unknown: the payment may have been saved. Check the payments, or press Save payment again without changes.</FormError>
      )}
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="lg" disabled={disabled}>
          {create.isPending ? 'Saving…' : 'Save payment'}
        </Button>
        <Button type="button" variant="outline" size="lg" onClick={onCancel} disabled={disabled}>
          Cancel
        </Button>
      </div>
    </form>
  )
}
