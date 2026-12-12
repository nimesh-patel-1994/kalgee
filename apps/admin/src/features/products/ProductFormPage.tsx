// UI-045: the page of one product; it waits for the lists the form chooses from.
import { Printer } from 'lucide-react'
import { useRef, useState } from 'react'
import { useParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { useCategoriesQuery, useEveryUnitQuery, useReferenceProfilesQuery } from '@/features/masters/api'
import { PageHeader } from '@/shared/page-header'
import { Button } from '@/shared/ui/button'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormError } from '@/shared/ui/form'
import { useEveryBrandQuery, useProductDefaultsQuery, useProductQuery } from './api'
import { PrintLabelsDialog } from './PrintLabelsDialog'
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
  // Viewing needs no master list: the product carries the names of what was chosen (UI-045).
  const viewOnly = Boolean(productId) && !canEdit
  const [printing, setPrinting] = useState(false)
  const printButton = useRef<HTMLButtonElement>(null)
  const title = !productId ? 'Add product' : (product.data?.name ?? 'Product')

  function content() {
    const saved = product.data
    const choices =
      viewOnly && saved
        ? {
            categories: [
              {
                id: saved.categoryId ?? saved.globalCategoryId ?? '',
                name: saved.categoryName,
                isGlobal: Boolean(saved.categoryIsGlobal),
                profileCode: saved.profileCode,
              },
            ],
            units: [{ id: saved.unitId, code: saved.unitCode }],
            brands: saved.brandId ? [{ id: saved.brandId, name: saved.brandName ?? '' }] : [],
          }
        : { categories: categories.data, units: units.data, brands: brands.data }
    const needed = [productId ? product : undefined, defaults, profiles, ...(viewOnly ? [] : [categories, units])]
    // The form chooses a category and a unit: without view access to either, retrying cannot help.
    if (!viewOnly && [categories, units].some((query) => query.isError && problemOf(query.error).status === 403)) {
      return <FormError>Ask your admin to give you view access to Categories and Units.</FormError>
    }
    const failed = needed.find((query) => query?.isError && !query.data)
    if (failed) {
      return (
        <ErrorWithRetry
          message={`The product could not be loaded. ${writeMessage(problemOf(failed.error))}`}
          onRetry={() => {
            for (const query of needed) void query?.refetch()
          }}
        />
      )
    }
    if ((productId && !product.data) || !defaults.data || !choices.categories || !profiles.data || !choices.units) return <LoadingRows label="Loading product" />
    return (
      <ProductForm
        key={productId ?? 'new'}
        product={product.data}
        readOnly={viewOnly}
        canDelete={canDelete}
        defaults={defaults.data}
        categories={choices.categories}
        profiles={profiles.data.items}
        units={choices.units}
        brands={choices.brands}
        refetch={async () => {
          const result = await product.refetch()
          return result.isError ? undefined : result.data
        }}
      />
    )
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Products', to: '/products' }, { label: title }]}>
        {/* A label carries what is saved, so a new product has none yet. */}
        {productId && product.data && (
          <Button ref={printButton} type="button" variant="outline" onClick={() => setPrinting(true)}>
            <Printer aria-hidden="true" />
            Print labels
          </Button>
        )}
      </PageHeader>
      {content()}
      {printing && product.data && (
        <PrintLabelsDialog
          products={[{ id: product.data.id, name: product.data.name }]}
          onClose={() => setPrinting(false)}
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            printButton.current?.focus()
          }}
        />
      )}
    </>
  )
}
