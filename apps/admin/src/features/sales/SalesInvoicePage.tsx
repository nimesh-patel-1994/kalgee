// UI-077, UI-078, UI-079, UI-080, UI-081: one saved invoice with the server's stored rates and amounts, its cancellation, PDF and sharing, what was received, the goods returned and the device time of a synced one.
import { Fragment, useRef, useState } from 'react'
import { Link, useParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { companyToday } from '@/features/purchasing/receive-values'
import { formatDateTime, formatDay, formatMoney, formatQuantity, formatUnitPrice } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { TextLink } from '@/shared/ui/text-link'
import { useInvoiceQuery, type SalesInvoice } from './api'
import { CancelInvoiceDialog } from './CancelInvoiceDialog'
import { CreditNoteForm } from './CreditNoteForm'
import { StatusBadge, TypeBadge } from './InvoiceBadges'
import { InvoicePrintMenu } from './InvoicePrintMenu'
import { batchLabel, billTypeLabel } from './invoice-values'
import { modeName } from './receipt-values'
import { ShareInvoiceDialog } from './ShareInvoiceDialog'

type Line = SalesInvoice['lines'][number]

function Party({ title, party }: { title: string; party: SalesInvoice['buyer'] }) {
  return (
    <section aria-label={title} className="min-w-0 rounded-lg border p-4 break-words">
      <h2 className="font-semibold">{title}</h2>
      <p>{party.name}</p>
      {party.address && <p>{party.address}</p>}
      {party.stateName && <p>{party.stateName}</p>}
      {party.gstin && <p>GSTIN {party.gstin}</p>}
      {party.mobile && <p>{party.mobile}</p>}
      {party.email && <p>{party.email}</p>}
    </section>
  )
}

function InvoiceView({ invoice, onReload }: { invoice: SalesInvoice; onReload: () => Promise<unknown> }) {
  const canCancel = usePermission('sales_invoices', 'edit')
  const [cancelling, setCancelling] = useState(false)
  const canShare = usePermission('sales_invoices', 'create')
  const canReceive = usePermission('customer_receipts', 'create')
  const canViewReceipts = usePermission('customer_receipts', 'view')
  const canReturn = usePermission('sales_returns', 'create')
  const canViewNotes = usePermission('sales_returns', 'view')
  const [returning, setReturning] = useState(false)
  const returnable = invoice.status === 'issued' && invoice.lines.some((line) => line.quantity - line.returnedQty > 0)
  const [sharing, setSharing] = useState(false)
  const shareButton = useRef<HTMLButtonElement>(null)
  // Only on the invoice date, with nothing returned (OQ-69). A cash bill is paid by its own receipt and stays cancellable; a payment set against another bill is refused by the server, which says why in the dialog.
  const cancellable = invoice.status === 'issued' && invoice.invoiceDate === companyToday() && !invoice.creditNotes?.length && !invoice.deliveryChallanId
  const inter = invoice.supplyType === 'inter-state'
  const taxHeadings = inter ? ['IGST'] : ['CGST', 'SGST']
  const taxCells = (tax: Line['tax']) =>
    (inter
      ? [[tax.igstRate, tax.igstAmount]]
      : [
          [tax.cgstRate, tax.cgstAmount],
          [tax.sgstRate, tax.sgstAmount],
        ]
    ).map(([rate = 0, amount = 0], index) => (
      <td key={taxHeadings[index]} className="p-2 whitespace-nowrap">
        {formatMoney(amount)} <span className="text-muted-foreground">({rate} %)</span>
      </td>
    ))
  // The batch parts of one line of the bill stay together (OQ-71).
  const groups = [...new Set(invoice.lines.map((line) => line.requestLineIndex))].map((index) => invoice.lines.filter((line) => line.requestLineIndex === index))

  const details: [string, React.ReactNode][] = [
    ['Invoice date', formatDay(invoice.invoiceDate)],
    ['Bill type', billTypeLabel(invoice.billType)],
    ['Type', <TypeBadge type={invoice.invoiceType} />],
    ['Status', <StatusBadge status={invoice.status} />],
    ['Place of supply', `${invoice.placeOfSupplyStateName ?? ''} (${invoice.placeOfSupplyStateCode})`],
    ['Supply', inter ? 'Inter-state (IGST)' : 'Intra-state (CGST and SGST)'],
    ['Due date', invoice.dueDate && formatDay(invoice.dueDate)],
    // A synced invoice keeps the time of the device apart from the time the server got it (REQ-146).
    ...(invoice.source === 'sync' && invoice.deviceCreatedAt
      ? ([
          ['Created on device', `${formatDateTime(invoice.deviceCreatedAt)}${invoice.provisionalNumber ? ` (device reference ${invoice.provisionalNumber})` : ''}`],
          ['Synced', formatDateTime(invoice.createdAt)],
        ] as [string, React.ReactNode][])
      : ([['Created', formatDateTime(invoice.createdAt)]] as [string, React.ReactNode][])),
    ['Notes', invoice.notes],
    ['Transporter', invoice.transport?.transporterName],
    ['Transporter ID', invoice.transport?.transporterId],
    ['Vehicle number', invoice.transport?.vehicleNumber],
    ['E-way bill number', invoice.transport?.ewayBillNumber],
  ]
  const totals: [string, number][] = [
    ['Taxable', invoice.taxableTotal],
    ...(inter
      ? ([['IGST', invoice.igstTotal]] as [string, number][])
      : ([
          ['CGST', invoice.cgstTotal],
          ['SGST', invoice.sgstTotal],
        ] as [string, number][])),
    ['Other charges', invoice.chargesTotal],
    ['Round-off', invoice.roundOff],
    ['Total', invoice.grandTotal],
    // What was received is known from WB-2.2.3; a cancelled invoice owes nothing.
    ...(invoice.outstanding != null && invoice.status === 'issued'
      ? ([
          ['Received', invoice.paidAmount ?? 0],
          ['Outstanding', invoice.outstanding],
        ] as [string, number][])
      : []),
  ]

  return (
    <div className="grid grid-cols-1 gap-4">
      {invoice.status === 'cancelled' && (
        <div role="status" className="rounded-md border border-destructive/40 bg-danger-muted px-3 py-2 text-destructive">
          <p className="font-semibold">Cancelled{invoice.cancelledAt && ` on ${formatDateTime(invoice.cancelledAt)}`}</p>
          {invoice.cancelReason && <p>Reason: {invoice.cancelReason}</p>}
        </div>
      )}
      {/* A cancelled invoice can still be printed and shared: the PDF says so. */}
      <div className="flex flex-wrap gap-2">
        <InvoicePrintMenu salesInvoiceId={invoice.id} number={invoice.number} />
        {canShare && (
          <Button ref={shareButton} variant="outline" onClick={() => setSharing(true)}>
            Share
          </Button>
        )}
        {canReceive && invoice.customerId && invoice.status === 'issued' && (invoice.outstanding ?? 0) > 0 && (
          <Button asChild variant="outline">
            <Link to={`/sales/receipts?record=1&customerId=${invoice.customerId}`}>Record payment</Link>
          </Button>
        )}
        {canReturn && returnable && !returning && <Button onClick={() => setReturning(true)}>Return goods</Button>}
        {invoice.deliveryChallanId && invoice.status === 'issued' && <p className="self-center text-sm text-muted-foreground">This invoice is from a delivery challan and cannot be cancelled. Raise a credit note instead.</p>}
        {!invoice.deliveryChallanId && invoice.status === 'issued' && Boolean(invoice.creditNotes?.length) && <p className="self-center text-sm text-muted-foreground">This invoice has a credit note and cannot be cancelled.</p>}
        {canCancel && cancellable && (
          <Button variant="destructive" onClick={() => setCancelling(true)}>
            Cancel invoice
          </Button>
        )}
      </div>
      {returning && <CreditNoteForm invoice={invoice} onRefresh={onReload} onCancel={() => setReturning(false)} onSaved={() => setReturning(false)} />}
      {sharing && (
        <ShareInvoiceDialog
          invoice={invoice}
          onClose={() => setSharing(false)}
          // The dialog is not opened by a Radix trigger: the focus is returned here.
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            shareButton.current?.focus()
          }}
        />
      )}
      {cancelling && <CancelInvoiceDialog invoice={invoice} onClose={() => setCancelling(false)} onReload={onReload} />}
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
      <div className="grid gap-4 sm:grid-cols-2">
        <Party title="Seller" party={invoice.seller} />
        <Party title="Buyer" party={invoice.buyer} />
        {invoice.shipTo && <Party title="Ship to" party={invoice.shipTo} />}
      </div>
      {/* A scroll container without focusable content must itself be reachable (WCAG 2.1.1). */}
      {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex */}
      <div className="overflow-x-auto rounded-lg border" tabIndex={0} role="region" aria-label="Invoiced lines">
        <table aria-label="Lines" className="w-full text-right text-sm">
          <thead>
            <tr>
              {['Item', 'HSN', 'Quantity', 'Rate', 'Discount', 'Taxable', ...taxHeadings, 'Total'].map((heading) => (
                <th key={heading} scope="col" className="p-2 first:text-left">
                  {heading}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {groups.map((parts) => (
              <Fragment key={parts[0]?.requestLineIndex}>
                {parts.map((line, index) => (
                  <tr key={line.id} className={index === 0 ? 'border-t' : undefined}>
                    <th scope="row" className="p-2 text-left font-normal">
                      {index === 0 ? line.itemName : <span className="sr-only">{line.itemName}</span>}
                      <span className="block text-muted-foreground">{batchLabel(line)}</span>
                    </th>
                    <td className="p-2">{line.hsnCode}</td>
                    <td className="p-2 whitespace-nowrap">
                      {formatQuantity(line.quantity)} {line.unitCode}
                    </td>
                    <td className="p-2">{formatUnitPrice(line.rate)}</td>
                    <td className="p-2">{formatMoney(line.discount)}</td>
                    <td className="p-2">{formatMoney(line.taxable)}</td>
                    {taxCells(line.tax)}
                    <td className="p-2">{formatMoney(line.lineTotal)}</td>
                  </tr>
                ))}
              </Fragment>
            ))}
            {invoice.charges.map((charge, index) => (
              <tr key={index} className="border-t">
                <th scope="row" colSpan={5} className="p-2 text-left font-normal">
                  {charge.label}
                </th>
                <td className="p-2">{formatMoney(charge.amount)}</td>
                {taxCells(charge.tax)}
                <td />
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
      {invoice.receipts && invoice.receipts.length > 0 && (
        <section aria-label="Payments received" className="grid gap-2">
          <h2 className="text-lg font-semibold">Payments received</h2>
          <div className="overflow-x-auto rounded-lg border">
            <table aria-label="Receipts" className="w-full text-right text-sm">
              <thead>
                <tr>
                  {['Receipt', 'Received on', 'Mode', 'Amount'].map((heading) => (
                    <th key={heading} scope="col" className="p-2 first:text-left">
                      {heading}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {invoice.receipts.map((receipt) => (
                  <tr key={receipt.customerReceiptId} className="border-t">
                    <th scope="row" className="p-2 text-left font-normal">
                      {canViewReceipts ? <TextLink to={`/sales/receipts/${receipt.customerReceiptId}`}>{receipt.number}</TextLink> : receipt.number}
                    </th>
                    <td className="p-2">{formatDay(receipt.receivedOn)}</td>
                    <td className="p-2">{modeName(receipt.mode)}</td>
                    <td className="p-2">{formatMoney(receipt.amount)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}
      {invoice.creditNotes && invoice.creditNotes.length > 0 && (
        <section aria-label="Credit notes" className="grid gap-2">
          <h2 className="text-lg font-semibold">Credit notes</h2>
          <ul className="grid gap-1">
            {invoice.creditNotes.map((note) => (
              <li key={note.creditNoteId}>
                {canViewNotes ? <TextLink to={`/sales/credit-notes/${note.creditNoteId}`}>{note.number}</TextLink> : note.number}, {formatMoney(note.grandTotal)}
              </li>
            ))}
          </ul>
        </section>
      )}
      <p>
        {invoice.pricesIncludeTax ? 'Rates include GST.' : 'Rates are without GST.'} {invoice.amountInWords}
      </p>
    </div>
  )
}

export default function SalesInvoicePage() {
  const { salesInvoiceId = '' } = useParams()
  const invoice = useInvoiceQuery(salesInvoiceId)
  const title = invoice.data?.number ?? 'Sales invoice'

  function content() {
    if (invoice.data) return <InvoiceView key={invoice.data.id} invoice={invoice.data} onReload={() => invoice.refetch()} />
    if (!invoice.isError) return <LoadingRows label="Loading invoice" />
    return <ErrorWithRetry message={`The invoice could not be loaded. ${writeMessage(problemOf(invoice.error))}`} onRetry={() => void invoice.refetch()} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Sales invoices', to: '/sales/invoices' }, { label: title }]} />
      {content()}
    </>
  )
}
