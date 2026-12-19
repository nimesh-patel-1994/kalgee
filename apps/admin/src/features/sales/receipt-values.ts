// UI-079: the rules of the receipt form and of the allocation rows. The server checks everything again.
import { formatMoney } from '@/shared/lib/format'
import { MODES, toPaise, type Amounts } from '@/features/purchasing/payment-values'
import type { SalesInvoiceSummary } from './api'
import type { ReceiptAllocationWrite } from './receipts-api'

export { MODES, isUnknown, rangeProblem, toPaise, type Amounts } from '@/features/purchasing/payment-values'

export const modeName = (mode: string) => MODES.find(([value]) => value === mode)?.[1] ?? mode

const AMOUNT = /^[0-9]{1,8}(\.[0-9]{1,2})?$/
const rupees = (paise: number) => (paise / 100).toFixed(2).replace(/\.00$/, '')
/** What an open invoice still owes; an open invoice always has it. */
const owed = (invoice: SalesInvoiceSummary) => invoice.outstanding ?? 0

/** The due date; an invoice without one is due on its own date. */
export const dueOf = (invoice: SalesInvoiceSummary) => invoice.dueDate ?? invoice.invoiceDate

const oldestFirst = (a: SalesInvoiceSummary, b: SalesInvoiceSummary) => dueOf(a).localeCompare(dueOf(b)) || a.invoiceDate.localeCompare(b.invoiceDate) || a.number.localeCompare(b.number)

/** Fills the invoices from the oldest due date on, each up to its outstanding, until `limit` (rupees) is used. */
export function allocateOldestFirst(invoices: SalesInvoiceSummary[], limit: number): Amounts {
  let left = toPaise(limit)
  const amounts: Amounts = {}
  for (const invoice of [...invoices].sort(oldestFirst)) {
    const part = Math.min(left, toPaise(owed(invoice)))
    if (part > 0) amounts[invoice.id] = rupees(part)
    left -= part
  }
  return amounts
}

/** The entered rows as the request wants them (zero and empty rows are left out). */
export const toAllocations = (amounts: Amounts): ReceiptAllocationWrite[] =>
  Object.entries(amounts)
    .filter(([, value]) => toPaise(value) > 0)
    .map(([salesInvoiceId, value]) => ({ salesInvoiceId, amount: Number(value) }))

/** Row messages and the one for the total; both empty when the entry is fine. The server checks again. */
export function allocationProblems(invoices: SalesInvoiceSummary[], amounts: Amounts, limit: number) {
  const rows: Record<string, string> = {}
  let sum = 0
  for (const invoice of invoices) {
    const value = (amounts[invoice.id] ?? '').trim()
    if (value === '') continue
    if (!AMOUNT.test(value)) rows[invoice.id] = 'Enter an amount with at most 2 decimals.'
    else if (toPaise(value) > toPaise(owed(invoice))) rows[invoice.id] = `More than the invoice still owes (${formatMoney(owed(invoice))}).`
    else sum += toPaise(value)
  }
  const total = sum > toPaise(limit) ? `The amounts add up to more than ${formatMoney(limit)}.` : undefined
  return { rows, total, sum, ok: Object.keys(rows).length === 0 && !total }
}
