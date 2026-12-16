// UI-039: add, edit or view one supplier.
import { useParams, useSearchParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { SupplierLedger } from '@/features/purchasing/SupplierLedger'
import { useSupplierQuery } from './api'
import { SupplierForm } from './SupplierForm'

export default function SupplierFormPage() {
  const { supplierId } = useParams()
  const supplier = useSupplierQuery(supplierId)
  const canEdit = usePermission('suppliers', 'edit')
  // UI-072: the ledger of this supplier, for those who may view supplier payments.
  const canLedger = usePermission('supplier_payments', 'view')
  const [params, setParams] = useSearchParams()
  const tab = params.get('tab') === 'ledger' ? 'ledger' : 'details'
  const title = !supplierId ? 'Add supplier' : (supplier.data?.name ?? 'Supplier')

  function content() {
    if (!supplierId) return <SupplierForm key="new" />
    if (!supplier.data) {
      if (!supplier.isError) return <LoadingRows label="Loading supplier" />
      return <ErrorWithRetry message={`The supplier could not be loaded. ${writeMessage(problemOf(supplier.error))}`} onRetry={() => void supplier.refetch()} />
    }
    const form = (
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
    if (!canLedger) return form
    return (
      <Tabs value={tab} onValueChange={(next) => setParams(next === 'ledger' ? { tab: next } : {}, { replace: true })} activationMode="manual" className="gap-4">
        <TabsList aria-label="Supplier views">
          <TabsTrigger value="details">Details</TabsTrigger>
          <TabsTrigger value="ledger">Ledger</TabsTrigger>
        </TabsList>
        {/* Both panels stay mounted so unsaved edits survive a visit to the ledger. */}
        <TabsContent value="details" forceMount hidden={tab !== 'details'}>
          {form}
        </TabsContent>
        <TabsContent value="ledger">
          <SupplierLedger supplierId={supplierId} />
        </TabsContent>
      </Tabs>
    )
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Suppliers', to: '/masters/suppliers' }, { label: title }]} />
      {content()}
    </>
  )
}
