// UI-079: the open invoices of a customer with an amount to set against each; what is left of the receipt is the advance.
import { formatDay, formatMoney } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { Input } from '@/shared/ui/input'
import type { SalesInvoiceSummary } from './api'
import { allocateOldestFirst, allocationProblems, dueOf, toPaise, type Amounts } from './receipt-values'

export function InvoiceAllocationTable({
  invoices,
  limit,
  amounts,
  rowErrors,
  total,
  disabled,
  onChange,
}: {
  invoices: SalesInvoiceSummary[]
  /** Rupees that may be allocated: the receipt amount, or what the receipt has left. */
  limit: number
  amounts: Amounts
  rowErrors: Record<string, string>
  total?: string
  disabled?: boolean
  onChange: (next: Amounts) => void
}) {
  const remainder = (toPaise(limit) - allocationProblems(invoices, amounts, limit).sum) / 100
  return (
    <div className="grid gap-3">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h3 className="font-medium">Open invoices</h3>
        <Button type="button" variant="outline" disabled={disabled || invoices.length === 0 || !(limit > 0)} onClick={() => onChange(allocateOldestFirst(invoices, limit))}>
          Allocate oldest first
        </Button>
      </div>
      {invoices.length === 0 ? (
        <p className="text-muted-foreground">This customer has no open invoices.</p>
      ) : (
        // A scroll container without focusable content must itself be reachable (WCAG 2.1.1); here the inputs are focusable.
        <div className="overflow-x-auto rounded-lg border">
          <table aria-label="Open invoices" className="w-full text-right text-sm">
            <thead>
              <tr>
                {['Invoice', 'Due date', 'Outstanding', 'Amount (₹)'].map((heading) => (
                  <th key={heading} scope="col" className="p-2 first:text-left">
                    {heading}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {invoices.map((invoice) => (
                <tr key={invoice.id} className="border-t align-top">
                  <th scope="row" className="p-2 text-left font-normal">
                    {invoice.number}
                    <span className="block text-muted-foreground">{formatDay(invoice.invoiceDate)}</span>
                  </th>
                  <td className="p-2">{formatDay(dueOf(invoice))}</td>
                  <td className="p-2">{formatMoney(invoice.outstanding ?? 0)}</td>
                  <td className="p-2">
                    <Input
                      aria-label={`Amount for ${invoice.number}`}
                      aria-invalid={Boolean(rowErrors[invoice.id])}
                      aria-describedby={rowErrors[invoice.id] ? `alloc-${invoice.id}` : undefined}
                      className="ml-auto w-32 text-right"
                      inputMode="decimal"
                      maxLength={11}
                      autoComplete="off"
                      disabled={disabled}
                      value={amounts[invoice.id] ?? ''}
                      onChange={(event) => onChange({ ...amounts, [invoice.id]: event.target.value })}
                    />
                    {rowErrors[invoice.id] && (
                      <p id={`alloc-${invoice.id}`} className="mt-1 text-sm text-destructive">
                        {rowErrors[invoice.id]}
                      </p>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {total && <p className="text-sm text-destructive">{total}</p>}
      <p className="font-semibold">{remainder > 0 ? `Advance after saving: ${formatMoney(remainder)} (estimate)` : 'Nothing left over'}</p>
    </div>
  )
}
