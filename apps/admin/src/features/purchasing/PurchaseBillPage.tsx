// UI-069: one saved bill with the server's stored rates and amounts, and its attachment.
// Payments and debit notes are listed once WB-2.1.4 exists; their totals are shown from the bill.
import { useParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { formatDay, formatMoney, formatQuantity, formatUnitPrice } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { TextLink } from '@/shared/ui/text-link'
import { BillFile } from './BillAttachment'
import { useBillQuery, type PurchaseBill } from './bill-api'

type LineTax = PurchaseBill['lines'][number]['tax']

function BillView({ bill, onReload }: { bill: PurchaseBill; onReload: () => void }) {
  const canViewReceipts = usePermission('goods_receipts', 'view')
  const inter = bill.supplyType === 'inter-state'
  const taxHeadings = inter ? ['IGST'] : ['CGST', 'SGST']
  const taxParts = (tax: LineTax | undefined): [number, number][] =>
    inter
      ? [[tax?.igstRate ?? 0, tax?.igstAmount ?? 0]]
      : [
          [tax?.cgstRate ?? 0, tax?.cgstAmount ?? 0],
          [tax?.sgstRate ?? 0, tax?.sgstAmount ?? 0],
        ]
  const taxCells = (tax: LineTax | undefined) =>
    taxParts(tax).map(([rate, amount], index) => (
      <td key={taxHeadings[index]} className="p-2 whitespace-nowrap">
        {formatMoney(amount)} <span className="text-muted-foreground">({rate} %)</span>
      </td>
    ))
  const total = (taxable: number, tax: LineTax | undefined) => formatMoney(taxParts(tax).reduce((sum, [, amount]) => sum + amount, taxable))
  const receipt = bill.goodsReceiptId && (bill.goodsReceiptNumber ?? 'Goods receipt')

  const details: [string, React.ReactNode][] = [
    ['Supplier', bill.supplierName],
    ['Supplier GSTIN', bill.supplierGstin],
    ['Supplier bill number', bill.supplierBillNumber],
    ['Bill date', formatDay(bill.billDate)],
    ['Due date', formatDay(bill.dueDate)],
    ['Supply', inter ? 'Inter-state (IGST)' : 'Intra-state (CGST and SGST)'],
    ['Goods receipt', receipt && canViewReceipts ? <TextLink to={`/purchasing/receipts/${bill.goodsReceiptId}`}>{receipt}</TextLink> : receipt],
  ]
  const charges: [string, number, LineTax | undefined][] = [
    ['Freight', bill.freight, bill.freightTax],
    ['Other charges', bill.otherCharges, bill.otherChargesTax],
  ]
  const totals: [string, number][] = [
    ['Items after discount', bill.subtotal],
    ['Freight', bill.freight],
    ['Other charges', bill.otherCharges],
    ...(inter
      ? ([['IGST', bill.igstTotal]] as [string, number][])
      : ([
          ['CGST', bill.cgstTotal],
          ['SGST', bill.sgstTotal],
        ] as [string, number][])),
    ['Round-off', bill.roundOff],
    ['Total', bill.grandTotal],
    ['Paid', bill.paidAmount],
    ['Debit notes', bill.debitNoteTotal],
    ['Outstanding', bill.outstanding],
  ]

  return (
    <div className="grid gap-4">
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
      <div className="overflow-x-auto rounded-lg border" tabIndex={0} role="region" aria-label="Billed lines">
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
            {bill.lines.map((line) => (
              <tr key={line.id} className="border-t">
                <th scope="row" className="p-2 text-left font-normal">
                  {line.itemName}
                  {line.holdingNumber && <span className="block text-muted-foreground">{line.holdingNumber}</span>}
                </th>
                <td className="p-2">{line.hsnCode}</td>
                <td className="p-2 whitespace-nowrap">
                  {formatQuantity(line.quantity)} {line.unitCode}
                </td>
                <td className="p-2">{formatUnitPrice(line.rate)}</td>
                <td className="p-2">{formatMoney(line.discount)}</td>
                <td className="p-2">{formatMoney(line.taxable)}</td>
                {taxCells(line.tax)}
                <td className="p-2">{total(line.taxable, line.tax)}</td>
              </tr>
            ))}
            {charges.map(
              ([label, amount, tax]) =>
                amount > 0 && (
                  <tr key={label} className="border-t">
                    <th scope="row" colSpan={5} className="p-2 text-left font-normal">
                      {label}
                    </th>
                    <td className="p-2">{formatMoney(amount)}</td>
                    {taxCells(tax)}
                    <td className="p-2">{total(amount, tax)}</td>
                  </tr>
                ),
            )}
          </tbody>
        </table>
      </div>
      <dl aria-label="Totals" className="grid grid-cols-[1fr_auto] gap-x-6 gap-y-1 justify-self-end text-right">
        {totals.map(([term, value]) => (
          <div key={term} className={term === 'Total' || term === 'Outstanding' ? 'contents font-semibold' : 'contents'}>
            <dt>{term}</dt>
            <dd>{formatMoney(value)}</dd>
          </div>
        ))}
      </dl>
      <BillFile bill={bill} onReload={onReload} />
    </div>
  )
}

export default function PurchaseBillPage() {
  const { purchaseBillId = '' } = useParams()
  const bill = useBillQuery(purchaseBillId)
  const title = bill.data?.number ?? 'Purchase bill'

  function content() {
    if (bill.data) return <BillView key={bill.data.id} bill={bill.data} onReload={() => void bill.refetch()} />
    if (!bill.isError) return <LoadingRows label="Loading purchase bill" />
    return <ErrorWithRetry message={`The purchase bill could not be loaded. ${writeMessage(problemOf(bill.error))}`} onRetry={() => void bill.refetch()} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Purchase bills', to: '/purchasing/bills' }, { label: title }]} />
      {content()}
    </>
  )
}
