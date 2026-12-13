// UI-066: a new purchase order, or one order: its view, with the form while a draft is edited.
import { useState } from 'react'
import { useParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useOrderQuery } from './api'
import { PurchaseOrderForm } from './PurchaseOrderForm'
import { PurchaseOrderView } from './PurchaseOrderView'

export default function PurchaseOrderPage() {
  const { purchaseOrderId } = useParams()
  const order = useOrderQuery(purchaseOrderId)
  const [editing, setEditing] = useState<string>()
  const title = !purchaseOrderId ? 'New purchase order' : (order.data?.number ?? 'Purchase order')

  function content() {
    if (!purchaseOrderId) return <PurchaseOrderForm key="new" />
    if (!order.data) {
      if (!order.isError) return <LoadingRows label="Loading purchase order" />
      return <ErrorWithRetry message={`The purchase order could not be loaded. ${writeMessage(problemOf(order.error))}`} onRetry={() => void order.refetch()} />
    }
    if (editing === purchaseOrderId) {
      return (
        <PurchaseOrderForm
          key={purchaseOrderId}
          order={order.data}
          onDone={() => setEditing(undefined)}
          refetch={async () => {
            const result = await order.refetch()
            return result.isError ? undefined : result.data
          }}
        />
      )
    }
    return <PurchaseOrderView key={purchaseOrderId} order={order.data} onEdit={() => setEditing(purchaseOrderId)} onReload={() => void order.refetch()} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Purchase orders', to: '/purchasing/orders' }, { label: title }]} />
      {content()}
    </>
  )
}
