// UI-039: add, edit or view one supplier.
import { useParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useSupplierQuery } from './api'
import { SupplierForm } from './SupplierForm'

export default function SupplierFormPage() {
  const { supplierId } = useParams()
  const supplier = useSupplierQuery(supplierId)
  const canEdit = usePermission('suppliers', 'edit')
  const title = !supplierId ? 'Add supplier' : (supplier.data?.name ?? 'Supplier')

  function content() {
    if (!supplierId) return <SupplierForm key="new" />
    if (!supplier.data) {
      if (!supplier.isError) return <LoadingRows label="Loading supplier" />
      return <ErrorWithRetry message={`The supplier could not be loaded. ${writeMessage(problemOf(supplier.error))}`} onRetry={() => void supplier.refetch()} />
    }
    return (
      <SupplierForm
        key={supplierId}
        supplier={supplier.data}
        readOnly={!canEdit}
        refetch={async () => {
          const result = await supplier.refetch()
          return result.isError ? undefined : result.data
        }}
      />
    )
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Suppliers', to: '/masters/suppliers' }, { label: title }]} />
      {content()}
    </>
  )
}
