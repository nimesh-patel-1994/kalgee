// UI-068: the goods receipts of one purchase order, on its view.
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { formatDay } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { TextLink } from '@/shared/ui/text-link'
import { useReceiptsQuery } from './api'

export function OrderReceipts({ purchaseOrderId }: { purchaseOrderId: string }) {
  const canView = usePermission('goods_receipts', 'view')
  // shortcut(UI-068): one page of 100; a purchase order has a handful of receipts.
  const list = useReceiptsQuery({ purchaseOrderId, page: 1, pageSize: 100 }, canView)
  if (!canView) return null

  function content() {
    if (list.isPending) return <LoadingRows label="Loading goods receipts" />
    if (!list.data) return <ErrorWithRetry message={`The goods receipts could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.items.length === 0) return <p className="text-muted-foreground">Nothing received yet.</p>
    return (
      <ul className="grid gap-1">
        {list.data.items.map((receipt) => (
          <li key={receipt.id}>
            <TextLink to={`/purchasing/receipts/${receipt.id}`}>{receipt.number}</TextLink>, {formatDay(receipt.receivedOn)}
          </li>
        ))}
      </ul>
    )
  }

  return (
    <section aria-label="Goods receipts" className="grid gap-2">
      <h2 className="text-lg font-semibold">Goods receipts</h2>
      {content()}
    </section>
  )
}
