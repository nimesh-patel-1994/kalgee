// UI-074: one customer, new or existing.
import { useNavigate, useParams } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useCustomerQuery } from './api'
import { CustomerForm } from './CustomerForm'

const LIST = '/sales/customers'

export default function CustomerPage() {
  const { customerId } = useParams()
  const navigate = useNavigate()
  const customer = useCustomerQuery(customerId)
  const canEdit = usePermission('customers', 'edit')
  const title = customerId ? (customer.data?.name ?? 'Customer') : 'New customer'
  const leave = () => void navigate(LIST)
  const saved = () => {
    toast.success(customerId ? 'Customer saved.' : 'Customer added.')
    leave()
  }

  function content() {
    if (!customerId) return <CustomerForm guard onSaved={saved} onCancel={leave} />
    if (customer.data) {
      return <CustomerForm key={customer.data.id} customer={customer.data} readOnly={!canEdit} guard refetch={async () => (await customer.refetch()).data} onSaved={saved} onCancel={leave} />
    }
    if (!customer.isError) return <LoadingRows label="Loading customer" />
    return <ErrorWithRetry message={`The customer could not be loaded. ${writeMessage(problemOf(customer.error))}`} onRetry={() => void customer.refetch()} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Customers', to: LIST }, { label: title }]} />
      {content()}
    </>
  )
}
