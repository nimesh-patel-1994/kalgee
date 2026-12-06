// UI-045: the page of one product; it waits for the lists the form chooses from.
import { useParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { useCategoriesQuery, useEveryUnitQuery, useReferenceProfilesQuery } from '@/features/masters/api'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormError } from '@/shared/ui/form'
import { useEveryBrandQuery, useProductDefaultsQuery, useProductQuery } from './api'
import { ProductForm } from './ProductForm'

export default function ProductFormPage() {
  const { productId } = useParams()
  const product = useProductQuery(productId)
  const defaults = useProductDefaultsQuery()
  const categories = useCategoriesQuery('all')
  const profiles = useReferenceProfilesQuery()
  const units = useEveryUnitQuery()
  const brands = useEveryBrandQuery()
  const canEdit = usePermission('products', 'edit')
  const canDelete = usePermission('products', 'delete')
  const title = !productId ? 'Add product' : (product.data?.name ?? 'Product')

  function content() {
    // The form chooses a category and a unit: without view access to either, retrying cannot help.
    if ([categories, units].some((query) => query.isError && problemOf(query.error).status === 403)) {
      return <FormError>Ask your admin to give you view access to Categories and Units.</FormError>
    }
    const failed = [productId ? product : undefined, defaults, categories, profiles, units].find((query) => query?.isError && !query.data)
    if (failed) {
      return (
        <ErrorWithRetry
          message={`The product could not be loaded. ${writeMessage(problemOf(failed.error))}`}
          onRetry={() => {
            void product.refetch()
            void defaults.refetch()
            void categories.refetch()
            void profiles.refetch()
            void units.refetch()
          }}
        />
      )
    }
    if ((productId && !product.data) || !defaults.data || !categories.data || !profiles.data || !units.data) return <LoadingRows label="Loading product" />
    return (
      <ProductForm
        key={productId ?? 'new'}
        product={product.data}
        readOnly={Boolean(productId) && !canEdit}
        canDelete={canDelete}
        defaults={defaults.data}
        categories={categories.data}
        profiles={profiles.data.items}
        units={units.data}
        brands={brands.data}
        refetch={async () => {
          const result = await product.refetch()
          return result.isError ? undefined : result.data
        }}
      />
    )
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Products', to: '/products' }, { label: title }]} />
      {content()}
    </>
  )
}
