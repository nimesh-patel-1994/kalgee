// UI-071: one payment with its allocations; the advance can be set against the supplier's open bills.
import { useState } from 'react'
import { useParams } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { formatDateTime, formatDay, formatMoney } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { SaveProblem } from '@/shared/save-problem'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { TextLink } from '@/shared/ui/text-link'
import { AllocationTable } from './AllocationTable'
import { MODES, allocationProblems, isUnknown, toAllocations, type Amounts } from './payment-values'
import { useAllocatePaymentMutation, useOpenBillsQuery, useSupplierPaymentQuery, type AllocationWrite, type SupplierPayment } from './payables-api'

function SettleFromAdvance({ payment }: { payment: SupplierPayment }) {
  const bills = useOpenBillsQuery(payment.supplierId)
  const allocate = useAllocatePaymentMutation(payment.id)
  const submit = useCreateSubmit<AllocationWrite[], SupplierPayment>(allocate.mutate)
  const [amounts, setAmounts] = useState<Amounts>({})
  const [problems, setProblems] = useState<{ rows: Record<string, string>; total?: string }>({ rows: {} })
  const failure = allocate.error ? problemOf(allocate.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)

  function settle() {
    const check = allocationProblems(bills.data ?? [], amounts, payment.unallocatedAmount)
    setProblems(check)
    const allocations = toAllocations(amounts)
    if (!check.ok || allocations.length === 0) {
      if (check.ok) setProblems({ rows: {}, total: 'Enter an amount for at least one bill.' })
      return
    }
    submit(
      allocations,
      () => {
        toast.success('Bills settled from the advance.')
        setAmounts({})
      },
      (problem) => {
        if (problem.code === 'allocation-exceeds-outstanding') void bills.refetch().then((fresh) => setProblems(allocationProblems(fresh.data ?? [], amounts, payment.unallocatedAmount)))
      },
    )
  }

  if (bills.isError) return <ErrorWithRetry message="The open bills could not be loaded." onRetry={() => void bills.refetch()} />
  if (!bills.data) return <LoadingRows label="Loading the open bills" />
  return (
    <section aria-label="Settle bills from advance" className="grid max-w-3xl gap-3 rounded-lg border p-4">
      <h2 className="text-lg font-semibold">Settle bills from advance</h2>
      <p className="text-sm text-muted-foreground">Advance available: {formatMoney(payment.unallocatedAmount)}.</p>
      <AllocationTable bills={bills.data} limit={payment.unallocatedAmount} amounts={amounts} rowErrors={problems.rows} total={problems.total} disabled={allocate.isPending} onChange={(next) => {
          setAmounts(next)
          if (Object.keys(problems.rows).length > 0 || problems.total) setProblems(allocationProblems(bills.data, next, payment.unallocatedAmount))
        }}
      />
      {failure && !unknown && <SaveProblem problem={failure} onReload={() => void bills.refetch()} prefix="The bills were not settled." />}
      {failure && unknown && <FormError>{writeMessage(failure)} The result is unknown: check the allocations above, or press the button again without changes.</FormError>}
      <Button className="justify-self-start" disabled={allocate.isPending || bills.data.length === 0} onClick={settle}>
        {allocate.isPending ? 'Saving…' : 'Settle bills from advance'}
      </Button>
    </section>
  )
}

function PaymentView({ payment }: { payment: SupplierPayment }) {
  const canSettle = usePermission('supplier_payments', 'create')
  const canViewBills = usePermission('purchase_bills', 'view')
  const details: [string, React.ReactNode][] = [
    ['Supplier', payment.supplierName],
    ['Paid on', formatDay(payment.paidOn)],
    ['Mode', MODES.find(([value]) => value === payment.mode)?.[1]],
    ['Reference', payment.reference],
    ['Note', payment.note],
    ['Amount', formatMoney(payment.amount)],
    ['Set against bills', formatMoney(payment.allocatedAmount)],
    ['Advance', formatMoney(payment.unallocatedAmount)],
  ]
  return (
    <div className="grid gap-4">
      <dl className="grid gap-x-6 gap-y-2 sm:grid-cols-[auto_1fr]">
        {details.map(
          ([term, value]) =>
            value && (
              <div key={term} className="contents">
                <dt className="text-muted-foreground">{term}</dt>
                <dd>{value}</dd>
              </div>
            ),
        )}
      </dl>
      <h2 className="text-lg font-semibold">Allocations</h2>
      {payment.allocations.length === 0 ? (
        <p className="text-muted-foreground">Nothing is set against a bill yet.</p>
      ) : (
        // The table scrolls on a narrow screen; it has links, so the keyboard reaches it.
        <div className="overflow-x-auto rounded-lg border">
          <table aria-label="Allocations" className="w-full text-right text-sm">
            <thead>
              <tr>
                {['Bill', 'Amount', 'Set on'].map((heading) => (
                  <th key={heading} scope="col" className="p-2 first:text-left">
                    {heading}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {payment.allocations.map((row) => (
                <tr key={`${row.purchaseBillId}-${row.allocatedAt}`} className="border-t">
                  <th scope="row" className="p-2 text-left font-normal">
                    {canViewBills ? <TextLink to={`/purchasing/bills/${row.purchaseBillId}`}>{row.purchaseBillNumber}</TextLink> : row.purchaseBillNumber}
                  </th>
                  <td className="p-2">{formatMoney(row.amount)}</td>
                  <td className="p-2">{formatDateTime(row.allocatedAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {canSettle && payment.unallocatedAmount > 0 && <SettleFromAdvance key={payment.allocations.length} payment={payment} />}
    </div>
  )
}

export default function SupplierPaymentPage() {
  const { supplierPaymentId = '' } = useParams()
  const payment = useSupplierPaymentQuery(supplierPaymentId)
  const title = payment.data?.number ?? 'Supplier payment'

  function content() {
    if (payment.data) return <PaymentView payment={payment.data} />
    if (!payment.isError) return <LoadingRows label="Loading supplier payment" />
    return <ErrorWithRetry message={`The supplier payment could not be loaded. ${writeMessage(problemOf(payment.error))}`} onRetry={() => void payment.refetch()} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Supplier payments', to: '/purchasing/payments' }, { label: title }]} />
      {content()}
    </>
  )
}
