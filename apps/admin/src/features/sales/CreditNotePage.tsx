// UI-081: one credit note with its lines and the tax reversed at the invoice's stored rates.
import { useParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { formatDay, formatMoney, formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { TextLink } from '@/shared/ui/text-link'
import { TypeBadge } from './InvoiceBadges'
import { useCreditNoteQuery, useDownloadCreditNotePdfMutation, type CreditNote } from './returns-api'

function NoteView({ note }: { note: CreditNote }) {
  const canViewInvoice = usePermission('sales_invoices', 'view')
  const pdf = useDownloadCreditNotePdfMutation()
  const details: [string, React.ReactNode][] = [
    ['Buyer', note.buyerName],
    ['Invoice', canViewInvoice ? <TextLink to={`/sales/invoices/${note.salesInvoiceId}`}>{note.salesInvoiceNumber}</TextLink> : note.salesInvoiceNumber],
    ['Type', <TypeBadge type={note.invoiceType} />],
    ['Date', formatDay(note.noteDate)],
    ['Reason', note.reason],
  ]
  const totals: [string, number][] = [
    ['Taxable', note.taxableTotal],
    ...(note.supplyType === 'inter-state'
      ? ([['IGST', note.igstTotal]] as [string, number][])
      : ([
          ['CGST', note.cgstTotal],
          ['SGST', note.sgstTotal],
        ] as [string, number][])),
    ['Round-off', note.roundOff],
    ['Total', note.grandTotal],
  ]
  return (
    <div className="grid grid-cols-1 gap-4">
      <div className="flex flex-wrap gap-2">
        <Button variant="outline" disabled={pdf.isPending} onClick={() => pdf.mutate({ creditNoteId: note.id, number: note.number })}>
          {pdf.isPending ? 'Preparing PDF…' : 'Download PDF'}
        </Button>
      </div>
      {pdf.isError && <FormError>The PDF could not be downloaded. {writeMessage(problemOf(pdf.error))}</FormError>}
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
              {['Item', 'Quantity', 'Stock', 'Taxable', 'Tax'].map((heading) => (
                <th key={heading} scope="col" className="p-2 first:text-left">
                  {heading}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {note.lines.map((line) => (
              <tr key={line.salesInvoiceLineId} className="border-t">
                <th scope="row" className="p-2 text-left font-normal">
                  {line.itemName}
                  <span className="block text-muted-foreground">Batch {line.batchNumber}</span>
                </th>
                <td className="p-2">{formatQuantity(line.quantity)}</td>
                <td className="p-2">{line.restocked ? 'Put back' : 'Not restocked'}</td>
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

export default function CreditNotePage() {
  const { creditNoteId = '' } = useParams()
  const note = useCreditNoteQuery(creditNoteId)
  const title = note.data?.number ?? 'Credit note'

  function content() {
    if (note.data) return <NoteView note={note.data} />
    if (!note.isError) return <LoadingRows label="Loading credit note" />
    return <ErrorWithRetry message={`The credit note could not be loaded. ${writeMessage(problemOf(note.error))}`} onRetry={() => void note.refetch()} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Credit notes', to: '/sales/credit-notes' }, { label: title }]} />
      {content()}
    </>
  )
}
