// UI-076: a new sales invoice; UI-082: the invoice of the sold units of a delivery challan (`?deliveryChallanId=`).
import { useSearchParams } from 'react-router'
import { PageHeader } from '@/shared/page-header'
import { ChallanInvoiceForm } from './ChallanInvoiceForm'
import { SalesInvoiceForm } from './SalesInvoiceForm'

export default function NewSalesInvoicePage() {
  const [params] = useSearchParams()
  const deliveryChallanId = params.get('deliveryChallanId')
  return (
    <>
      <PageHeader title="New invoice" crumbs={[{ label: 'Home', to: '/' }, { label: 'Sales invoices', to: '/sales/invoices' }, { label: 'New invoice' }]} />
      {deliveryChallanId ? <ChallanInvoiceForm deliveryChallanId={deliveryChallanId} /> : <SalesInvoiceForm />}
    </>
  )
}
