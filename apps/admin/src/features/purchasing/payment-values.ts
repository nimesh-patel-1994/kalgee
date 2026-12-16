// UI-071: the rules of the payment form and of the allocation rows. The server checks everything again.
import type { AppProblem } from '@/api/problem'
import { formatMoney } from '@/shared/lib/format'
import type { PurchaseBillSummary } from './bill-api'
import type { AllocationWrite, PaymentMode } from './payables-api'

export const MODES: [PaymentMode, string][] = [
  ['cash', 'Cash'],
  ['upi', 'UPI'],
  ['card', 'Card'],
  ['bank', 'Bank'],
  ['cheque', 'Cheque'],
]

/** Only a 4xx is a refusal; "in progress" means an earlier send is still running. */
export const isUnknown = ({ status, code }: AppProblem) => status < 400 || status >= 500 || code === 'idempotency-in-progress'

export type Amounts = Record<string, string>

const AMOUNT = /^[0-9]{1,8}(\.[0-9]{1,2})?$/
/** Whole paise, so no sum is ever a float. */
export const toPaise = (value: string | number) => Math.round(Number(value) * 100)
const rupees = (paise: number) => (paise / 100).toFixed(2).replace(/\.00$/, '')

const oldestFirst = (a: PurchaseBillSummary, b: PurchaseBillSummary) => a.dueDate.localeCompare(b.dueDate) || a.billDate.localeCompare(b.billDate) || a.number.localeCompare(b.number)

/** Fills the bills from the oldest due date on, each up to its outstanding, until `limit` (rupees) is used. */
export function allocateOldestFirst(bills: PurchaseBillSummary[], limit: number): Amounts {
  let left = toPaise(limit)
  const amounts: Amounts = {}
  for (const bill of [...bills].sort(oldestFirst)) {
    const part = Math.min(left, toPaise(bill.outstanding))
    if (part > 0) amounts[bill.id] = rupees(part)
    left -= part
  }
  return amounts
}

/** The entered rows as the request wants them (zero and empty rows are left out). */
export const toAllocations = (amounts: Amounts): AllocationWrite[] =>
  Object.entries(amounts)
    .filter(([, value]) => toPaise(value) > 0)
    .map(([purchaseBillId, value]) => ({ purchaseBillId, amount: Number(value) }))

/** Row messages and the one for the total; both empty when the entry is fine. The server checks again. */
export function allocationProblems(bills: PurchaseBillSummary[], amounts: Amounts, limit: number) {
  const rows: Record<string, string> = {}
  let sum = 0
  for (const bill of bills) {
    const value = (amounts[bill.id] ?? '').trim()
    if (value === '') continue
    if (!AMOUNT.test(value)) rows[bill.id] = 'Enter an amount with at most 2 decimals.'
    else if (toPaise(value) > toPaise(bill.outstanding)) rows[bill.id] = `More than the bill still owes (${formatMoney(bill.outstanding)}).`
    else sum += toPaise(value)
  }
  const total = sum > toPaise(limit) ? `The amounts add up to more than ${formatMoney(limit)}.` : undefined
  return { rows, total, sum, ok: Object.keys(rows).length === 0 && !total }
}


const MAX_DAYS = 366
const DAY_MS = 86_400_000

/** The message for a range the server would refuse; none when it is fine. */
export function rangeProblem(from: string, to: string) {
  if (!from || !to) return 'Enter both dates.'
  if (from > to) return 'The start date is after the end date.'
  if ((Date.parse(to) - Date.parse(from)) / DAY_MS > MAX_DAYS - 1) return `Choose a range of at most ${MAX_DAYS} days.`
  return undefined
}

