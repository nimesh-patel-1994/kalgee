// Dummy data and the server rules of the WB-1.3.3 import and export operations, typed by the contract.
// Used by the unit tests (MSW) and by the mocked browser journeys, so it imports types only.
import type { components } from '../api/schema.ts'

type Schemas = components['schemas']
type Job = Schemas['ImportJob']
type Row = Schemas['ImportRow']

const uuid = (kind: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f${String(kind).padStart(2, '0')}${String(n).padStart(2, '0')}`
export const jobId = (n: number) => uuid(40, n)
export const rowId = (n: number) => uuid(41, n)

const columns: Schemas['ImportColumn'][] = [
  { key: 'code', header: 'code', required: true, description: 'Short unit code' },
  { key: 'name', header: 'name', required: true },
  { key: 'decimals', header: 'decimals', required: true },
  { key: 'convertsTo', header: 'convertsTo', required: false, description: 'Code of the base unit' },
  { key: 'factor', header: 'factor', required: false },
]

const KNOWN_UNITS = ['kg', 'g', 'l', 'ml', 'pcs']

const row = (n: number, values: Record<string, string | null>): Row => ({ id: rowId(n), rowNumber: n + 1, status: 'pending', action: null, values, errors: [], version: 1 })

/** A units file: one row names an unknown unit; one holds markup that must stay text. */
const unitRows = (): Row[] => [
  row(1, { code: 'sack', name: 'Sack of twenty five kilograms for the wholesale counter', decimals: '0', convertsTo: 'kg', factor: '25' }),
  row(2, { code: 'crate', name: 'Crate', decimals: '0', convertsTo: 'palet', factor: '12' }),
  row(3, { code: 'tin', name: '<img src=x onerror=alert(1)>', decimals: '0', convertsTo: null, factor: null }),
]

const productColumns: Schemas['ImportColumn'][] = [
  { key: 'sku', header: 'sku', required: true },
  { key: 'name', header: 'name', required: true },
  { key: 'category', header: 'category', required: true },
  { key: 'unit', header: 'unit', required: true },
  { key: 'mrp', header: 'mrp', required: true },
  { key: 'sellingPrice', header: 'sellingPrice', required: true },
  { key: 'hsnCode', header: 'hsnCode', required: true },
  { key: 'ingredients', header: 'ingredients', required: false },
  { key: 'netQuantity', header: 'netQuantity', required: false },
]

/** A products file: one row has no HSN code, one a 3-digit code; only the first fills a compliance column. */
const productRows = (): Row[] => [
  row(1, { sku: 'MM-300', name: 'Masala Mix 300 g', category: 'Food > Spice mixes', unit: 'pcs', mrp: '140', sellingPrice: '130', hsnCode: '2106', ingredients: 'Coriander, cumin', netQuantity: null }),
  row(2, { sku: 'TS-100', name: 'Tea spice 100 g', category: 'Food > Spice mixes', unit: 'pcs', mrp: '60', sellingPrice: '55', hsnCode: '', ingredients: null, netQuantity: null }),
  row(3, { sku: 'CH-50', name: 'Chilli flakes 50 g', category: 'Food > Spice mixes', unit: 'pcs', mrp: '40', sellingPrice: '38', hsnCode: '090', ingredients: null, netQuantity: null }),
]

function checkProduct(item: Row): Schemas['ImportRowError'][] {
  const hsn = item.values.hsnCode ?? ''
  if (hsn === '') return [{ column: 'hsnCode', code: 'required', message: 'The HSN code is required.' }]
  return /^\d{4,8}$/.test(hsn) ? [] : [{ column: 'hsnCode', code: 'invalid-hsn', message: 'The HSN code must have 4 to 8 digits.' }]
}

function check(item: Row) {
  const target = item.values.convertsTo
  const errors: Schemas['ImportRowError'][] =
    'hsnCode' in item.values ? checkProduct(item) : target && !KNOWN_UNITS.includes(target) ? [{ column: 'convertsTo', code: 'unknown-unit', message: 'No unit has this code.' }] : []
  item.errors = errors
  item.status = errors.length > 0 ? 'invalid' : 'valid'
  item.action = errors.length > 0 ? null : 'create'
}

export interface ImportCaller {
  can: (module: string, action: Schemas['Action']) => boolean
}

export interface ImportAnswer {
  status: number
  body?: unknown
  file?: { name: string; type: string; content: string }
}

const refuse = (status: number, code: string, title: string, extra: Record<string, unknown> = {}): ImportAnswer => ({
  status,
  body: { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-imports-1', ...extra },
})

const file = (name: string, format: string, content: string): ImportAnswer => ({
  status: 200,
  file: { name, type: format === 'csv' ? 'text/csv' : 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', content },
})

/** An in-memory stand-in for the server. `path` is the part after `/v1/`; undefined: not one of these operations. */
export function importsServer() {
  const state = {
    job: undefined as Job | undefined,
    rows: [] as Row[],
    /** How often the status is still answered as running before the background work "finishes". */
    polls: 0,
    waited: 0,
  }

  function count(job: Job) {
    job.totalRows = state.rows.length
    job.validRows = state.rows.filter((item) => item.status === 'valid' || item.status === 'imported').length
    job.invalidRows = state.rows.length - job.validRows
  }

  function finish(job: Job) {
    if (job.status === 'validating') {
      state.rows.forEach(check)
      job.status = 'previewed'
      count(job)
    } else {
      for (const item of state.rows) item.status = item.status === 'valid' ? 'imported' : 'skipped'
      count(job)
      job.status = 'completed'
      job.importedRows = job.validRows
      job.createdCount = job.validRows
      job.completedAt = '2026-12-06T09:01:00Z'
    }
    job.version++
  }

  function start(job: Job, status: 'validating' | 'confirming') {
    job.status = status
    job.version++
    state.waited = 0
  }

  function upload(entity: Job['entity']): Job {
    state.rows = entity === 'products' ? productRows() : unitRows()
    state.waited = 0
    state.job = {
      id: jobId(1),
      entity,
      status: 'validating',
      format: 'csv',
      fileName: `${entity}.csv`,
      totalRows: state.rows.length,
      validRows: 0,
      invalidRows: 0,
      importedRows: 0,
      createdCount: 0,
      updatedCount: 0,
      unchangedCount: 0,
      columns: entity === 'products' ? productColumns : columns,
      createdAt: '2026-12-06T09:00:00Z',
      createdByName: 'Asha Verma',
      version: 1,
    }
    return state.job
  }

  function handle(method: string, path: string, query: URLSearchParams, body: unknown, caller: ImportCaller): ImportAnswer | undefined {
    const [area, first, second, third] = path.split('/')
    const format = query.get('format') ?? 'xlsx'
    const forbidden = () => refuse(403, 'forbidden', 'You do not have access.')
    if (area === 'exports') {
      if (!caller.can(first ?? '', 'export')) return forbidden()
      return file(`${first}-20261206.${format}`, format, 'code,name\r\nkg,Kilogram\r\n')
    }
    if (area === 'imports') {
      if (!caller.can(first ?? '', 'create')) return forbidden()
      if (second === 'template') return file(`${first}-template.${format}`, format, 'code,name,decimals,convertsTo,factor\r\n')
      return { status: 201, body: upload(first as Job['entity']) }
    }
    if (area !== 'import-jobs') return undefined
    const job = state.job
    if (!job || job.id !== first) return refuse(404, 'not-found', 'Not found')
    if (!caller.can(job.entity, 'create')) return forbidden()
    if (!second) {
      if (job.status === 'validating' || job.status === 'confirming') {
        if (state.waited++ >= state.polls) finish(job)
      }
      return { status: 200, body: { ...job } }
    }
    if (second === 'rows' && method === 'GET') {
      const status = query.get('status')
      const items = state.rows.filter((item) => !status || item.status === status)
      const page = Number(query.get('page') ?? 1)
      const pageSize = Number(query.get('pageSize') ?? 25)
      return { status: 200, body: { page, pageSize, totalCount: items.length, hasNextPage: page * pageSize < items.length, items: structuredClone(items.slice((page - 1) * pageSize, page * pageSize)) } }
    }
    if (second === 'rows') {
      const item = state.rows.find((entry) => entry.id === third)
      if (!item) return refuse(404, 'not-found', 'Not found')
      if (job.status !== 'previewed') return refuse(409, 'import-not-editable', 'The import cannot be changed.')
      const write = body as Schemas['ImportRowFix']
      if (write.version !== item.version) return refuse(409, 'conflict-version', 'The row was changed.')
      item.values = { ...item.values, ...write.values }
      item.version++
      check(item)
      count(job)
      job.version++
      return { status: 200, body: structuredClone(item) }
    }
    if (second === 'revalidate') {
      if (job.status !== 'previewed') return refuse(409, 'import-not-editable', 'The import cannot be changed.')
      start(job, 'validating')
      return { status: 202, body: { ...job } }
    }
    if (job.status === 'confirming' || job.status === 'completed') return { status: 200, body: { ...job } }
    if ((body as Schemas['VersionOnly']).version !== job.version) return refuse(409, 'conflict-version', 'The import was changed.')
    start(job, 'confirming')
    return { status: 202, body: { ...job } }
  }

  return { state, handle, upload }
}
