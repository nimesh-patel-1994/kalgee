// The "company set up from zero" variant of the WB-1.3 mocks (J-7): the new company has no units, brands, suppliers,
// own categories or staff, its profile and plan come from what the Super Admin entered, and its imports and exports
// work on the demo files in docs/demo/data/MS-1.3. Dummy data only.
import { readFileSync } from 'node:fs'
import type { components } from '../src/api/schema.ts'
import { masterConfiguration } from '../src/test/company-setup-fixtures.ts'
import { brandId, STATE_NAMES, supplierId } from '../src/test/masters-fixtures.ts'
import type { accessMock } from './mock-access.ts'
import type { companyMock } from './mock-companies.ts'
import { importsMock } from './mock-imports.ts'
import { mastersMock } from './mock-masters.ts'
import { setupMock } from './mock-setup.ts'

type Schemas = components['schemas']
type Values = Record<string, string | null>

export const demoFile = (name: string) => new URL(`../../../docs/demo/data/MS-1.3/${name}.csv`, import.meta.url)

/** shortcut(UI-043): splits on commas; the demo files hold no quoted value. */
export function demoRows(name: string): Values[] {
  const [header = '', ...lines] = readFileSync(demoFile(name), 'utf8').trim().split(/\r?\n/)
  const keys = header.split(',')
  return lines.map((line) => {
    const cells = line.split(',')
    return Object.fromEntries(keys.map((key, index) => [key, cells[index] || null]))
  })
}

const supplier = (row: Values, index: number): Schemas['Supplier'] => {
  const gstin = row.gstin ?? null
  const stateCode = gstin?.slice(0, 2) ?? row.stateCode ?? ''
  return {
    id: supplierId(60 + index),
    name: row.name ?? '',
    gstin,
    stateCode,
    stateName: STATE_NAMES[stateCode] ?? stateCode,
    pan: gstin?.slice(2, 12) ?? null,
    contactPerson: row.contactPerson ?? null,
    phone: row.phone ?? null,
    email: row.email ?? null,
    address: { line1: row.addressLine1 ?? null, line2: row.addressLine2 ?? null, city: row.city ?? null, pincode: row.pincode ?? null },
    paymentTermsDays: Number(row.paymentTermsDays ?? 0),
    active: row.active !== 'no',
    version: 1,
  }
}

export function newCompanyMocks({
  access,
  companies,
  companyId,
}: {
  access: ReturnType<typeof accessMock>
  companies: ReturnType<typeof companyMock>
  /** The company of the signed-in Company Admin. */
  companyId: () => string
}) {
  access.staff.splice(0)
  const masters = mastersMock()
  masters.state.categories = masters.state.categories.filter((category) => category.isGlobal && !category.parentId)
  masters.state.brands = []
  masters.state.suppliers = []

  const profile = (): Schemas['CompanyProfile'] => {
    const company = companies.recordOf(companyId())
    if (!company) throw new Error('Sign in as the Company Admin first.')
    const { id, name, gstin, pan, stateCode, stateName, address, contactEmail, contactPhone, currency, timezone, fyStartMonth } = company
    return { id, name, logoFileId: null, gstin, pan, stateCode, stateName: stateName ?? stateCode, address, contactEmail, contactPhone, currency, timezone, fyStartMonth, version: 1 }
  }
  const subscription = (): Schemas['MySubscription'] => {
    const current = companies.billingFacts(companyId())?.subscription
    const staff = access.staff.filter((member) => member.record.status !== 'inactive').length
    return {
      subscription: current ?? null,
      renewalDate: current ? new Date(Date.parse(current.endDate) + 86_400_000).toISOString().slice(0, 10) : null,
      usage: { staff: { used: staff, max: current?.limits.maxStaff ?? null }, products: { used: 0, max: current?.limits.maxProducts ?? null }, ordersThisMonth: { used: 0, max: null }, storageBytes: 0 },
    }
  }
  const config = masterConfiguration()
  config.features = config.features.map((feature) => ({ ...feature, settings: {} }))
  const setup = setupMock({
    profile,
    subscription,
    config,
    units: [],
    settings: {
      fssaiLicenceNumber: null,
      bank: { bankName: null, branch: null, ifsc: null, accountHolder: null, accountNumber: { configured: false, last4: null } },
      invoiceTemplate: 'standard',
      invoicePrefix: 'INV',
      printBankOnInvoice: true,
      invoiceNumberExample: 'INV/2627/00001',
      expiryAlertDays: [30, 15, 7],
      approvalValue: 5000,
      idleTimeoutMinutes: null,
      effectiveIdleTimeoutMinutes: 30,
      rmcPriceBasis: 'average',
      stockRules: { fefo: true, negativeStockAllowed: false },
      updatedAt: null,
      version: 0,
    },
  })

  const imports = importsMock({
    rows: demoRows,
    imported: (entity, rows) => {
      if (entity === 'units') setup.importUnits(rows)
      else if (entity === 'brands') masters.state.brands.push(...rows.map((row, index) => ({ id: brandId(60 + index), name: row.name ?? '', version: 1 })))
      else if (entity === 'suppliers') masters.state.suppliers.push(...rows.map(supplier))
    },
    exported: () => ['name,gstin', ...masters.state.suppliers.map((s) => `${s.name},${s.gstin ?? ''}`), ''].join('\r\n'),
  })

  return { setup, masters, imports }
}
