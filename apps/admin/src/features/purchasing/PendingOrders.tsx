// UI-067: the "Purchase orders" tab of the approval inbox: the orders that wait for the Company Admin.
import { useRef, useState } from 'react'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { ConfirmButton } from '@/shared/confirm-button'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatMoney } from '@/shared/lib/format'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { TextLink } from '@/shared/ui/text-link'
import { useApproveOrderMutation, useOrdersQuery, type PurchaseOrderSummary } from './api'
import { RejectOrderDialog } from './RejectOrderDialog'

const DECIDED = 'This order has already been decided by someone else. The list has been reloaded.'

export function PendingOrders() {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useOrdersQuery({ ...toPageParams(pagination), approval: 'pending' })
  const approve = useApproveOrderMutation()
  const approveKeyed = useCreateSubmit(approve.mutate)
  const [rejecting, setRejecting] = useState<PurchaseOrderSummary>()
  const [message, setMessage] = useState<string>()
  const results = useRef<HTMLElement>(null)
  const total = list.data?.totalCount ?? 0

  const decided = () => {
    setMessage(DECIDED)
    void list.refetch()
  }

  const onApprove = (order: PurchaseOrderSummary) => {
    setMessage(undefined)
    approveKeyed(
      { purchaseOrderId: order.id, version: order.version },
      () => toast.success(`Approved: ${order.number}.`),
      (problem) => (problem.code === 'approval-already-decided' ? decided() : setMessage(writeMessage(problem))),
    )
  }

  const columns: Columns<PurchaseOrderSummary> = [
    { id: 'number', header: 'Number', cell: ({ row }) => <TextLink to={`/purchasing/orders/${row.original.id}`}>{row.original.number}</TextLink> },
    { id: 'supplier', header: 'Supplier', cell: ({ row }) => row.original.supplierName },
    { id: 'total', header: 'Total', cell: ({ row }) => formatMoney(row.original.grandTotal) },
    {
      id: 'actions',
      header: () => <span className="sr-only">Actions</span>,
      cell: ({ row: { original } }) => (
        <div className="flex flex-wrap gap-2">
          <ConfirmButton
            label="Approve"
            accessibleLabel={`Approve ${original.number}`}
            title="Approve this purchase order?"
            description={`${original.number}, ${original.supplierName}, total ${formatMoney(original.grandTotal)}.`}
            confirmLabel="Approve"
            disabled={approve.isPending}
            focusAfterClose={results}
            onConfirm={() => onApprove(original)}
          />
          <Button type="button" variant="outline" aria-label={`Reject ${original.number}`} disabled={approve.isPending} onClick={() => setRejecting(original)}>
            Reject
          </Button>
        </div>
      ),
    },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading purchase orders" />
    if (!list.data) return <ErrorWithRetry message={`The purchase orders could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (total === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No purchase order waits for your approval.</p>
    return <DataTable label="Purchase orders to approve" columns={columns} rows={list.data.items} totalCount={total} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      {message && <FormError className="mb-4">{message}</FormError>}
      <section ref={results} tabIndex={-1} aria-label="Purchase order approvals" className="rounded-lg focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none">
        {content()}
      </section>
      {rejecting && (
        <RejectOrderDialog
          order={rejecting}
          onClose={() => setRejecting(undefined)}
          onDecided={() => {
            setRejecting(undefined)
            decided()
          }}
        />
      )}
    </>
  )
}
