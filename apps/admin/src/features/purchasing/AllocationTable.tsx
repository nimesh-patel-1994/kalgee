// UI-071: the open bills of a supplier with an amount to set against each; what is left of the payment is the advance.
import { formatDay, formatMoney } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { Input } from '@/shared/ui/input'
import type { PurchaseBillSummary } from './bill-api'
import { allocateOldestFirst, allocationProblems, toPaise, type Amounts } from './payment-values'

export function AllocationTable({
  bills,
  limit,
  amounts,
  rowErrors,
  total,
  disabled,
  onChange,
}: {
  bills: PurchaseBillSummary[]
  /** Rupees that may be allocated: the payment amount, or what the payment has left. */
  limit: number
  amounts: Amounts
  rowErrors: Record<string, string>
  total?: string
  disabled?: boolean
  onChange: (next: Amounts) => void
}) {
  const remainder = (toPaise(limit) - allocationProblems(bills, amounts, limit).sum) / 100
  return (
    <div className="grid gap-3">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h3 className="font-medium">Open bills</h3>
        <Button type="button" variant="outline" disabled={disabled || bills.length === 0 || !(limit > 0)} onClick={() => onChange(allocateOldestFirst(bills, limit))}>
          Allocate oldest first
        </Button>
      </div>
      {bills.length === 0 ? (
        <p className="text-muted-foreground">This supplier has no open bills.</p>
      ) : (
        // A scroll container without focusable content must itself be reachable (WCAG 2.1.1); here the inputs are focusable.
        <div className="overflow-x-auto rounded-lg border">
          <table aria-label="Open bills" className="w-full text-right text-sm">
            <thead>
              <tr>
                {['Bill', 'Due date', 'Outstanding', 'Amount (₹)'].map((heading) => (
                  <th key={heading} scope="col" className="p-2 first:text-left">
                    {heading}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {bills.map((bill) => (
                <tr key={bill.id} className="border-t align-top">
                  <th scope="row" className="p-2 text-left font-normal">
                    {bill.number}
                    <span className="block text-muted-foreground">{bill.supplierBillNumber}</span>
                  </th>
                  <td className="p-2">{formatDay(bill.dueDate)}</td>
                  <td className="p-2">{formatMoney(bill.outstanding)}</td>
                  <td className="p-2">
                    <Input
                      aria-label={`Amount for ${bill.number}`}
                      aria-invalid={Boolean(rowErrors[bill.id])}
                      aria-describedby={rowErrors[bill.id] ? `alloc-${bill.id}` : undefined}
                      className="ml-auto w-32 text-right"
                      inputMode="decimal"
                      maxLength={11}
                      autoComplete="off"
                      disabled={disabled}
                      value={amounts[bill.id] ?? ''}
                      onChange={(event) => onChange({ ...amounts, [bill.id]: event.target.value })}
                    />
                    {rowErrors[bill.id] && (
                      <p id={`alloc-${bill.id}`} className="mt-1 text-sm text-destructive">
                        {rowErrors[bill.id]}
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
