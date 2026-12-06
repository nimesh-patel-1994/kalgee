// The WB-1.3.1 part of the mock API (company profile and settings, Master Configuration, the subscription view and
// units): in-memory, on the data and the server rules of `src/test/company-setup-fixtures.ts`, typed by the contract.
import type { Route } from '@playwright/test'
import type { components } from '../src/api/schema.ts'
import { companyProfile, companySettings, convert, evaluate, keyErrors, masterConfiguration, mySubscription, saveFeature, units } from '../src/test/company-setup-fixtures.ts'

type Schemas = components['schemas']

const uuid = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f22${String(n).padStart(2, '0')}`

export interface SetupStart {
  profile: () => Schemas['CompanyProfile']
  settings: Schemas['CompanySettings']
  config: Schemas['MasterConfiguration']
  units: Schemas['Unit'][]
  subscription: () => Schemas['MySubscription']
}

/** `start`: other data than the filled demo company (J-7 begins with a new one). */
export function setupMock(start?: SetupStart) {
  let saved: Schemas['CompanyProfile'] | undefined
  const profileNow = () => (saved ??= start ? start.profile() : { ...companyProfile })
  let settings = { ...(start?.settings ?? companySettings) }
  const config = start?.config ?? masterConfiguration()
  let list = start?.units ?? units()
  let sequence = 0

  const reply = (route: Route, status: number, body?: unknown) =>
    route.fulfill({
      status,
      ...(body !== undefined && { contentType: status >= 400 ? 'application/problem+json' : 'application/json', body: JSON.stringify(body) }),
    })
  const refuse = (route: Route, status: number, code: string, title: string) =>
    reply(route, status, { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-e2e-1' } satisfies Schemas['Problem'])
  const pageOf = <T>(url: URL, items: T[]) => {
    const page = Number(url.searchParams.get('page') ?? 1)
    const pageSize = Number(url.searchParams.get('pageSize') ?? 25)
    return { page, pageSize, totalCount: items.length, hasNextPage: page * pageSize < items.length, items: items.slice((page - 1) * pageSize, page * pageSize) }
  }
  const sorted = () => [...list].sort((a, b) => a.code.localeCompare(b.code))

  /** True when the request was one of these operations. `company`: the Company Admin (or 'login as'). */
  async function handle(route: Route, { company, grants }: { company: boolean; grants: boolean }) {
    const request = route.request()
    const url = new URL(request.url())
    const path = url.pathname.replace('/v1/', '')
    const method = request.method()
    const isUnits = path === 'units' || path.startsWith('units/') || path.startsWith('unit-conversions')
    const isSetup = ['company/profile', 'company/settings', 'company/subscription'].includes(path) || path.startsWith('company/master-configuration')
    if (!isUnits && !isSetup) return false
    if (isUnits ? !grants : !company) {
      await refuse(route, 403, 'forbidden', 'You do not have access.')
      return true
    }
    const body = method === 'GET' || method === 'DELETE' ? {} : (request.postDataJSON() as Record<string, unknown>)

    if (path === 'company/profile') {
      let profile = profileNow()
      if (method === 'PATCH') {
        if (body.version !== profile.version) return refuse(route, 409, 'conflict-version', 'Changed').then(() => true)
        profile = saved = { ...profile, ...(body as Partial<Schemas['CompanyProfile']>), version: profile.version + 1 }
      }
      await reply(route, 200, profile)
    } else if (path === 'company/settings') {
      if (method === 'PATCH') {
        if (body.version !== settings.version) return refuse(route, 409, 'conflict-version', 'Changed').then(() => true)
        const { bankName, branch, ifsc, accountHolder, bankAccountNumber, ...rest } = body as Schemas['CompanySettingsUpdate']
        const written = Object.fromEntries(Object.entries({ bankName, branch, ifsc, accountHolder }).filter(([, value]) => value !== undefined))
        settings = {
          ...settings,
          ...(rest as Partial<Schemas['CompanySettings']>),
          bank: { ...settings.bank, ...written, ...(bankAccountNumber && { accountNumber: { configured: true, last4: bankAccountNumber.slice(-4) } }) },
          version: settings.version + 1,
        }
        settings.effectiveIdleTimeoutMinutes = settings.idleTimeoutMinutes ?? 30
        settings.invoiceNumberExample = `${settings.invoicePrefix}/2627/00001`
      }
      await reply(route, 200, settings)
    } else if (path === 'company/subscription') {
      await reply(route, 200, start ? start.subscription() : mySubscription)
    } else if (path === 'company/master-configuration') {
      await reply(route, 200, { ...config, features: config.features.map((f) => (f.editable ? evaluate(f, config.ecommerceInPlan) : f)) })
    } else if (path.startsWith('company/master-configuration/')) {
      const index = config.features.findIndex((f) => f.code === path.split('/').pop())
      const feature = config.features[index]
      if (!feature || method !== 'PUT') return refuse(route, 404, 'not-found', 'Not found').then(() => true)
      if (body.version !== feature.version) return refuse(route, 409, 'conflict-version', 'Changed').then(() => true)
      const errors = keyErrors(body as Schemas['MasterConfigurationFeatureUpdate'])
      if (errors) {
        const invalid: Schemas['Problem'] = { type: 'urn:kalgee:problem:validation-failed', title: 'Not valid', status: 400, code: 'validation-failed', traceId: 'trace-e2e-1', errors }
        return reply(route, 400, invalid).then(() => true)
      }
      config.features[index] = saveFeature(feature, body as Schemas['MasterConfigurationFeatureUpdate'], config.ecommerceInPlan)
      await reply(route, 200, config.features[index])
    } else if (path === 'units/convert') {
      const query = url.searchParams
      const result = convert(list, Number(query.get('quantity')), query.get('fromUnitId') ?? '', query.get('toUnitId') ?? '')
      if (result) await reply(route, 200, result)
      else await refuse(route, 422, 'no-conversion', 'No conversion between these units.')
    } else if (path === 'units') {
      if (method === 'GET') await reply(route, 200, pageOf(url, sorted()) satisfies Schemas['PageUnit'])
      else {
        const write = body as Schemas['UnitWrite']
        if (list.some((u) => u.code.toLowerCase() === write.code.toLowerCase())) return refuse(route, 409, 'unit-code-taken', 'The code is taken.').then(() => true)
        const created: Schemas['Unit'] = { ...write, id: uuid(++sequence), conversion: null, version: 1 }
        list.push(created)
        await reply(route, 201, created)
      }
    } else if (path.startsWith('units/')) {
      const unit = list.find((u) => u.id === path.split('/')[1])
      if (!unit) await refuse(route, 404, 'not-found', 'Not found')
      else if (method === 'DELETE') {
        if (unit.conversion || list.some((u) => u.conversion?.toUnitId === unit.id)) await refuse(route, 422, 'unit-in-use', 'A conversion uses this unit.')
        else {
          list = list.filter((u) => u !== unit)
          await reply(route, 204)
        }
      } else {
        Object.assign(unit, body, { version: unit.version + 1 })
        await reply(route, 200, unit)
      }
    } else if (path === 'unit-conversions' && method === 'POST') {
      const write = body as Schemas['UnitConversionWrite']
      const from = list.find((u) => u.id === write.fromUnitId)
      const to = list.find((u) => u.id === write.toUnitId)
      if (!from || !to) await refuse(route, 404, 'not-found', 'Not found')
      else if (from.conversion) await refuse(route, 409, 'conversion-exists', 'This unit already has a conversion.')
      else if (from === to || to.conversion || list.some((u) => u.conversion?.toUnitId === from.id)) await refuse(route, 422, 'invalid-conversion', 'This conversion is not allowed.')
      else {
        from.conversion = { id: uuid(++sequence), toUnitId: to.id, toUnitCode: to.code, factor: write.factor }
        await reply(route, 201, { id: from.conversion.id, fromUnitId: from.id, fromUnitCode: from.code, toUnitId: to.id, toUnitCode: to.code, factor: write.factor } satisfies Schemas['UnitConversion'])
      }
    } else if (path.startsWith('unit-conversions/') && method === 'DELETE') {
      const owner = list.find((u) => u.conversion?.id === path.split('/')[1])
      if (!owner) await refuse(route, 404, 'not-found', 'Not found')
      else {
        owner.conversion = null
        await reply(route, 204)
      }
    } else await refuse(route, 404, 'not-found', 'Not found')
    return true
  }

  /** The rows of a completed units import: units first, then their conversions, so the base may come later in the file. */
  function importUnits(rows: Record<string, string | null>[]) {
    for (const row of rows) list.push({ id: uuid(++sequence), code: row.code ?? '', name: row.name ?? '', decimals: Number(row.decimals), conversion: null, version: 1 })
    for (const row of rows) {
      const from = list.find((u) => u.code === row.code)
      const to = list.find((u) => u.code === row.convertsTo)
      if (from && to) from.conversion = { id: uuid(++sequence), toUnitId: to.id, toUnitCode: to.code, factor: Number(row.factor) }
    }
  }

  return { handle, importUnits }
}
