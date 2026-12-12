// UI-044, UI-055: the company's products, with search, category and status filters, a sort and server paging; up to 20 can be chosen for labels.
import { ImageIcon, Printer } from 'lucide-react'
import { useId, useRef, useState } from 'react'
import { Link } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { ExportButton, ImportButton } from '@/features/imports/FileActions'
import { useCategoriesQuery } from '@/features/masters/api'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { formatMoney, formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { Checkbox } from '@/shared/ui/checkbox'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Skeleton } from '@/shared/ui/skeleton'
import { TextLink } from '@/shared/ui/text-link'
import { useDebounced } from '@/shared/use-debounced'
import { useProductImage, useProductsQuery, type ProductSort, type ProductSummary } from './api'
import { MAX_LABEL_PRODUCTS } from './label-limits'
import { PrintLabelsDialog, type LabelProduct } from './PrintLabelsDialog'
import { categoryLabel } from './values'

const ALL = 'all'

function Thumb({ fileId, name }: { fileId: string | null | undefined; name: string }) {
  const image = useProductImage(fileId, 'thumb')
  if (image.url) return <img src={image.url} alt="" className="size-10 rounded-md border object-cover" />
  if (image.isPending) return <Skeleton className="size-10" />
  return (
    <span className="flex size-10 items-center justify-center rounded-md border bg-muted text-muted-foreground">
      <ImageIcon aria-hidden="true" className="size-5" />
      <span className="sr-only">{fileId ? `The image of ${name} could not be loaded` : `${name} has no image`}</span>
    </span>
  )
}

export default function ProductsPage() {
  const searchId = useId()
  const [search, setSearch] = useState('')
  const [categoryId, setCategoryId] = useState(ALL)
  const [active, setActive] = useState(ALL)
  const [sort, setSort] = useState<ProductSort>('name')
  const [pagination, setPagination] = useState(FIRST_PAGE)
  // Kept over pages and filters, so products found by different searches can be printed together.
  const [chosen, setChosen] = useState<LabelProduct[]>([])
  const [printing, setPrinting] = useState(false)
  const printButton = useRef<HTMLButtonElement>(null)
  const q = useDebounced(search.trim())
  const list = useProductsQuery({
    ...toPageParams(pagination),
    sort,
    ...(q && { q }),
    ...(categoryId !== ALL && { categoryId }),
    ...(active !== ALL && { active: active === 'active' }),
  })
  const categories = useCategoriesQuery('all')
  // Without view access to Categories the filter has nothing to offer: hide it.
  const categoriesDenied = categories.isError && problemOf(categories.error).status === 403
  const canCreate = usePermission('products', 'create')
  const canEdit = usePermission('products', 'edit')
  const total = list.data?.totalCount ?? 0
  const filtered = Boolean(q) || categoryId !== ALL || active !== ALL
  const firstPage = () => setPagination((current) => ({ ...current, pageIndex: 0 }))

  const addButton = canCreate && (
    <Button asChild>
      <Link to="/products/new">New product</Link>
    </Button>
  )

  const choose = (product: LabelProduct, on: boolean) =>
    setChosen((current) => (on ? [...current, product] : current.filter((entry) => entry.id !== product.id)))

  const columns: Columns<ProductSummary> = [
    {
      id: 'choose',
      header: () => <span className="sr-only">Select for labels</span>,
      cell: ({ row: { original } }) => {
        const checked = chosen.some((entry) => entry.id === original.id)
        return (
          <Checkbox
            aria-label={`Select ${original.name}`}
            checked={checked}
            disabled={!checked && chosen.length >= MAX_LABEL_PRODUCTS}
            onCheckedChange={(on) => choose({ id: original.id ?? '', name: original.name ?? 'Product' }, on === true)}
          />
        )
      },
    },
    { id: 'image', header: () => <span className="sr-only">Image</span>, cell: ({ row: { original } }) => <Thumb fileId={original.mainImageFileId} name={original.name ?? 'Product'} /> },
    { id: 'name', header: 'Name', cell: ({ row }) => <TextLink to={`/products/${row.original.id}`}>{row.original.name}</TextLink> },
    { id: 'sku', header: 'SKU', cell: ({ row }) => row.original.sku },
    { id: 'category', header: 'Category', cell: ({ row }) => row.original.categoryName },
    { id: 'mrp', header: 'MRP', cell: ({ row }) => formatMoney(row.original.mrp ?? 0) },
    { id: 'selling', header: 'Selling price', cell: ({ row }) => formatMoney(row.original.sellingPrice ?? 0) },
    { id: 'onHand', header: 'On hand', cell: ({ row }) => `${formatQuantity(row.original.onHandQty ?? 0)} ${row.original.unitCode ?? ''}` },
    {
      id: 'status',
      header: 'Status',
      cell: ({ row: { original } }) => (
        <div className="flex flex-wrap gap-1">
          {original.active === false && <Badge variant="secondary">Inactive</Badge>}
          {original.visibleOnWebsite === false && <Badge variant="outline">Hidden on website</Badge>}
          {original.active !== false && original.visibleOnWebsite !== false && 'Active'}
        </div>
      ),
    },
    ...(canEdit
      ? ([
          {
            id: 'actions',
            header: () => <span className="sr-only">Actions</span>,
            cell: ({ row: { original } }) => (
              <Button asChild variant="outline">
                <Link to={`/products/${original.id}`} aria-label={`Edit ${original.name}`}>
                  Edit
                </Link>
              </Button>
            ),
          },
        ] satisfies Columns<ProductSummary>)
      : []),
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading products" />
    if (!list.data) {
      return <ErrorWithRetry message={`The products could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (total === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">{filtered ? 'No products match these filters.' : 'No products yet.'}</p>
          {!filtered && (
            <div className="flex flex-wrap justify-center gap-2">
              {addButton}
              <ImportButton entity="products" />
            </div>
          )}
        </div>
      )
    }
    return <DataTable label="Products" columns={columns} rows={list.data.items} totalCount={total} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Products" crumbs={[{ label: 'Home', to: '/' }, { label: 'Products' }]}>
        <div className="flex flex-wrap items-start gap-2">
          <ImportButton entity="products" />
          <ExportButton entity="products" q={q} />
          {(total > 0 || chosen.length > 0) && (
            <Button ref={printButton} type="button" variant="outline" disabled={chosen.length === 0} onClick={() => setPrinting(true)}>
              <Printer aria-hidden="true" />
              Print labels
            </Button>
          )}
          {list.data && (filtered || total > 0) && addButton}
        </div>
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-end gap-3">
        <div className="grid w-full gap-1.5 sm:w-64">
          <Label htmlFor={searchId}>Search</Label>
          <Input
            id={searchId}
            type="search"
            value={search}
            maxLength={100}
            placeholder="Name, SKU or barcode"
            onChange={(event) => {
              setSearch(event.target.value)
              firstPage()
            }}
          />
        </div>
        {!categoriesDenied && (
          <FilterSelect
            label="Category"
            value={categoryId}
            onChange={(value) => {
              setCategoryId(value)
              firstPage()
            }}
            options={[[ALL, 'All categories'], ...(categories.data ?? []).map((entry): [string, string] => [entry.id, categoryLabel(entry)])]}
          />
        )}
        <FilterSelect
          label="Status"
          value={active}
          onChange={(value) => {
            setActive(value)
            firstPage()
          }}
          options={[
            [ALL, 'All products'],
            ['active', 'Active'],
            ['inactive', 'Inactive'],
          ]}
        />
        <FilterSelect
          label="Sort by"
          value={sort}
          onChange={(value) => {
            setSort(value as ProductSort)
            firstPage()
          }}
          options={[
            ['name', 'Name A to Z'],
            ['-name', 'Name Z to A'],
            ['sku', 'SKU'],
            ['-updatedAt', 'Last changed'],
          ]}
        />
      </div>
      {(total > 0 || chosen.length > 0) && (
        <div className="mb-3 flex flex-wrap items-center gap-3 text-sm text-muted-foreground">
          <p aria-live="polite">
            {chosen.length === 0
              ? `Select up to ${MAX_LABEL_PRODUCTS} products to print labels.`
              : `${chosen.length} of up to ${MAX_LABEL_PRODUCTS} products selected for labels.`}
          </p>
          {chosen.length > 0 && (
            <Button type="button" variant="outline" size="sm" onClick={() => setChosen([])}>
              Clear selection
            </Button>
          )}
        </div>
      )}
      {content()}
      {printing && (
        <PrintLabelsDialog
          products={chosen}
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
