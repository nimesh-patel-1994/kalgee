// UI-079: one customer payment with its allocations; the advance can be set against the customer's open invoices.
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
import { Badge } from '@/shared/ui/badge'
import { TextLink } from '@/shared/ui/text-link'
import { InvoiceAllocationTable } from './InvoiceAllocationTable'
import { allocationProblems, isUnknown, modeName, toAllocations, type Amounts } from './receipt-values'
import { useAllocateReceiptMutation, useOpenInvoicesQuery, useReceiptQuery, type CustomerReceipt, type ReceiptAllocationWrite } from './receipts-api'

function SettleFromAdvance({ receipt, customerId }: { receipt: CustomerReceipt; customerId: string }) {
  const invoices = useOpenInvoicesQuery(customerId)
  const allocate = useAllocateReceiptMutation(receipt.id)
  const submit = useCreateSubmit<ReceiptAllocationWrite[], CustomerReceipt>(allocate.mutate)
  const [amounts, setAmounts] = useState<Amounts>({})
  const [problems, setProblems] = useState<{ rows: Record<string, string>; total?: string }>({ rows: {} })
  const failure = allocate.error ? problemOf(allocate.error) : undefined
  const unknown = failure !== undefined && isUnknown(failure)

  function settle() {
    const check = allocationProblems(invoices.data ?? [], amounts, receipt.unallocatedAmount)
    setProblems(check)
    const allocations = toAllocations(amounts)
    if (!check.ok || allocations.length === 0) {
      if (check.ok) setProblems({ rows: {}, total: 'Enter an amount for at least one invoice.' })
      return
    }
    submit(
      allocations,
      () => {
        toast.success('Invoices settled from the advance.')
        setAmounts({})
      },
      (problem) => {
        if (problem.code === 'allocation-exceeds-outstanding') void invoices.refetch().then((fresh) => setProblems(allocationProblems(fresh.data ?? [], amounts, receipt.unallocatedAmount)))
      },
    )
  }

  if (invoices.isError) return <ErrorWithRetry message="The open invoices could not be loaded." onRetry={() => void invoices.refetch()} />
  if (!invoices.data) return <LoadingRows label="Loading the open invoices" />
  return (
    <section aria-label="Settle invoices from advance" className="grid max-w-3xl gap-3 rounded-lg border p-4">
      <h2 className="text-lg font-semibold">Settle invoices from advance</h2>
      <p className="text-sm text-muted-foreground">Advance available: {formatMoney(receipt.unallocatedAmount)}.</p>
      <InvoiceAllocationTable
        invoices={invoices.data}
        limit={receipt.unallocatedAmount}
        amounts={amounts}
        rowErrors={problems.rows}
        total={problems.total}
        disabled={allocate.isPending}
        onChange={(next) => {
          setAmounts(next)
          if (Object.keys(problems.rows).length > 0 || problems.total) setProblems(allocationProblems(invoices.data, next, receipt.unallocatedAmount))
        }}
      />
      {failure && !unknown && <SaveProblem problem={failure} onReload={() => void invoices.refetch()} prefix="The invoices were not settled." />}
      {failure && unknown && <FormError>{writeMessage(failure)} The result is unknown: check the allocations above, or press the button again without changes.</FormError>}
      <Button className="justify-self-start" disabled={allocate.isPending || invoices.data.length === 0} onClick={settle}>
        {allocate.isPending ? 'Saving…' : 'Settle invoices from advance'}
      </Button>
    </section>
  )
}

function ReceiptView({ receipt }: { receipt: CustomerReceipt }) {
  const canSettle = usePermission('customer_receipts', 'create')
  const canViewInvoices = usePermission('sales_invoices', 'view')
  const invoiceLink = (id: string, number: string) => (canViewInvoices ? <TextLink to={`/sales/invoices/${id}`}>{number}</TextLink> : number)
  const details: [string, React.ReactNode][] = [
    ['Customer', receipt.customerName ?? 'Cash customer'],
    ['Status', receipt.status === 'void' ? <Badge variant="destructive">Void</Badge> : undefined],
    ['Received on', formatDay(receipt.receivedOn)],
    ['Mode', modeName(receipt.mode)],
    ['Reference', receipt.reference],
    ['Note', receipt.note],
    // The automatic receipt of a cash bill names its bill.
    ['Cash bill', receipt.salesInvoiceId && receipt.allocations[0] ? invoiceLink(receipt.salesInvoiceId, receipt.allocations[0].salesInvoiceNumber) : undefined],
    ['Amount', formatMoney(receipt.amount)],
    ['Set against invoices', formatMoney(receipt.allocatedAmount)],
    ['Advance', formatMoney(receipt.unallocatedAmount)],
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
      {receipt.allocations.length === 0 ? (
        <p className="text-muted-foreground">Nothing is set against an invoice yet.</p>
      ) : (
        // The table scrolls on a narrow screen; it has links, so the keyboard reaches it.
        <div className="overflow-x-auto rounded-lg border">
          <table aria-label="Allocations" className="w-full text-right text-sm">
            <thead>
              <tr>
                {['Invoice', 'Amount', 'Set on'].map((heading) => (
                  <th key={heading} scope="col" className="p-2 first:text-left">
                    {heading}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {receipt.allocations.map((row) => (
                <tr key={`${row.salesInvoiceId}-${row.allocatedAt}`} className="border-t">
                  <th scope="row" className="p-2 text-left font-normal">
                    {invoiceLink(row.salesInvoiceId, row.salesInvoiceNumber)}
                  </th>
                  <td className="p-2">{formatMoney(row.amount)}</td>
                  <td className="p-2">{formatDateTime(row.allocatedAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {canSettle && receipt.status === 'active' && receipt.customerId && receipt.unallocatedAmount > 0 && <SettleFromAdvance key={receipt.allocations.length} receipt={receipt} customerId={receipt.customerId} />}
    </div>
  )
}

export default function ReceiptPage() {
  const { customerReceiptId = '' } = useParams()
  const receipt = useReceiptQuery(customerReceiptId)
  const title = receipt.data?.number ?? 'Customer payment'

  function content() {
    if (receipt.data) return <ReceiptView receipt={receipt.data} />
    if (!receipt.isError) return <LoadingRows label="Loading customer payment" />
    return <ErrorWithRetry message={`The customer payment could not be loaded. ${writeMessage(problemOf(receipt.error))}`} onRetry={() => void receipt.refetch()} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Customer payments', to: '/sales/receipts' }, { label: title }]} />
      {content()}
    </>
  )
}
