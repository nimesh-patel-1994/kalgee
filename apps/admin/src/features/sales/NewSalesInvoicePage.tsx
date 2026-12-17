// UI-076: a new sales invoice.
import { PageHeader } from '@/shared/page-header'
import { SalesInvoiceForm } from './SalesInvoiceForm'

export default function NewSalesInvoicePage() {
  return (
    <>
      <PageHeader title="New invoice" crumbs={[{ label: 'Home', to: '/' }, { label: 'Sales invoices', to: '/sales/invoices' }, { label: 'New invoice' }]} />
      <SalesInvoiceForm />
    </>
  )
}
