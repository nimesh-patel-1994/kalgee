// UI-070: returns goods to the supplier against one bill. Quantities are checked against what the bill still allows; the tax reversal is an estimate.
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useState } from 'react'
import { useFieldArray, useForm, useWatch } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { formatMoney, formatQuantity } from '@/shared/lib/format'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Textarea } from '@/shared/ui/textarea'
import type { PurchaseBill } from './bill-api'
import { useCreateDebitNoteMutation, type DebitNote, type DebitNoteCreate } from './payables-api'
import { isUnknown } from './payment-values'

type BillLine = PurchaseBill['lines'][number]

const QUANTITY = /^[0-9]{1,9}(\.[0-9]{1,3})?$/
/** What is left to return on a bill line. */
const returnable = (line: BillLine) => Math.round((line.quantity - line.returnedQty) * 1000) / 1000

/** Each quantity must fit what the bill still allows, and at least one line must be returned. */
const schemaFor = (open: BillLine[]) =>
  z.object({
    reason: z.string().trim().min(3, 'Give a reason of at least 3 characters.').max(500, 'Use up to 500 characters.'),
    lines: z
      .array(z.object({ purchaseBillLineId: z.string(), quantity: z.string().trim() }))
      .superRefine((lines, context) => {
        let any = false
        for (const [index, { quantity }] of lines.entries()) {
          if (quantity === '' || Number(quantity) === 0) continue
          any = true
          const left = returnable(open[index])
          if (!QUANTITY.test(quantity)) context.addIssue({ code: 'custom', path: [index, 'quantity'], message: 'Enter a quantity with at most 3 decimals.' })
          else if (Number(quantity) > left) context.addIssue({ code: 'custom', path: [index, 'quantity'], message: `Only ${formatQuantity(left)} ${open[index].unitCode} can still be returned.` })
        }
        if (!any) context.addIssue({ code: 'custom', message: 'Enter a quantity for at least one line.' })
      }),
  })
type Values = z.infer<ReturnType<typeof schemaFor>>

/** Tax of the entered quantities at the bill's stored rates: an estimate, the server posts its own figures. */
function estimate(lines: BillLine[], entered: Values['lines']) {
  let taxable = 0
  let tax = 0
  for (const [index, line] of lines.entries()) {
    const quantity = Number(entered[index]?.quantity)
    if (!QUANTITY.test(entered[index]?.quantity ?? '') || !(quantity > 0)) continue
    // Whole paise per line, so no sum is a float.
    const value = Math.round(quantity * line.netRate * 100)
    const rate = line.tax.cgstRate + line.tax.sgstRate + line.tax.igstRate
    taxable += value
    tax += Math.round((value * rate) / 100)
  }
  return { taxable: taxable / 100, tax: tax / 100, total: (taxable + tax) / 100 }
}

export function DebitNoteForm({ bill, onSaved, onCancel, onRefresh }: { bill: PurchaseBill; onSaved: (note: DebitNote) => void; onCancel: () => void; onRefresh: () => Promise<unknown> }) {
  const create = useCreateDebitNoteMutation()
  const submit = useCreateSubmit<DebitNoteCreate, DebitNote>(create.mutate)
  // The lines are fixed when the form opens; their figures follow the bill when it is read again.
  const [openIds] = useState(() => bill.lines.filter((line) => returnable(line) > 0).map((line) => line.id))
  const open = openIds.map((id) => bill.lines.find((line) => line.id === id)!)
  const [reread, setReread] = useState(0)
  const form = useForm<Values>({
    resolver: zodResolver(schemaFor(open)),
    mode: 'onTouched',
    defaultValues: { reason: '', lines: open.map((line) => ({ purchaseBillLineId: line.id, quantity: '' })) },
  })
  const { errors } = form.formState
  const lines = useFieldArray({ control: form.control, name: 'lines' })
  const entered = useWatch({ control: form.control, name: 'lines' })
  const [lineErrors, setLineErrors] = useState<Record<string, string>>({})
  const failure = create.error ? problemOf(create.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)
  const reversal = estimate(open, entered)

  // After a refused return the bill is read again; check the entered quantities against what it now allows.
  useEffect(() => {
    if (reread > 0) void form.trigger('lines')
  }, [reread, bill, form])

  const onSubmit = form.handleSubmit((values) => {
    const chosen = values.lines.filter((line) => line.quantity !== '' && Number(line.quantity) !== 0)
    setLineErrors({})
    submit(
      { purchaseBillId: bill.id, reason: values.reason, lines: chosen.map((line) => ({ purchaseBillLineId: line.purchaseBillLineId, quantity: Number(line.quantity) })) },
      (note) => {
        toast.success(`Debit note saved: ${note.number}.`)
        onSaved(note)
      },
      (problem) => {
        // The stock of that lot or batch is short: say it on the line whose item it is.
        // shortcut(UI-070): matched by item name, the problem carries no line id; upgrade when the contract names the bill line.
        const { shortage } = problem
        if (problem.code === 'return-exceeds-billed') {
          // Goods were returned meanwhile: read the bill again so each line shows what can still be returned.
          void onRefresh().then(() => setReread((n) => n + 1))
        }
        if (problem.code === 'insufficient-stock' && shortage) {
          const short: Record<string, string> = {}
          for (const line of chosen) {
            const billLine = open.find((l) => l.id === line.purchaseBillLineId)!
            if (billLine.itemName === shortage.itemName) short[billLine.id] = `Only ${formatQuantity(shortage.available)} ${shortage.unitCode || billLine.unitCode} left in ${billLine.holdingNumber ? `lot or batch ${billLine.holdingNumber}` : 'its lot or batch'}.`
          }
          setLineErrors(short)
        }
      },
    )
  })

  const disabled = create.isPending
  const lineMessage = (id: string, index: number) => lineErrors[id] ?? errors.lines?.[index]?.quantity?.message
  const shown = failure && !unknown && !(failure.code === 'insufficient-stock' && Object.keys(lineErrors).length > 0)

  return (
    <form noValidate aria-label="Debit note" onSubmit={(event) => void onSubmit(event)} aria-busy={disabled} className="grid max-w-4xl gap-4 rounded-lg border p-4">
      <h2 className="text-lg font-semibold">Return goods</h2>
      <p className="text-sm text-muted-foreground">Stock leaves the lot or batch of the bill line, and the amount owed to the supplier is reduced.</p>
      {lines.fields.map((field, index) => {
        const line = open[index]
        return (
          <fieldset key={field.id} className="grid min-w-0 items-start gap-4 rounded-lg border p-4 sm:grid-cols-3">
            <legend className="px-1 font-medium">{line.itemName}</legend>
            <p className="text-sm">
              <span className="block text-muted-foreground">{line.holdingNumber ? `Lot or batch ${line.holdingNumber}` : 'Lot or batch'}</span>
              Billed {formatQuantity(line.quantity)} {line.unitCode}, returned {formatQuantity(line.returnedQty)}
            </p>
            <FormField label={`Quantity to return (${line.unitCode})`} error={lineMessage(line.id, index)} className="sm:col-span-2">
              {(control) => <Input {...control} {...form.register(`lines.${index}.quantity`)} inputMode="decimal" maxLength={13} autoComplete="off" disabled={disabled} />}
            </FormField>
          </fieldset>
        )
      })}
      <FormField label="Reason" required error={errors.reason?.message}>
        {(control) => <Textarea {...control} {...form.register('reason')} maxLength={500} rows={2} disabled={disabled} />}
      </FormField>
      <p role="status" className="rounded-lg border bg-muted p-3 text-sm" aria-label="Tax reversal estimate">
        Estimate (the saved debit note shows the final figures): taxable {formatMoney(reversal.taxable)} + tax {formatMoney(reversal.tax)} = {formatMoney(reversal.total)}.
      </p>
      {(errors.lines?.root?.message ?? errors.lines?.message) && <FormError>{errors.lines?.root?.message ?? errors.lines?.message}</FormError>}
      {shown && <SaveProblem problem={failure} onReload={() => void onRefresh()} prefix="The debit note was not saved." />}
      {failure && unknown && <FormError>{writeMessage(failure)} The result is unknown: the debit note may have been saved. Check the bill, or press Save debit note again without changes.</FormError>}
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="lg" disabled={disabled}>
          {disabled ? 'Saving…' : 'Save debit note'}
        </Button>
        <Button type="button" variant="outline" size="lg" onClick={onCancel} disabled={disabled}>
          Cancel
        </Button>
      </div>
    </form>
  )
}
