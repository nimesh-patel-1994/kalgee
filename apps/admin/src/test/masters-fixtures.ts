// Dummy data and the server rules of the WB-1.3.2 operations (categories, brands, suppliers, tax), typed by the contract.
// Used by the unit tests (MSW) and by the mocked browser journeys, so it imports types only.
import type { components } from '../api/schema.ts'

type Schemas = components['schemas']
type Category = Schemas['Category']
type Supplier = Schemas['Supplier']

const uuid = (kind: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f${String(kind).padStart(2, '0')}${String(n).padStart(2, '0')}`
export const categoryId = (n: number) => uuid(30, n)
export const brandId = (n: number) => uuid(31, n)
export const supplierId = (n: number) => uuid(32, n)

const legalMetrology = (): Schemas['ComplianceField'][] => [
  { code: 'manufacturer', label: 'Manufacturer or packer name and address', type: 'long-text', required: true },
  { code: 'genericName', label: 'Generic name', type: 'text', required: true },
  { code: 'netQuantity', label: 'Net quantity', type: 'text', required: true },
  { code: 'consumerCare', label: 'Consumer care contact', type: 'long-text', required: true },
  { code: 'countryOfOrigin', label: 'Country of origin (imports)', type: 'text', required: false },
]

/** Food carries the FSSAI fields and the Legal Metrology fields (WB-1.4.1), packaged goods the Legal Metrology fields, other none. */
export const referenceProfiles = (): Schemas['ComplianceProfile'][] => [
  {
    code: 'food',
    name: 'Food',
    fields: [
      { code: 'vegStatus', label: 'Vegetarian or non-vegetarian', type: 'choice', required: true, choices: ['Vegetarian', 'Non-vegetarian'] },
      { code: 'ingredients', label: 'Ingredients', type: 'long-text', required: true },
      { code: 'nutrition', label: 'Nutrition per 100 g or 100 ml', type: 'long-text', required: true },
      { code: 'allergens', label: 'Allergens', type: 'long-text', required: true },
      { code: 'storage', label: 'Storage and usage instructions', type: 'long-text', required: true },
      ...legalMetrology(),
    ],
  },
  { code: 'packaged', name: 'Packaged goods', fields: legalMetrology() },
  { code: 'other', name: 'Other', fields: [] },
]

const category = (n: number, name: string, profileCode: Category['profileCode'], isGlobal = false, parent?: Category): Category => ({
  id: categoryId(n),
  name,
  parentId: parent?.id ?? null,
  parentName: parent?.name ?? null,
  isGlobal,
  profileCode,
  version: isGlobal ? null : 1,
})

/** Global and own, both levels; includes an own sub-category under a global parent and a long name. */
export function categories(): Category[] {
  const food = category(1, 'Food', 'food', true)
  const household = category(2, 'Household', 'other', true)
  const spices = category(3, 'Spice mixes', 'food', false, food)
  const festive = category(4, 'Festive hampers and seasonal gift assortments', 'packaged')
  return [category(5, 'Dry fruits', 'food', true, food), festive, food, household, category(6, 'Sweet boxes', 'packaged', false, festive), spices]
}

export const brands = (): Schemas['Brand'][] => [
  { id: brandId(1), name: 'Morning Harvest', version: 1 },
  { id: brandId(2), name: 'River Stone Kitchens', version: 2 },
  { id: brandId(3), name: 'The Very Long Brand Name Of A Family Run Wholesale Trading House', version: 1 },
]

export const STATE_NAMES: Record<string, string> = { '24': 'Gujarat', '27': 'Maharashtra' }

/** One registered and active, one without a GSTIN and inactive. The GSTINs are made up and have valid check characters. */
export const suppliers = (): Supplier[] => [
  {
    id: supplierId(1),
    name: 'Banyan Packaging Works',
    contactPerson: 'Meera Nair',
    phone: '+91 79 4111 2222',
    email: 'orders@banyan.example.test',
    address: { line1: '4 Station Lane', line2: null, city: 'Ahmedabad', pincode: '380002' },
    gstin: '24BBBBB1111B1ZT',
    stateCode: '24',
    stateName: 'Gujarat',
    pan: 'BBBBB1111B',
    paymentTermsDays: 30,
    active: true,
    version: 4,
  },
  {
    id: supplierId(2),
    name: 'Hill Farm Produce Cooperative of the Western Valley Villages',
    contactPerson: null,
    phone: null,
    email: null,
    address: { line1: null, line2: null, city: null, pincode: null },
    gstin: null,
    stateCode: '27',
    stateName: 'Maharashtra',
    pan: null,
    paymentTermsDays: 0,
    active: false,
    version: 1,
  },
]

export const taxSystem: Schemas['TaxSystem'] = { id: uuid(33, 1), code: 'IN-GST', name: 'India GST', countryCode: 'IN', currency: 'INR' }

export const taxRates: Schemas['TaxRate'][] = [0, 0.25, 3, 5, 12, 18, 28, 40].map((rate, index) => ({
  id: uuid(34, index + 1),
  systemCode: 'IN-GST',
  code: `GST${rate}`,
  name: `GST ${rate}%`,
  ratePercent: rate,
  components: [
    { code: 'CGST', ratePercent: rate / 2, appliesTo: 'intra-state' },
    { code: 'SGST', ratePercent: rate / 2, appliesTo: 'intra-state' },
    { code: 'IGST', ratePercent: rate, appliesTo: 'inter-state' },
  ],
}))

/** By code. More than one page of 25, with original short descriptions. */
export const hsnCodes: Schemas['HsnCode'][] = [
  { code: '0801', description: 'Coconuts, cashew nuts and similar nuts' },
  { code: '0802', description: 'Other nuts such as almonds and walnuts' },
  { code: '0904', description: 'Pepper and chillies' },
  { code: '0910', description: 'Ginger, turmeric and other spices' },
  ...Array.from({ length: 22 }, (_, index) => ({ code: String(2101 + index), description: `Sample food preparation group ${index + 1}` })),
  { code: '4819', description: 'Cartons, boxes and bags of paper or board' },
]

/** Two changes of the default rate, newest first: a change through 'login as' and the first save. */
export const rateChanges = (): Schemas['TaxRateChange'][] => [
  {
    id: uuid(35, 2),
    scope: 'default',
    source: 'manual',
    oldRates: { cgstRate: 6, sgstRate: 6, igstRate: 12 },
    newRates: { cgstRate: 9, sgstRate: 9, igstRate: 18 },
    productsAffected: 3,
    changedByName: 'Platform Owner',
    viaImpersonation: true,
    changedAt: '2026-12-04T08:30:00Z',
  },
  {
    id: uuid(35, 1),
    scope: 'default',
    source: 'manual',
    oldRates: null,
    newRates: { cgstRate: 6, sgstRate: 6, igstRate: 12 },
    productsAffected: 0,
    changedByName: 'Asha Verma',
    viaImpersonation: false,
    changedAt: '2026-12-01T11:00:00Z',
  },
]

export const taxDefaults = (): Schemas['CompanyTaxDefaults'] => ({
  configured: false,
  taxSystemCode: 'IN-GST',
  currency: 'INR',
  cgstRate: null,
  sgstRate: null,
  igstRate: null,
  pricesIncludeTax: false,
  updatedAt: null,
  version: 0,
})

export interface Caller {
  /** The Company Admin in person: the only one `x-auth: company-admin` admits. */
  companyAdmin: boolean
  can: (module: string, action: Schemas['Action']) => boolean
}

export interface Answer {
  status: number
  body?: unknown
}

const refuse = (status: number, code: string, title: string, errors?: Record<string, string[]>): Answer => ({
  status,
  body: { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-masters-1', ...(errors && { errors }) },
})
const forbidden = () => refuse(403, 'forbidden', 'You do not have access.')
const notFound = () => refuse(404, 'not-found', 'Not found')
const stale = () => refuse(409, 'conflict-version', 'The record was changed by someone else.')

const same = (a: string, b: string) => a.toLowerCase() === b.toLowerCase()
const byName = <T extends { name: string }>(items: T[]) => [...items].sort((a, b) => a.name.localeCompare(b.name))

function pageOf<T>(query: URLSearchParams, items: T[]) {
  const page = Number(query.get('page') ?? 1)
  const pageSize = Number(query.get('pageSize') ?? 25)
  return { page, pageSize, totalCount: items.length, hasNextPage: page * pageSize < items.length, items: items.slice((page - 1) * pageSize, page * pageSize) }
}

const ACTION: Record<string, Schemas['Action']> = { GET: 'view', POST: 'create', PUT: 'edit', DELETE: 'delete' }

/** An in-memory stand-in for the server of these operations. `path` is the part after `/v1/`; undefined: not one of them. */
export function mastersServer() {
  const state = { categories: categories(), brands: brands(), suppliers: suppliers(), defaults: taxDefaults(), changes: [] as Schemas['TaxRateChange'][], actorName: 'Asha Verma' }
  let sequence = 50

  function categoryAnswer(method: string, id: string | undefined, query: URLSearchParams, body: unknown): Answer {
    const list = state.categories
    if (method === 'GET') {
      const scope = query.get('scope') ?? 'all'
      return { status: 200, body: pageOf(query, byName(list.filter((c) => scope === 'all' || c.isGlobal === (scope === 'global')))) }
    }
    const current = list.find((c) => c.id === id)
    if (id && !current) return notFound()
    if (current?.isGlobal) return refuse(422, 'global-category-read-only', 'Global categories are read-only.')
    if (current && method === 'DELETE') {
      if (list.some((c) => c.parentId === current.id)) return refuse(422, 'category-in-use', 'The category has sub-categories.')
      state.categories = list.filter((c) => c !== current)
      return { status: 204 }
    }
    const write = body as Schemas['CategoryUpdate']
    if (current && write.version !== current.version) return stale()
    const parent = list.find((c) => c.id === write.parentId)
    if (write.parentId && (!parent || parent.parentId || parent === current)) return refuse(422, 'invalid-parent', 'Choose a top-level category as the parent.')
    if (list.some((c) => c !== current && (c.parentId ?? null) === (parent?.id ?? null) && same(c.name, write.name))) {
      return refuse(409, 'category-name-taken', 'The name is taken.')
    }
    const saved: Category = {
      id: current?.id ?? categoryId(++sequence),
      name: write.name,
      parentId: parent?.id ?? null,
      parentName: parent?.name ?? null,
      isGlobal: false,
      profileCode: write.profileCode,
      version: (current?.version ?? 0) + 1,
    }
    if (current) Object.assign(current, saved)
    else list.push(saved)
    return { status: current ? 200 : 201, body: saved }
  }

  function brandAnswer(method: string, id: string | undefined, query: URLSearchParams, body: unknown): Answer {
    const list = state.brands
    if (method === 'GET') {
      const q = (query.get('q') ?? '').toLowerCase()
      return { status: 200, body: pageOf(query, byName(list.filter((b) => b.name.toLowerCase().includes(q)))) }
    }
    const current = list.find((b) => b.id === id)
    if (id && !current) return notFound()
    if (current && method === 'DELETE') {
      state.brands = list.filter((b) => b !== current)
      return { status: 204 }
    }
    const write = body as Schemas['BrandUpdate']
    if (current && write.version !== current.version) return stale()
    if (list.some((b) => b !== current && same(b.name, write.name))) return refuse(409, 'brand-name-taken', 'The name is taken.')
    const saved = { id: current?.id ?? brandId(++sequence), name: write.name, version: (current?.version ?? 0) + 1 }
    if (current) Object.assign(current, saved)
    else list.push(saved)
    return { status: current ? 200 : 201, body: saved }
  }

  function supplierAnswer(method: string, id: string | undefined, query: URLSearchParams, body: unknown): Answer {
    const list = state.suppliers
    const current = list.find((s) => s.id === id)
    if (id && !current) return notFound()
    if (method === 'GET') {
      if (current) return { status: 200, body: current }
      const q = (query.get('q') ?? '').toLowerCase()
      const active = query.get('active')
      const found = list.filter(
        (s) => (s.name.toLowerCase().includes(q) || (s.gstin ?? '').toLowerCase().startsWith(q)) && (active === null || String(s.active) === active),
      )
      return { status: 200, body: pageOf(query, byName(found)) }
    }
    const write = body as Schemas['SupplierUpdate']
    if (current && write.version !== current.version) return stale()
    if (list.some((s) => s !== current && same(s.name, write.name))) return refuse(409, 'supplier-name-taken', 'The name is taken.')
    const gstin = write.gstin?.toUpperCase() ?? null
    if (gstin && list.some((s) => s !== current && s.gstin === gstin)) return refuse(409, 'supplier-gstin-taken', 'The GSTIN is taken.')
    const stateCode = gstin ? gstin.slice(0, 2) : (write.stateCode ?? '')
    if (gstin && write.stateCode && write.stateCode !== stateCode) return refuse(400, 'validation-failed', 'Not valid', { stateCode: ['The state differs from the state of the GSTIN.'] })
    const saved: Supplier = {
      ...write,
      id: current?.id ?? supplierId(++sequence),
      gstin,
      stateCode,
      stateName: STATE_NAMES[stateCode] ?? stateCode,
      pan: gstin ? gstin.slice(2, 12) : null,
      version: (current?.version ?? 0) + 1,
    }
    if (current) Object.assign(current, saved)
    else list.push(saved)
    return { status: current ? 200 : 201, body: saved }
  }

  function taxAnswer(method: string, path: string, query: URLSearchParams, body: unknown, caller: Caller): Answer {
    if (path === 'company/tax-defaults') {
      if (!caller.companyAdmin) return forbidden()
      if (method === 'GET') return { status: 200, body: state.defaults }
      const write = body as Schemas['CompanyTaxDefaultsUpdate']
      if (write.version !== state.defaults.version) return stale()
      if (write.cgstRate !== write.sgstRate || write.igstRate !== write.cgstRate + write.sgstRate) return refuse(422, 'invalid-tax-split', 'CGST and SGST must be equal, and IGST their sum.')
      if (!taxRates.some((rate) => rate.ratePercent === write.igstRate)) return refuse(422, 'rate-not-in-tax-master', 'Not a rate of the tax system.')
      const { configured, cgstRate, sgstRate, igstRate } = state.defaults
      if (!configured || igstRate !== write.igstRate) {
        state.changes.unshift({
          id: uuid(35, ++sequence),
          scope: 'default',
          source: 'manual',
          oldRates: configured ? { cgstRate: cgstRate ?? 0, sgstRate: sgstRate ?? 0, igstRate: igstRate ?? 0 } : null,
          newRates: { cgstRate: write.cgstRate, sgstRate: write.sgstRate, igstRate: write.igstRate },
          productsAffected: 0,
          changedByName: state.actorName,
          viaImpersonation: false,
          changedAt: new Date().toISOString(),
        })
      }
      state.defaults = { ...state.defaults, ...write, configured: true, updatedAt: '2026-12-05T10:00:00Z', version: state.defaults.version + 1 }
      return { status: 200, body: { ...state.defaults, productsUpdated: 0 } }
    }
    if (!caller.can('tax', 'view')) return forbidden()
    if (path === 'tax/rate-changes') return { status: 200, body: pageOf(query, state.changes) }
    if (path === 'tax/systems') return { status: 200, body: pageOf(query, [taxSystem]) }
    if (path === 'tax/rates') return { status: 200, body: pageOf(query, taxRates) }
    const q = (query.get('q') ?? '').toLowerCase()
    const found = hsnCodes.filter((h) => (/^[0-9]+$/.test(q) ? h.code.startsWith(q) : h.description.toLowerCase().includes(q)))
    return { status: 200, body: pageOf(query, found) }
  }

  function handle(method: string, path: string, query: URLSearchParams, body: unknown, caller: Caller): Answer | undefined {
    if (path === 'reference/compliance-profiles') return { status: 200, body: pageOf(query, referenceProfiles()) }
    if (['tax/systems', 'tax/rates', 'tax/hsn-codes', 'tax/rate-changes', 'company/tax-defaults'].includes(path)) return taxAnswer(method, path, query, body, caller)
    const [module, id, ...rest] = path.split('/')
    const answer = { categories: categoryAnswer, brands: brandAnswer, suppliers: supplierAnswer }[module as 'brands']
    if (!answer || rest.length) return undefined
    return caller.can(module ?? '', ACTION[method] ?? 'view') ? answer(method, id, query, body) : forbidden()
  }

  return { state, handle }
}
