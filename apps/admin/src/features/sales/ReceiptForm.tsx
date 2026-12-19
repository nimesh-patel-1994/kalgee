// UI-079: records a full, partial or advance payment of a customer; the amounts per open invoice are optional and what is left stays as an advance.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { companyToday } from '@/features/purchasing/receive-values'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Textarea } from '@/shared/ui/textarea'
import { useEveryCustomerQuery } from './api'
import { InvoiceAllocationTable } from './InvoiceAllocationTable'
import { MODES, allocationProblems, isUnknown, toAllocations, toPaise, type Amounts } from './receipt-values'
import { useCreateReceiptMutation, useOpenInvoicesQuery, type CustomerReceipt, type CustomerReceiptCreate, type PaymentMode } from './receipts-api'

const schema = z.object({
  customerId: z.string().min(1, 'Choose a customer.'),
  receivedOn: z.string().refine((value) => value !== '' && value <= companyToday(), 'Enter a date that is not in the future.'),
  amount: z
    .string()
    .trim()
    .refine((value) => /^[0-9]{1,8}(\.[0-9]{1,2})?$/.test(value) && toPaise(value) > 0, 'Enter an amount above 0 with at most 2 decimals.'),
  mode: z.string().min(1, 'Choose how it was paid.'),
  reference: z.string().trim().max(40, 'Use up to 40 characters.'),
  note: z.string().trim().max(500, 'Use up to 500 characters.'),
})
type Values = z.infer<typeof schema>

export function ReceiptForm({ customerId = '', onSaved, onCancel }: { customerId?: string; onSaved: (receipt: CustomerReceipt) => void; onCancel: () => void }) {
  const customers = useEveryCustomerQuery(true)
  const create = useCreateReceiptMutation()
  const submit = useCreateSubmit<CustomerReceiptCreate, CustomerReceipt>(create.mutate)
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    mode: 'onTouched',
    defaultValues: { customerId, receivedOn: companyToday(), amount: '', mode: '', reference: '', note: '' },
  })
  const { errors } = form.formState
  const values = useWatch({ control: form.control })
  const chosen = values.customerId ?? ''
  const invoices = useOpenInvoicesQuery(chosen)
  const [amounts, setAmounts] = useState<Amounts>({})
  const [problems, setProblems] = useState<{ rows: Record<string, string>; total?: string }>({ rows: {} })
  const limit = /^[0-9]+(\.[0-9]{1,2})?$/.test(values.amount ?? '') ? Number(values.amount) : 0
  const failure = create.error ? problemOf(create.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)

  const onSubmit = form.handleSubmit((entered) => {
    const check = allocationProblems(invoices.data ?? [], amounts, Number(entered.amount))
    setProblems(check)
    if (!check.ok) return
    const allocations = toAllocations(amounts)
    const body: CustomerReceiptCreate = {
      customerId: entered.customerId,
      receivedOn: entered.receivedOn,
      amount: Number(entered.amount),
      mode: entered.mode as PaymentMode,
      reference: entered.reference || null,
      note: entered.note || null,
      ...(allocations.length > 0 && { allocations }),
    }
    submit(
      body,
      (receipt) => {
        toast.success(`Payment recorded: ${receipt.number}.`)
        onSaved(receipt)
      },
      (problem) => {
        // An invoice was paid or changed meanwhile: read the open invoices again and show which rows are now too high.
        if (problem.code === 'allocation-exceeds-outstanding') {
          void invoices.refetch().then((fresh) => setProblems(allocationProblems(fresh.data ?? [], amounts, Number(entered.amount))))
        }
      },
    )
  })

  if (customers.isError) return <FormError>The customers could not be loaded.</FormError>
  if (!customers.data) return null
  const disabled = create.isPending

  return (
    <form noValidate aria-label="Customer payment" onSubmit={(event) => void onSubmit(event)} aria-busy={create.isPending} className="mb-6 grid max-w-4xl gap-4 rounded-lg border p-4">
      <h2 className="text-lg font-semibold">Record payment</h2>
      <div className="grid items-start gap-4 sm:grid-cols-2">
        <Controller
          control={form.control}
          name="customerId"
          render={({ field }) => (
            <FormField label="Customer" required error={errors.customerId?.message}>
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
                    <SelectValue placeholder="Choose a customer" />
                  </SelectTrigger>
                  <SelectContent>
                    {customers.data.map((c) => (
                      <SelectItem key={c.id} value={c.id}>
                        {c.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              )}
            </FormField>
          )}
        />
        <FormField label="Payment date" required error={errors.receivedOn?.message}>
          {(control) => <Input {...control} {...form.register('receivedOn')} type="date" max={companyToday()} disabled={disabled} />}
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

      {chosen &&
        (invoices.isError ? (
          <FormError>The open invoices could not be loaded.</FormError>
        ) : invoices.data ? (
          <InvoiceAllocationTable
            invoices={invoices.data}
            limit={limit}
            amounts={amounts}
            rowErrors={problems.rows}
            total={problems.total}
            disabled={disabled}
            onChange={(next) => {
              setAmounts(next)
              // Once a message is shown, keep it in step with what is typed.
              if (Object.keys(problems.rows).length > 0 || problems.total) setProblems(allocationProblems(invoices.data, next, Number(values.amount)))
            }}
          />
        ) : (
          <p className="text-muted-foreground">Loading the open invoices…</p>
        ))}

      {failure && !unknown && <SaveProblem problem={failure} onReload={() => void invoices.refetch()} prefix="The payment was not saved." />}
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
