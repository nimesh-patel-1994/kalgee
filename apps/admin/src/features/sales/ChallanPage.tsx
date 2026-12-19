// UI-082: one delivery challan with what was sent, invoiced, returned and is still open, its invoices and PDF.
import { useRef, useState } from 'react'
import { Link, useParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { formatDay, formatMoney, formatQuantity, formatUnitPrice } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { TextLink } from '@/shared/ui/text-link'
import { ChallanStatusBadge } from './ChallanStatusBadge'
import { purposeLabel } from './challan-values'
import { batchLabel } from './invoice-values'
import { ReturnUnsoldDialog } from './ReturnUnsoldDialog'
import { useChallanQuery, useDownloadChallanPdfMutation, type DeliveryChallan } from './returns-api'

function ChallanView({ challan, onReload }: { challan: DeliveryChallan; onReload: () => Promise<unknown> }) {
  const canInvoice = usePermission('sales_invoices', 'create')
  const canEdit = usePermission('delivery_challans', 'edit')
  const canViewInvoices = usePermission('sales_invoices', 'view')
  const canViewCustomers = usePermission('customers', 'view')
  const [returning, setReturning] = useState(false)
  const returnButton = useRef<HTMLButtonElement>(null)
  const pdf = useDownloadChallanPdfMutation()
  const open = challan.status === 'open' && challan.lines.some((line) => line.openQty > 0)
  const details: [string, React.ReactNode][] = [
    ['Date', formatDay(challan.challanDate)],
    ['Purpose', purposeLabel(challan.purpose)],
    ['Status', <ChallanStatusBadge status={challan.status} />],
    ['Consignee', challan.customerId && canViewCustomers ? <TextLink to={`/sales/customers/${challan.customerId}`}>{challan.consigneeName}</TextLink> : challan.consigneeName],
    ['Address', challan.consigneeAddress],
    ['Notes', challan.notes],
  ]
  return (
    <div className="grid grid-cols-1 gap-4">
      <p role="note" className="rounded-lg border bg-muted p-3 text-sm">
        Not a tax invoice. The stock has left your shelves; only what is invoiced counts as a sale.
      </p>
      <div className="flex flex-wrap gap-2">
        {canInvoice && open && (
          <Button asChild>
            <Link to={`/sales/invoices/new?deliveryChallanId=${challan.id}`}>Invoice sold units</Link>
          </Button>
        )}
        {canEdit && open && (
          <Button ref={returnButton} variant="outline" onClick={() => setReturning(true)}>
            Return unsold
          </Button>
        )}
        <Button variant="outline" disabled={pdf.isPending} onClick={() => pdf.mutate({ deliveryChallanId: challan.id, number: challan.number })}>
          {pdf.isPending ? 'Preparing PDF…' : 'Download PDF'}
        </Button>
      </div>
      {pdf.isError && <FormError>The PDF could not be downloaded. {writeMessage(problemOf(pdf.error))}</FormError>}
      {returning && (
        <ReturnUnsoldDialog
          challan={challan}
          onClose={() => setReturning(false)}
          onReload={onReload}
          // The dialog is not opened by a Radix trigger: the focus is returned here.
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            returnButton.current?.focus()
          }}
        />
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
      <div className="overflow-x-auto rounded-lg border" tabIndex={0} role="region" aria-label="Challan lines">
        <table aria-label="Lines" className="w-full text-right text-sm">
          <thead>
            <tr>
              {['Item', 'Sent', 'Invoiced', 'Returned', 'Open', 'Value (information)'].map((heading) => (
                <th key={heading} scope="col" className="p-2 first:text-left">
                  {heading}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {challan.lines.map((line) => (
              <tr key={line.id} className="border-t">
                <th scope="row" className="p-2 text-left font-normal">
                  {line.itemName}
                  <span className="block text-muted-foreground">{batchLabel(line)}</span>
                </th>
                <td className="p-2 whitespace-nowrap">
                  {formatQuantity(line.quantity)} {line.unitCode}
                </td>
                <td className="p-2">{formatQuantity(line.invoicedQty)}</td>
                <td className="p-2">{formatQuantity(line.returnedQty)}</td>
                <td className="p-2">{formatQuantity(line.openQty)}</td>
                <td className="p-2">{formatUnitPrice(line.rate)} each</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <dl aria-label="Totals" className="grid grid-cols-[1fr_auto] gap-x-6 gap-y-1 justify-self-end text-right">
        <dt className="font-semibold">Value for information</dt>
        <dd className="font-semibold">{formatMoney(challan.valueTotal)}</dd>
      </dl>
      {challan.invoices.length > 0 && (
        <section aria-label="Invoices of this challan" className="grid gap-2">
          <h2 className="text-lg font-semibold">Invoices of this challan</h2>
          <ul className="grid gap-1">
            {challan.invoices.map((invoice) => (
              <li key={invoice.salesInvoiceId}>{canViewInvoices ? <TextLink to={`/sales/invoices/${invoice.salesInvoiceId}`}>{invoice.number}</TextLink> : invoice.number}</li>
            ))}
          </ul>
        </section>
      )}
    </div>
  )
}

export default function ChallanPage() {
  const { deliveryChallanId = '' } = useParams()
  const challan = useChallanQuery(deliveryChallanId)
  const title = challan.data?.number ?? 'Delivery challan'

  function content() {
    if (challan.data) return <ChallanView key={challan.data.id} challan={challan.data} onReload={() => challan.refetch()} />
    if (!challan.isError) return <LoadingRows label="Loading delivery challan" />
    return <ErrorWithRetry message={`The delivery challan could not be loaded. ${writeMessage(problemOf(challan.error))}`} onRetry={() => void challan.refetch()} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Delivery challans', to: '/sales/challans' }, { label: title }]} />
      {content()}
    </>
  )
}
