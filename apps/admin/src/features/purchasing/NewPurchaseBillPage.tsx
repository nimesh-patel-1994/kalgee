// UI-069: a new bill; `?goodsReceiptId=` starts it from that receipt's bill draft.
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { TextLink } from '@/shared/ui/text-link'
import { useBillDraftQuery, type PurchaseBillDraft } from './bill-api'
import { PurchaseBillForm } from './PurchaseBillForm'

function FromReceipt({ goodsReceiptId }: { goodsReceiptId: string }) {
  const draft = useBillDraftQuery(goodsReceiptId)
  // The draft the form was opened with: a later re-read does not take the form away.
  const [initial, setInitial] = useState<PurchaseBillDraft>()
  if (!initial && draft.data && draft.data.lines.length > 0) setInitial(draft.data)

  if (initial) return <PurchaseBillForm initialDraft={initial} />
  if (draft.isError) {
    return <ErrorWithRetry message={`The goods receipt could not be loaded. ${writeMessage(problemOf(draft.error))}`} onRetry={() => void draft.refetch()} />
  }
  if (draft.data?.lines.length === 0) {
    return (
      <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">
        Everything on this goods receipt is billed. <TextLink to="/purchasing/bills">Back to the purchase bills</TextLink>
      </p>
    )
  }
  return <LoadingRows label="Loading the goods receipt" />
}

export default function NewPurchaseBillPage() {
  const goodsReceiptId = useSearchParams()[0].get('goodsReceiptId')
  return (
    <>
      <PageHeader title="New purchase bill" crumbs={[{ label: 'Home', to: '/' }, { label: 'Purchase bills', to: '/purchasing/bills' }, { label: 'New purchase bill' }]} />
      {goodsReceiptId ? <FromReceipt key={goodsReceiptId} goodsReceiptId={goodsReceiptId} /> : <PurchaseBillForm />}
    </>
  )
}
