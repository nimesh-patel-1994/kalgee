// UI-081: returns goods against one invoice. Quantities are checked against what the invoice still allows; the reversal is an estimate.
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useId, useState } from 'react'
import { Controller, useFieldArray, useForm, useWatch } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { isUnknown } from '@/features/purchasing/payment-values'
import { formatMoney, formatQuantity } from '@/shared/lib/format'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { Checkbox } from '@/shared/ui/checkbox'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Textarea } from '@/shared/ui/textarea'
import type { SalesInvoice } from './api'
import { batchLabel } from './invoice-values'
import { useCreateCreditNoteMutation, type CreditNote, type CreditNoteCreate } from './returns-api'

type InvoiceLine = SalesInvoice['lines'][number]

const QUANTITY = /^[0-9]{1,9}(\.[0-9]{1,3})?$/
/** What is left to return on an invoice line. */
const returnable = (line: InvoiceLine) => Math.round((line.quantity - line.returnedQty) * 1000) / 1000

/** Each quantity must fit what the invoice still allows, and at least one line must be returned. */
const schemaFor = (open: InvoiceLine[]) =>
  z.object({
    reason: z.string().trim().min(3, 'Give a reason of at least 3 characters.').max(500, 'Use up to 500 characters.'),
    lines: z
      .array(z.object({ salesInvoiceLineId: z.string(), quantity: z.string().trim(), restock: z.boolean() }))
      .superRefine((lines, context) => {
        let any = false
        for (const [index, { quantity }] of lines.entries()) {
          if (quantity === '' || Number(quantity) === 0) continue
          any = true
          const left = returnable(open[index]!)
          if (!QUANTITY.test(quantity)) context.addIssue({ code: 'custom', path: [index, 'quantity'], message: 'Enter a quantity with at most 3 decimals.' })
          else if (Number(quantity) > left) context.addIssue({ code: 'custom', path: [index, 'quantity'], message: `Only ${formatQuantity(left)} ${open[index]!.unitCode} can still be returned.` })
        }
        if (!any) context.addIssue({ code: 'custom', message: 'Enter a quantity for at least one line.' })
      }),
  })
type Values = z.infer<ReturnType<typeof schemaFor>>

/** Quantity times the stored taxable per unit, and tax at the line's stored rates: an estimate, the server posts its own figures. */
function estimate(lines: InvoiceLine[], entered: Values['lines']) {
  let taxable = 0
  let tax = 0
  for (const [index, line] of lines.entries()) {
    const quantity = Number(entered[index]?.quantity)
    if (!QUANTITY.test(entered[index]?.quantity ?? '') || !(quantity > 0)) continue
    // Whole paise per line, so no sum is a float.
    const value = Math.round((quantity * line.taxable * 100) / line.quantity)
    const rate = line.tax.cgstRate + line.tax.sgstRate + line.tax.igstRate
    taxable += value
    tax += Math.round((value * rate) / 100)
  }
  return { taxable: taxable / 100, tax: tax / 100, total: (taxable + tax) / 100 }
}

export function CreditNoteForm({ invoice, onSaved, onCancel, onRefresh }: { invoice: SalesInvoice; onSaved: (note: CreditNote) => void; onCancel: () => void; onRefresh: () => Promise<unknown> }) {
  const create = useCreateCreditNoteMutation()
  const submit = useCreateSubmit<CreditNoteCreate, CreditNote>(create.mutate)
  const restockId = useId()
  // The lines are fixed when the form opens; their figures follow the invoice when it is read again.
  const [openIds] = useState(() => invoice.lines.filter((line) => returnable(line) > 0).map((line) => line.id))
  const open = openIds.map((id) => invoice.lines.find((line) => line.id === id)!)
  const [reread, setReread] = useState(0)
  const form = useForm<Values>({
    resolver: zodResolver(schemaFor(open)),
    mode: 'onTouched',
    defaultValues: { reason: '', lines: open.map((line) => ({ salesInvoiceLineId: line.id, quantity: '', restock: true })) },
  })
  const { errors } = form.formState
  const lines = useFieldArray({ control: form.control, name: 'lines' })
  const entered = useWatch({ control: form.control, name: 'lines' })
  const [lineErrors, setLineErrors] = useState<Record<string, string>>({})
  const failure = create.error ? problemOf(create.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)
  const reversal = estimate(open, entered)

  // After a refused return the invoice is read again; check the entered quantities against what it now allows.
  useEffect(() => {
    if (reread > 0) void form.trigger('lines')
  }, [reread, invoice, form])

  const onSubmit = form.handleSubmit((values) => {
    const chosen = values.lines.filter((line) => line.quantity !== '' && Number(line.quantity) !== 0)
    setLineErrors({})
    submit(
      {
        salesInvoiceId: invoice.id,
        reason: values.reason,
        lines: chosen.map((line) => ({ salesInvoiceLineId: line.salesInvoiceLineId, quantity: Number(line.quantity), restock: line.restock })),
      },
      (note) => {
        toast.success(`Credit note saved: ${note.number}.`)
        onSaved(note)
      },
      (problem) => {
        if (problem.code !== 'return-exceeds-sold') return
        // Goods were returned meanwhile: say it on the line and read the invoice again so each line shows what can still be returned.
        const named = problem.lineIndex === undefined ? undefined : chosen[problem.lineIndex]
        if (named) setLineErrors({ [named.salesInvoiceLineId]: problem.detail ?? 'More than was sold and not yet returned.' })
        void onRefresh().then(() => setReread((n) => n + 1))
      },
    )
  })

  const disabled = create.isPending
  const lineMessage = (id: string, index: number) => errors.lines?.[index]?.quantity?.message ?? lineErrors[id]
  const shown = failure && !unknown && !(failure.code === 'return-exceeds-sold' && Object.keys(lineErrors).length > 0)

  return (
    <form noValidate aria-label="Credit note" onSubmit={(event) => void onSubmit(event)} aria-busy={disabled} className="grid max-w-4xl gap-4 rounded-lg border p-4">
      <h2 className="text-lg font-semibold">Return goods</h2>
      <p className="text-sm text-muted-foreground">
        The credit note is {invoice.invoiceType.toUpperCase()} as the invoice. Restocked goods go back to the batch they were sold from, and the amount the customer owes is reduced.
      </p>
      {lines.fields.map((field, index) => {
        const line = open[index]!
        return (
          <fieldset key={field.id} className="grid min-w-0 items-start gap-4 rounded-lg border p-4 sm:grid-cols-3">
            <legend className="px-1 font-medium">{line.itemName}</legend>
            <p className="text-sm">
              <span className="block text-muted-foreground">{batchLabel(line)}</span>
              Sold {formatQuantity(line.quantity)} {line.unitCode}, returned {formatQuantity(line.returnedQty)}
            </p>
            <FormField label={`Quantity to return (${line.unitCode})`} error={lineMessage(line.id, index)}>
              {(control) => <Input {...control} {...form.register(`lines.${index}.quantity`)} inputMode="decimal" maxLength={13} autoComplete="off" disabled={disabled} />}
            </FormField>
            <Controller
              control={form.control}
              name={`lines.${index}.restock`}
              render={({ field: restock }) => (
                <div className="flex items-center gap-2 sm:pt-8">
                  <Checkbox id={`${restockId}-${index}`} checked={restock.value} onCheckedChange={(value) => restock.onChange(value === true)} disabled={disabled} />
                  <Label htmlFor={`${restockId}-${index}`}>
                    Put back in stock<span className="sr-only"> ({line.itemName})</span>
                  </Label>
                </div>
              )}
            />
          </fieldset>
        )
      })}
      <FormField label="Reason" required error={errors.reason?.message}>
        {(control) => <Textarea {...control} {...form.register('reason')} maxLength={500} rows={2} disabled={disabled} />}
      </FormField>
      <p role="status" className="rounded-lg border bg-muted p-3 text-sm" aria-label="Tax reversal estimate">
        Estimate (the saved credit note shows the final figures): taxable {formatMoney(reversal.taxable)} + tax {formatMoney(reversal.tax)} = {formatMoney(reversal.total)}.
      </p>
      {(errors.lines?.root?.message ?? errors.lines?.message) && <FormError>{errors.lines?.root?.message ?? errors.lines?.message}</FormError>}
      {shown && <SaveProblem problem={failure} onReload={() => void onRefresh()} prefix="The credit note was not saved." />}
      {failure && unknown && <FormError>{writeMessage(failure)} The result is unknown: the credit note may have been saved. Check the invoice, or press Save credit note again without changes.</FormError>}
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="lg" disabled={disabled}>
          {disabled ? 'Saving…' : 'Save credit note'}
        </Button>
        <Button type="button" variant="outline" size="lg" onClick={onCancel} disabled={disabled}>
          Cancel
        </Button>
      </div>
    </form>
  )
}
