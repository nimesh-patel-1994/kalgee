// UI-070: one debit note with its lines and the tax reversed at the bill's stored rates.
import { useParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { formatDay, formatMoney, formatQuantity, formatUnitPrice } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { TextLink } from '@/shared/ui/text-link'
import { useDebitNoteQuery, type DebitNote } from './payables-api'

function NoteView({ note }: { note: DebitNote }) {
  const canViewBill = usePermission('purchase_bills', 'view')
  const details: [string, React.ReactNode][] = [
    ['Supplier', note.supplierName],
    ['Purchase bill', canViewBill ? <TextLink to={`/purchasing/bills/${note.purchaseBillId}`}>{note.purchaseBillNumber}</TextLink> : note.purchaseBillNumber],
    ['Date', formatDay(note.noteDate)],
    ['Reason', note.reason],
  ]
  const totals: [string, number][] = [
    ['Taxable', note.taxableTotal],
    ...(note.igstTotal > 0
      ? ([['IGST', note.igstTotal]] as [string, number][])
      : ([
          ['CGST', note.cgstTotal],
          ['SGST', note.sgstTotal],
        ] as [string, number][])),
    ['Total', note.grandTotal],
  ]
  return (
    <div className="grid gap-4">
      <dl className="grid gap-x-6 gap-y-2 sm:grid-cols-[auto_1fr]">
        {details.map(([term, value]) => (
          <div key={term} className="contents">
            <dt className="text-muted-foreground">{term}</dt>
            <dd>{value}</dd>
          </div>
        ))}
      </dl>
      {/* A scroll container without focusable content must itself be reachable (WCAG 2.1.1). */}
      {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex */}
      <div className="overflow-x-auto rounded-lg border" tabIndex={0} role="region" aria-label="Returned lines">
        <table aria-label="Lines" className="w-full text-right text-sm">
          <thead>
            <tr>
              {['Item', 'Quantity', 'Net rate', 'Taxable', 'Tax'].map((heading) => (
                <th key={heading} scope="col" className="p-2 first:text-left">
                  {heading}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {note.lines.map((line) => (
              <tr key={line.purchaseBillLineId} className="border-t">
                <th scope="row" className="p-2 text-left font-normal">
                  {line.itemName}
                  <span className="block text-muted-foreground">{line.holdingNumber}</span>
                </th>
                <td className="p-2">{formatQuantity(line.quantity)}</td>
                <td className="p-2">{formatUnitPrice(line.netRate)}</td>
                <td className="p-2">{formatMoney(line.taxable)}</td>
                <td className="p-2">{formatMoney(line.tax.cgstAmount + line.tax.sgstAmount + line.tax.igstAmount)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <dl aria-label="Totals" className="grid grid-cols-[1fr_auto] gap-x-6 gap-y-1 justify-self-end text-right">
        {totals.map(([term, value]) => (
          <div key={term} className={term === 'Total' ? 'contents font-semibold' : 'contents'}>
            <dt>{term}</dt>
            <dd>{formatMoney(value)}</dd>
          </div>
        ))}
      </dl>
    </div>
  )
}

export default function DebitNotePage() {
  const { debitNoteId = '' } = useParams()
  const note = useDebitNoteQuery(debitNoteId)
  const title = note.data?.number ?? 'Debit note'

  function content() {
    if (note.data) return <NoteView note={note.data} />
    if (!note.isError) return <LoadingRows label="Loading debit note" />
    return <ErrorWithRetry message={`The debit note could not be loaded. ${writeMessage(problemOf(note.error))}`} onRetry={() => void note.refetch()} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Purchase returns', to: '/purchasing/returns' }, { label: title }]} />
      {content()}
    </>
  )
}
