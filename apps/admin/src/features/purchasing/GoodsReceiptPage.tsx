// UI-068: one goods receipt: header, lines with holding numbers and costs, delivery photos.
import { Link, useParams } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { formatDay, formatMoney, formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { TextLink } from '@/shared/ui/text-link'
import { useAddReceiptPhotosMutation, useReceiptQuery, type GoodsReceipt } from './api'
import { AddPhotos, PhotoList } from './DeliveryPhotos'

function ReceiptView({ receipt }: { receipt: GoodsReceipt }) {
  const canAdd = usePermission('goods_receipts', 'create')
  const canViewOrder = usePermission('purchase_orders', 'view')
  const canBill = usePermission('purchase_bills', 'create')
  const add = useAddReceiptPhotosMutation(receipt.id)
  const details: [string, React.ReactNode][] = [
    ['Purchase order', canViewOrder ? <TextLink to={`/purchasing/orders/${receipt.purchaseOrderId}`}>{receipt.purchaseOrderNumber}</TextLink> : receipt.purchaseOrderNumber],
    ['Supplier', receipt.supplierName],
    ['Received on', formatDay(receipt.receivedOn)],
    ['Challan number', receipt.challanNumber],
    ['Received by', receipt.receivedByName],
    ['Notes', receipt.notes],
  ]

  return (
    <div className="grid gap-4">
      {canBill && !receipt.fullyBilled && (
        <Button asChild className="justify-self-start">
          <Link to={`/purchasing/bills/new?goodsReceiptId=${receipt.id}`}>Create bill</Link>
        </Button>
      )}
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
      <div className="overflow-x-auto rounded-lg border" tabIndex={0} role="region" aria-label="Received lines">
        <table aria-label="Lines" className="w-full text-right text-sm">
          <thead>
            <tr>
              {['Item', 'Quantity', 'Unit cost', 'Batch or lot', 'Expiry', 'Billed'].map((heading) => (
                <th key={heading} scope="col" className="p-2 first:text-left">
                  {heading}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {receipt.lines.map((line) => (
              <tr key={line.id} className="border-t">
                <th scope="row" className="p-2 text-left font-normal">
                  {line.itemName}
                </th>
                <td className="p-2">
                  {formatQuantity(line.quantity)} {line.unitCode}
                </td>
                <td className="p-2">{formatMoney(line.unitCost)}</td>
                <td className="p-2">{line.holdingNumber}</td>
                <td className="p-2">{line.expiryDate ? formatDay(line.expiryDate) : ''}</td>
                <td className="p-2">{formatQuantity(line.billedQty)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <section aria-label="Photos" className="grid gap-3">
        <h2 className="text-lg font-semibold">Photos</h2>
        {receipt.photos.length === 0 ? <p className="text-muted-foreground">No photos.</p> : <PhotoList fileIds={receipt.photos.map((photo) => photo.id)} />}
        {canAdd && (
          <AddPhotos
            count={receipt.photos.length}
            disabled={add.isPending}
            error={add.error ? writeMessage(problemOf(add.error)) : undefined}
            onUploaded={(ids) => add.mutate(ids, { onSuccess: () => toast.success('Photos added.') })}
          />
        )}
      </section>
    </div>
  )
}

export default function GoodsReceiptPage() {
  const { goodsReceiptId = '' } = useParams()
  const receipt = useReceiptQuery(goodsReceiptId)
  const title = receipt.data?.number ?? 'Goods receipt'

  function content() {
    if (receipt.data) return <ReceiptView key={receipt.data.id} receipt={receipt.data} />
    if (!receipt.isError) return <LoadingRows label="Loading goods receipt" />
    return <ErrorWithRetry message={`The goods receipt could not be loaded. ${writeMessage(problemOf(receipt.error))}`} onRetry={() => void receipt.refetch()} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Goods receipts', to: '/purchasing/receipts' }, { label: title }]} />
      {content()}
    </>
  )
}
