// Dummy data and the server rules of the WB-1.4.1 operations (products, product images, apply to selected), typed by the contract.
// Used by the unit tests (MSW) and by the mocked browser journeys, so it imports types only.
import type { components } from '../api/schema.ts'
import { categories, categoryId, referenceProfiles } from './masters-fixtures.ts'
import { unitId } from './company-setup-fixtures.ts'

type Schemas = components['schemas']
type Product = Schemas['Product']

const uuid = (kind: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f${String(kind).padStart(2, '0')}${String(n).padStart(2, '0')}`
export const productId = (n: number) => uuid(50, n)
export const imageFileId = (n: number) => uuid(51, n)

/** A 1 x 1 pixel PNG, the content of every stored image. */
export const PIXEL_PNG = Uint8Array.from(
  atob('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg=='),
  (char) => char.charCodeAt(0),
)

export const productDefaults = (over: Partial<Schemas['ProductDefaults']> = {}): Schemas['ProductDefaults'] => ({
  taxDefaultsConfigured: true,
  defaultRates: { cgstRate: 6, sgstRate: 6, igstRate: 12 },
  pricesIncludeTax: false,
  fssaiLicenceConfigured: true,
  maxImages: 8,
  maxImageBytes: 2 * 1024 * 1024,
  ...over,
})

/** What getProductDefaults answers for a company with this default tax. */
export const productDefaultsOf = (tax: Schemas['CompanyTaxDefaults'], over: Partial<Schemas['ProductDefaults']> = {}) =>
  productDefaults({
    taxDefaultsConfigured: tax.configured,
    defaultRates: tax.configured ? { cgstRate: tax.cgstRate ?? 0, sgstRate: tax.sgstRate ?? 0, igstRate: tax.igstRate ?? 0 } : null,
    pricesIncludeTax: tax.pricesIncludeTax,
    ...over,
  })

const own = (rate: number): Schemas['GstRates'] => ({ cgstRate: rate / 2, sgstRate: rate / 2, igstRate: rate })

const product = (n: number, over: Partial<Product>): Product => ({
  id: productId(n),
  name: 'Product',
  sku: `SKU-${n}`,
  barcode: null,
  categoryId: categoryId(3),
  globalCategoryId: null,
  brandId: null,
  unitId: unitId(4),
  description: null,
  visibleOnWebsite: true,
  active: true,
  mrp: 100,
  sellingPrice: 95,
  costPrice: null,
  wholesalePrice: null,
  hsnCode: '2106',
  taxType: 'taxable',
  taxOnDefault: true,
  rates: own(12),
  compliance: {},
  categoryName: 'Spice mixes',
  categoryIsGlobal: false,
  profileCode: 'food',
  brandName: null,
  unitCode: 'pcs',
  unitDecimals: 0,
  images: [],
  stockItemId: uuid(52, n),
  onHandQty: 0,
  unitLocked: false,
  createdAt: '2026-12-01T08:00:00Z',
  updatedAt: '2026-12-02T08:00:00Z',
  version: 1,
  ...over,
})

/** A food product on the default rate with an image and stock; a hidden packaged product with its own rate and a long name; an inactive global one. */
export const products = (): Product[] => [
  product(1, {
    name: 'Masala Mix 200 g',
    sku: 'MM-200',
    barcode: '8901234567890',
    compliance: { vegStatus: 'Vegetarian', ingredients: 'Coriander, cumin, turmeric', nutrition: 'Energy 310 kcal', allergens: 'None', storage: 'Keep dry', manufacturer: 'Sunrise Foods, Ahmedabad', genericName: 'Spice blend', netQuantity: '200 g', consumerCare: 'care@example.test' },
    images: [{ fileId: imageFileId(1), sortOrder: 0, contentType: 'image/png' }],
    onHandQty: 120,
    unitLocked: true,
    mrp: 100,
    sellingPrice: 95,
  }),
  product(2, {
    name: 'Festive hamper of assorted dry fruits and sweets in a large gift box',
    sku: 'FH-LARGE',
    categoryId: categoryId(4),
    categoryName: 'Festive hampers and seasonal gift assortments',
    profileCode: 'packaged',
    visibleOnWebsite: false,
    taxOnDefault: false,
    rates: own(18),
    hsnCode: '2008',
    mrp: 1500,
    sellingPrice: 1400,
    onHandQty: 0,
    compliance: { manufacturer: 'Sunrise Foods, Ahmedabad', genericName: 'Gift box', netQuantity: '1.2 kg', consumerCare: 'care@example.test' },
  }),
  product(3, {
    name: 'Floor cleaner 1 l',
    sku: 'FC-1L',
    categoryId: null,
    globalCategoryId: categoryId(2),
    categoryName: 'Household',
    categoryIsGlobal: true,
    profileCode: 'other',
    active: false,
    hsnCode: '3402',
    mrp: 120,
    sellingPrice: 110,
  }),
]

/** The smallest file a viewer takes for a PDF. */
export const TINY_PDF = new TextEncoder().encode('%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n')

export interface ProductCaller {
  can: (module: string, action: Schemas['Action']) => boolean
  companyAdmin: boolean
}

export interface ProductAnswer {
  status: number
  body?: unknown
  /** The content of a downloaded file; an image unless `type` says otherwise. */
  bytes?: Uint8Array
  type?: string
  /** The name of a downloaded attachment. */
  fileName?: string
}

const refuse = (status: number, code: string, title: string, errors?: Record<string, string[]>): ProductAnswer => ({
  status,
  body: { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-products-1', ...(errors && { errors }) },
})
const forbidden = () => refuse(403, 'forbidden', 'You do not have access.')
const notFound = () => refuse(404, 'not-found', 'Not found')

function pageOf<T>(query: URLSearchParams, items: T[]) {
  const page = Number(query.get('page') ?? 1)
  const pageSize = Number(query.get('pageSize') ?? 25)
  return { page, pageSize, totalCount: items.length, hasNextPage: page * pageSize < items.length, items: items.slice((page - 1) * pageSize, page * pageSize) }
}

const SORTS: Record<string, (a: Product, b: Product) => number> = {
  name: (a, b) => a.name.localeCompare(b.name),
  '-name': (a, b) => b.name.localeCompare(a.name),
  sku: (a, b) => a.sku.localeCompare(b.sku),
  '-updatedAt': (a, b) => b.updatedAt.localeCompare(a.updatedAt),
}

const referenceCategory = (write: Schemas['ProductWrite']) => categories().find((category) => category.id === (write.categoryId ?? write.globalCategoryId))

/** An in-memory stand-in for the server of these operations. `path` is the part after `/v1/`; undefined: not one of them. */
export function productsServer({ defaults = () => productDefaults(), start = products() }: { defaults?: () => Schemas['ProductDefaults']; start?: Product[] } = {}) {
  const state = { products: start, uploads: [] as { id: string; name: string }[], applied: [] as string[][], printed: [] as Schemas['BarcodeLabelRequest'][] }
  let sequence = 60

  const withDefaultRates = (write: Schemas['ProductWrite']): Schemas['GstRates'] | ProductAnswer => {
    if (write.taxType !== 'taxable') return { cgstRate: 0, sgstRate: 0, igstRate: 0 }
    if (write.taxOnDefault) return defaults().defaultRates ?? refuse(422, 'tax-defaults-not-set', 'Tax defaults are not set.')
    return write.rates ?? refuse(400, 'validation-failed', 'Not valid', { rates: ['Choose a rate.'] })
  }

  function save(current: Product | undefined, write: Schemas['ProductWrite']): ProductAnswer {
    const errors: Record<string, string[]> = {}
    if (!/^\d{4,8}$/.test(write.hsnCode)) errors.hsnCode = ['The HSN code must have 4 to 8 digits.']
    const category = referenceCategory(write)
    if (!category) errors.categoryId = ['Choose a category.']
    const fields = referenceProfiles().find((profile) => profile.code === category?.profileCode)?.fields ?? []
    for (const field of fields) if (field.required && !write.compliance?.[field.code]) errors[`compliance.${field.code}`] = [`${field.label} is required.`]
    if (Object.keys(errors).length > 0 || !category) return refuse(400, 'validation-failed', 'Not valid', errors)
    if (write.sellingPrice > write.mrp || (write.wholesalePrice ?? 0) > write.mrp) return refuse(422, 'price-above-mrp', 'The selling price is above the MRP.')
    if (state.products.some((item) => item !== current && item.sku.toLowerCase() === write.sku.toLowerCase())) return refuse(409, 'sku-taken', 'The SKU is taken.')
    const rates = withDefaultRates(write)
    if ('status' in rates) return rates
    const saved: Product = {
      ...(current ?? product(++sequence, {})),
      ...write,
      barcode: write.barcode ?? null,
      categoryId: write.categoryId ?? null,
      globalCategoryId: write.globalCategoryId ?? null,
      categoryName: category.name,
      categoryIsGlobal: category.isGlobal,
      profileCode: category.profileCode,
      rates,
      compliance: write.compliance ?? {},
      visibleOnWebsite: write.visibleOnWebsite ?? true,
      active: write.active ?? true,
      updatedAt: '2026-12-06T08:00:00Z',
      version: (current?.version ?? 0) + 1,
    }
    if (current) Object.assign(current, saved)
    else state.products.push(saved)
    return { status: current ? 200 : 201, body: saved }
  }

  const summary = (item: Product, fields: string[] | undefined) => {
    const all: Schemas['ProductSummary'] = {
      id: item.id,
      name: item.name,
      sku: item.sku,
      barcode: item.barcode,
      categoryName: item.categoryName,
      unitCode: item.unitCode,
      mrp: item.mrp,
      sellingPrice: item.sellingPrice,
      hsnCode: item.hsnCode,
      taxOnDefault: item.taxOnDefault,
      rates: item.rates ?? undefined,
      onHandQty: item.onHandQty,
      active: item.active,
      visibleOnWebsite: item.visibleOnWebsite,
      mainImageFileId: item.images[0]?.fileId ?? null,
      stockItemId: item.stockItemId,
      updatedAt: item.updatedAt,
      version: item.version,
    }
    return fields ? Object.fromEntries(Object.entries(all).filter(([key]) => key === 'id' || fields.includes(key))) : all
  }

  /** EAN-13 takes 13 digits only (the server also checks the check digit). */
  const encodable = (item: Product, symbology: string | null | undefined) => symbology !== 'ean13' || /^\d{13}$/.test(item.barcode ?? item.sku)
  const notEncodable = () => refuse(422, 'barcode-not-encodable', 'The value cannot be printed as EAN-13.')

  function labels(write: Schemas['BarcodeLabelRequest']): ProductAnswer {
    if (write.items.reduce((sum, item) => sum + item.count, 0) > 1000) return refuse(400, 'validation-failed', 'Not valid', { items: ['At most 1,000 labels.'] })
    for (const { productId } of write.items) {
      const found = state.products.find((item) => item.id === productId)
      if (!found) return notFound()
      if (!encodable(found, write.symbology)) return notEncodable()
    }
    state.printed.push(write)
    return { status: 200, bytes: TINY_PDF, type: 'application/pdf', fileName: 'labels-20261212.pdf' }
  }

  /** A product on the company default shows the default in force (TS-016: the change reaches only these). */
  function followDefault() {
    const rates = defaults().defaultRates
    if (!rates) return
    for (const item of state.products) if (item.taxOnDefault && item.taxType === 'taxable') item.rates = rates
  }

  function handle(method: string, path: string, query: URLSearchParams, body: unknown, caller: ProductCaller): ProductAnswer | undefined {
    if (path === 'reference/compliance-profiles') return { status: 200, body: pageOf(query, referenceProfiles()) }
    if (path === 'company/tax-defaults/apply-to-products') {
      if (!caller.companyAdmin) return forbidden()
      if (!defaults().taxDefaultsConfigured) return refuse(422, 'tax-defaults-not-set', 'Tax defaults are not set.')
      const { productIds } = body as Schemas['ApplyTaxDefaultRequest']
      const chosen = state.products.filter((item) => productIds.includes(item.id))
      if (chosen.length !== productIds.length) return notFound()
      state.applied.push(productIds)
      for (const item of chosen) Object.assign(item, { taxOnDefault: true, rates: defaults().defaultRates, version: item.version + 1 })
      return { status: 200, body: { productsUpdated: chosen.length } }
    }
    if (path.startsWith('files')) {
      const [, id] = path.split('/')
      if (method === 'POST') {
        if (!caller.can('products', 'create') && !caller.can('products', 'edit')) return forbidden()
        const saved = { id: imageFileId(++sequence), contentType: 'image/png', sizeBytes: PIXEL_PNG.length, purpose: 'product-image' }
        state.uploads.push({ id: saved.id, name: '' })
        return { status: 201, body: saved }
      }
      return id ? { status: 200, bytes: PIXEL_PNG } : undefined
    }
    const [area, id, sub] = path.split('/')
    if (area === 'barcode-labels') return caller.can('products', 'view') ? labels(body as Schemas['BarcodeLabelRequest']) : forbidden()
    if (area !== 'products') return undefined
    const action = { GET: 'view', POST: 'create', PUT: 'edit', DELETE: 'delete' }[method] ?? 'view'
    if (!caller.can('products', sub === 'images' ? 'edit' : (action as Schemas['Action']))) return forbidden()
    if (id === 'defaults') return { status: 200, body: defaults() }
    followDefault()
    if (!id) {
      if (method === 'POST') return save(undefined, body as Schemas['ProductWrite'])
      const q = (query.get('q') ?? '').toLowerCase()
      const active = query.get('active')
      const category = query.get('categoryId')
      const found = state.products
        .filter((item) => !q || item.name.toLowerCase().includes(q) || item.sku.toLowerCase().startsWith(q) || (item.barcode ?? '').startsWith(q))
        .filter((item) => active === null || String(item.active) === active)
        .filter((item) => !category || item.categoryId === category || item.globalCategoryId === category)
        .sort(SORTS[query.get('sort') ?? 'name'])
      const fields = query.get('fields')?.split(',')
      const result = pageOf(query, found)
      return { status: 200, body: { ...result, items: result.items.map((item) => summary(item, fields)) } }
    }
    const current = state.products.find((item) => item.id === id)
    if (!current) return notFound()
    if (sub === 'barcode') return encodable(current, query.get('symbology')) ? { status: 200, bytes: PIXEL_PNG } : notEncodable()
    if (sub === 'images') {
      const write = body as Schemas['ProductImagesUpdate']
      if (write.version !== current.version) return refuse(409, 'conflict-version', 'The record was changed by someone else.')
      current.images = write.fileIds.map((fileId, sortOrder) => ({ fileId, sortOrder, contentType: 'image/png' }))
      current.version++
      return { status: 200, body: current }
    }
    if (method === 'GET') return { status: 200, body: current }
    if (method === 'DELETE') {
      if (current.onHandQty > 0) return refuse(422, 'product-in-use', 'The product is in use.')
      state.products = state.products.filter((item) => item !== current)
      return { status: 204 }
    }
    const write = body as Schemas['ProductUpdate']
    if (write.version !== current.version) return refuse(409, 'conflict-version', 'The record was changed by someone else.')
    return save(current, write)
  }

  return { state, handle }
}

