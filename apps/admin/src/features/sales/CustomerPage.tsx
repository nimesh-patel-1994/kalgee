// UI-074, UI-079, UI-080: one customer, new or existing, with the ledger and a shortcut to record a payment.
import { Link, useNavigate, useParams, useSearchParams } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { useCustomerQuery } from './api'
import { CustomerForm } from './CustomerForm'
import { CustomerLedger } from './CustomerLedger'

const LIST = '/sales/customers'

export default function CustomerPage() {
  const { customerId } = useParams()
  const navigate = useNavigate()
  const customer = useCustomerQuery(customerId)
  const canEdit = usePermission('customers', 'edit')
  const canLedger = usePermission('customer_receipts', 'view')
  const canReceive = usePermission('customer_receipts', 'create')
  const [params, setParams] = useSearchParams()
  const tab = params.get('tab') === 'ledger' ? 'ledger' : 'details'
  const title = customerId ? (customer.data?.name ?? 'Customer') : 'New customer'
  const leave = () => void navigate(LIST)
  const saved = () => {
    toast.success(customerId ? 'Customer saved.' : 'Customer added.')
    leave()
  }

  function content() {
    if (!customerId) return <CustomerForm guard onSaved={saved} onCancel={leave} />
    if (customer.data) {
      const form = <CustomerForm key={customer.data.id} customer={customer.data} readOnly={!canEdit} guard refetch={async () => (await customer.refetch()).data} onSaved={saved} onCancel={leave} />
      if (!canLedger) return form
      return (
        <Tabs value={tab} onValueChange={(next) => setParams(next === 'ledger' ? { tab: next } : {}, { replace: true })} activationMode="manual" className="gap-4">
          <TabsList aria-label="Customer views">
            <TabsTrigger value="details">Details</TabsTrigger>
            <TabsTrigger value="ledger">Ledger</TabsTrigger>
          </TabsList>
          {/* Both panels stay mounted so unsaved edits survive a visit to the ledger. */}
          <TabsContent value="details" forceMount hidden={tab !== 'details'}>
            {form}
          </TabsContent>
          <TabsContent value="ledger">
            <CustomerLedger customerId={customer.data.id} />
          </TabsContent>
        </Tabs>
      )
    }
    if (!customer.isError) return <LoadingRows label="Loading customer" />
    return <ErrorWithRetry message={`The customer could not be loaded. ${writeMessage(problemOf(customer.error))}`} onRetry={() => void customer.refetch()} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Customers', to: LIST }, { label: title }]}>
        {canReceive && customer.data?.active && (
          <Button asChild variant="outline">
            <Link to={`/sales/receipts?record=1&customerId=${customer.data.id}`}>Record payment</Link>
          </Button>
        )}
      </PageHeader>
      {content()}
    </>
  )
}
