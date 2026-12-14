// UI-068: receive goods against a purchase order.
import { useState } from 'react'
import { useParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormNotice } from '@/shared/ui/form'
import { TextLink } from '@/shared/ui/text-link'
import { useOrderQuery } from './api'
import { ReceiveForm } from './ReceiveForm'

export default function ReceiveGoodsPage() {
  const { purchaseOrderId = '' } = useParams()
  const order = useOrderQuery(purchaseOrderId)
  const back = `/purchasing/orders/${purchaseOrderId}`
  // Once shown, the form stays: after a lost answer the re-read order may be closed, and the retry must still be possible.
  const [opened, setOpened] = useState<string>()
  const receivable = order.data && (order.data.status === 'approved' || order.data.status === 'partly-received') && order.data.lines.some((line) => line.openQty > 0)
  if (receivable && opened !== purchaseOrderId) setOpened(purchaseOrderId)

  function content() {
    if (!order.data) {
      if (!order.isError) return <LoadingRows label="Loading purchase order" />
      return <ErrorWithRetry message={`The purchase order could not be loaded. ${writeMessage(problemOf(order.error))}`} onRetry={() => void order.refetch()} />
    }
    if (!receivable && opened !== purchaseOrderId) {
      return (
        <div className="grid gap-3">
          <FormNotice>Nothing can be received: only an approved order with an open quantity can.</FormNotice>
          <p>
            <TextLink to={back}>Back to the order</TextLink>
          </p>
        </div>
      )
    }
    return <ReceiveForm key={purchaseOrderId} order={order.data} onRefused={() => void order.refetch()} />
  }

  return (
    <>
      <PageHeader
        title="Receive goods"
        crumbs={[{ label: 'Home', to: '/' }, { label: 'Purchase orders', to: '/purchasing/orders' }, { label: order.data?.number ?? 'Purchase order', to: back }, { label: 'Receive goods' }]}
      />
      {content()}
    </>
  )
}
