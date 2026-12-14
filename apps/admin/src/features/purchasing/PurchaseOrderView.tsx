// UI-066: one purchase order: header, lines and the actions its status and the user's permissions allow.
import { useState } from 'react'
import { Link } from 'react-router'
import { toast } from 'sonner'
import type { AppProblem } from '@/api/problem'
import { useMyPermissionsQuery } from '@/features/access/api'
import { writeMessage } from '@/features/access/messages'
import { isAllowed, usePermission } from '@/features/access/permissions'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { ConfirmButton } from '@/shared/confirm-button'
import { formatDay, formatMoney, formatQuantity } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { FormError, FormNotice } from '@/shared/ui/form'
import { useApproveOrderMutation, useCancelOrderMutation, useSubmitOrderMutation, type OrderDecision, type PurchaseOrder } from './api'
import { OrderReceipts } from './OrderReceipts'
import { OrderStatusBadge } from './OrderStatusBadge'
import { RejectOrderDialog } from './RejectOrderDialog'

const DECIDED = 'This order has already been decided by someone else. It has been reloaded.'

export function PurchaseOrderView({ order, onEdit, onReload }: { order: PurchaseOrder; onEdit: () => void; onReload: () => void }) {
  const canEdit = usePermission('purchase_orders', 'edit')
  const mine = useMyPermissionsQuery().data
  const companyAdmin = mine ? isAllowed(mine, 'company-setup') : false
  const canReceive = usePermission('goods_receipts', 'create')
  const submit = useSubmitOrderMutation()
  const approve = useApproveOrderMutation()
  const cancel = useCancelOrderMutation()
  const submitKeyed = useCreateSubmit<OrderDecision, PurchaseOrder>(submit.mutate)
  const approveKeyed = useCreateSubmit(approve.mutate)
  const [rejecting, setRejecting] = useState(false)
  const [message, setMessage] = useState<string>()
  const pending = submit.isPending || approve.isPending || cancel.isPending
  const waiting = order.status === 'draft' && order.approval === 'pending'
  const editable = order.status === 'draft' && order.approval !== 'pending'
  const cancellable = editable || (order.status === 'approved' && order.lines.every((line) => line.receivedQty === 0))
  const body = { purchaseOrderId: order.id, version: order.version }
  const inter = order.supplyType === 'inter-state'

  const failed = (problem: AppProblem) => {
    if (problem.code === 'approval-already-decided') {
      setMessage(DECIDED)
      onReload()
    } else if (problem.code === 'conflict-version') {
      setMessage('This order was changed by someone else. It has been reloaded.')
      onReload()
    } else toast.error(writeMessage(problem))
  }
  const run = (action: () => void) => {
    setMessage(undefined)
    action()
  }

  const details: [string, string | null | undefined][] = [
    ['Supplier', order.supplierName],
    ['Order date', formatDay(order.orderDate)],
    ['Expected', order.expectedDate ? formatDay(order.expectedDate) : 'Not set'],
    ['Supply', inter ? 'Inter-state (IGST)' : 'Intra-state (CGST and SGST)'],
    ['Requested by', order.requestedByName],
    ['Notes', order.notes],
  ]

  return (
    <div className="grid gap-4">
      <p>
        <OrderStatusBadge order={order} />
      </p>
      {order.status === 'draft' && order.approval === 'rejected' && <FormError>Rejected: {order.rejectionNote}</FormError>}
      {waiting && <FormNotice>Waiting for the Company Admin to approve or reject it.</FormNotice>}
      {message && <FormError>{message}</FormError>}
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
      {/* A scroll container without focusable content must itself be reachable (WCAG 2.1.1). */}
      {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex */}
      <div className="overflow-x-auto rounded-lg border" tabIndex={0} role="region" aria-label="Order lines">
        <table aria-label="Lines" className="w-full text-right text-sm">
          <thead>
            <tr>
              {['Item', 'Ordered', 'Received', 'Billed', 'Open', 'Rate', 'Taxable', ...(inter ? ['IGST'] : ['CGST', 'SGST'])].map((heading) => (
                <th key={heading} scope="col" className="p-2 first:text-left">
                  {heading}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {order.lines.map((line) => (
              <tr key={line.id} className="border-t">
                <th scope="row" className="p-2 text-left font-normal">{line.itemName}</th>
                <td className="p-2">
                  {formatQuantity(line.quantity)} {line.unitCode}
                </td>
                <td className="p-2">{formatQuantity(line.receivedQty)}</td>
                <td className="p-2">{formatQuantity(line.billedQty)}</td>
                <td className="p-2">{formatQuantity(line.openQty)}</td>
                <td className="p-2">{formatMoney(line.rate)}</td>
                <td className="p-2">{formatMoney(line.taxable)}</td>
                {(inter ? [line.tax.igstAmount] : [line.tax.cgstAmount, line.tax.sgstAmount]).map((amount, index) => (
                  <td key={index} className="p-2">{formatMoney(amount)}</td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="text-right">
        Subtotal {formatMoney(order.subtotal)}, tax {formatMoney(order.taxTotal)}, <strong>total {formatMoney(order.grandTotal)}</strong>
      </p>
      <div className="flex flex-wrap gap-2">
        {editable && canEdit && (
          <>
            <Button
              type="button"
              disabled={pending}
              onClick={() =>
                run(() =>
                  // 200 approved at once; 202 leaves it a draft with the approval pending.
                  submitKeyed(body, (saved) => toast.success(saved.approval === 'pending' ? 'Sent for approval; the Company Admin decides.' : 'Approved.'), failed),
                )
              }
            >
              {submit.isPending ? 'Submitting…' : 'Submit'}
            </Button>
            <Button type="button" variant="outline" disabled={pending} onClick={onEdit}>
              Edit
            </Button>
          </>
        )}
        {waiting && companyAdmin && (
          <>
            <ConfirmButton
              label="Approve"
              title="Approve this purchase order?"
              description={`${order.number}, ${order.supplierName}, total ${formatMoney(order.grandTotal)}.`}
              confirmLabel="Approve"
              disabled={pending}
              onConfirm={() => run(() => approveKeyed(body, () => toast.success('Approved.'), failed))}
            />
            <Button type="button" variant="outline" disabled={pending} onClick={() => run(() => setRejecting(true))}>
              Reject
            </Button>
          </>
        )}
        {canReceive && (order.status === 'approved' || order.status === 'partly-received') && (
          <Button asChild>
            <Link to={`/purchasing/orders/${order.id}/receive`}>Receive goods</Link>
          </Button>
        )}
        {cancellable && canEdit && (
          <ConfirmButton
            label="Cancel order"
            title="Cancel this purchase order?"
            description="It is kept in the list as cancelled and cannot be used again."
            confirmLabel="Cancel order"
            destructive
            disabled={pending}
            onConfirm={() => run(() => cancel.mutate(body, { onSuccess: () => toast.success('Purchase order cancelled.'), onError: (cause) => failed(problemOf(cause)) }))}
          />
        )}
      </div>
      <OrderReceipts purchaseOrderId={order.id} />
      {rejecting && (
        <RejectOrderDialog
          order={order}
          onClose={() => setRejecting(false)}
          onDecided={() => {
            setRejecting(false)
            setMessage(DECIDED)
            onReload()
          }}
        />
      )}
    </div>
  )
}
