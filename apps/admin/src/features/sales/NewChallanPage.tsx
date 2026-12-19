// UI-082: a new delivery challan.
import { PageHeader } from '@/shared/page-header'
import { ChallanForm } from './ChallanForm'

export default function NewChallanPage() {
  return (
    <>
      <PageHeader title="New delivery challan" crumbs={[{ label: 'Home', to: '/' }, { label: 'Delivery challans', to: '/sales/challans' }, { label: 'New challan' }]} />
      <ChallanForm />
    </>
  )
}
