// The WB-1.1.3 part of the mock API (roles, staff, permissions, files, audit): in-memory, dummy data, with bodies typed by
// the contract so `npm run typecheck` fails when the mock drifts. It mirrors the server rules the journeys rely on.
import type { Route } from '@playwright/test'
import type { components } from '../src/api/schema.ts'

type Schemas = components['schemas']

const uuid = (kind: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f${String(kind).padStart(2, '0')}${String(n).padStart(2, '0')}`

export const INVITE_TOKEN = 'invite-token-0123456789abcdef'

const modules: Schemas['Module'][] = [
  { code: 'staff', name: 'Staff', allowedActions: ['view', 'create', 'edit'] },
  { code: 'roles', name: 'Roles', allowedActions: ['view', 'create', 'edit', 'delete'] },
  { code: 'audit', name: 'Audit trail', allowedActions: ['view', 'export'] },
  { code: 'products', name: 'Products', allowedActions: ['view', 'create', 'edit', 'delete', 'export'] },
  { code: 'units', name: 'Units', allowedActions: ['view', 'create', 'edit', 'delete', 'export'] },
  { code: 'categories', name: 'Categories', allowedActions: ['view', 'create', 'edit', 'delete', 'export'] },
  { code: 'brands', name: 'Brands', allowedActions: ['view', 'create', 'edit', 'delete', 'export'] },
  { code: 'suppliers', name: 'Suppliers', allowedActions: ['view', 'create', 'edit', 'delete', 'export'] },
  { code: 'tax', name: 'Tax', allowedActions: ['view', 'create', 'edit', 'delete'] },
  { code: 'stock', name: 'Stock', allowedActions: ['view', 'create', 'edit'] },
  { code: 'raw_materials', name: 'Raw materials', allowedActions: ['view', 'create', 'edit'] },
  { code: 'packing_items', name: 'Packing items', allowedActions: ['view', 'create', 'edit'] },
  { code: 'labels', name: 'Labels', allowedActions: ['view', 'create', 'edit'] },
  { code: 'alerts', name: 'Alerts', allowedActions: ['view', 'edit'] },
  { code: 'purchase_orders', name: 'Purchase orders', allowedActions: ['view', 'create', 'edit'] },
  { code: 'goods_receipts', name: 'Goods receipts', allowedActions: ['view', 'create'] },
  { code: 'purchase_bills', name: 'Purchase bills', allowedActions: ['view', 'create'] },
  { code: 'purchase_returns', name: 'Purchase returns', allowedActions: ['view', 'create'] },
  { code: 'supplier_payments', name: 'Supplier payments', allowedActions: ['view', 'create'] },
  { code: 'customers', name: 'Customers', allowedActions: ['view', 'create', 'edit'] },
  { code: 'sales_invoices', name: 'Sales invoices', allowedActions: ['view', 'create', 'edit'] },
  { code: 'customer_receipts', name: 'Customer receipts', allowedActions: ['view', 'create'] },
  { code: 'sales_returns', name: 'Sales returns', allowedActions: ['view', 'create'] },
  { code: 'delivery_challans', name: 'Delivery challans', allowedActions: ['view', 'create', 'edit'] },
]

/** The Company Admin's role holds everything except `export`. */
const adminGrants: Schemas['ModulePermission'][] = modules.map((m) => ({ module: m.code, actions: m.allowedActions.filter((a) => a !== 'export') }))

const adminRoles: Schemas['Role'][] = [
  { id: uuid(7, 1), name: 'Company Admin – full', description: 'Every action of every module', isSystem: true, userCount: 1, permissions: modules.map((m) => ({ module: m.code, actions: m.allowedActions })), version: 1 },
  { id: uuid(7, 2), name: 'Company Admin without export', description: null, isSystem: false, userCount: 0, permissions: adminGrants, version: 1 },
]

export interface StaffAccount {
  record: Schemas['Staff']
  password?: string
}

const COMPANY_ADMIN_ACTOR: Pick<Schemas['AuditEntry'], 'actorName' | 'actorRoleKind' | 'viaImpersonation'> = { actorName: 'Asha Verma', actorRoleKind: 'company_admin' }

/** `salesStock`: the Sales role may also view and adjust stock (WB-1.4.2). `buyer`: and raise purchase orders from alerts (WB-2.1.1). */
export function accessMock({ salesStock = false, buyer = false }: { salesStock?: boolean; buyer?: boolean } = {}) {
  const roles: Schemas['Role'][] = [
    { id: uuid(3, 1), name: 'Sales', description: 'Counter sales team', isSystem: false, userCount: 1, permissions: [{ module: 'products', actions: ['view'] }, ...(salesStock ? [{ module: 'stock', actions: ['view' as const, 'edit' as const] }] : []), ...(buyer ? [{ module: 'alerts', actions: ['view' as const] }, { module: 'purchase_orders', actions: ['view' as const, 'create' as const, 'edit' as const] }, ...['suppliers', 'raw_materials', 'tax'].map((module) => ({ module, actions: ['view' as const] }))] : [])], version: 1 },
  ]
  const staff: StaffAccount[] = [
    {
      password: 'ravi-password-1', // secret-scan:ignore (dummy test value or field name, not a secret)
      record: { id: uuid(4, 1), fullName: 'Ravi Kumar with a rather long family name', email: 'ravi@example.test', mobile: '+919811111111', status: 'active', roles: [{ id: roles[0].id, name: 'Sales' }], photoFileId: null, version: 1 },
    },
  ]
  const audit: Schemas['AuditEntry'][] = []
  /** Who the audit trail names; changed by the caller of `handle`. */
  let actor: Pick<Schemas['AuditEntry'], 'actorName' | 'actorRoleKind' | 'viaImpersonation'> = COMPANY_ADMIN_ACTOR

  const record = (entityType: string, entityId: string, action: string, changes: Schemas['AuditEntry']['changes']) =>
    audit.unshift({ id: uuid(6, audit.length + 1), occurredAt: new Date().toISOString(), ...actor, entityType, entityId, action, changes, labels: {} })

  const permissionsOf = (account: StaffAccount | 'company_admin' | 'super_admin'): Schemas['MyPermissions'] => {
    if (account === 'super_admin') return { roleKind: 'super_admin', permissions: [], enabledModules: [] }
    const permissions =
      account === 'company_admin'
        ? adminGrants
        : account.record.roles.flatMap((ref) => roles.find((r) => r.id === ref.id)?.permissions ?? [])
    return { roleKind: account === 'company_admin' ? 'company_admin' : 'staff', permissions, enabledModules: modules.map((m) => m.code) }
  }

  const pageOf = <T>(url: URL, items: T[]) => {
    const page = Number(url.searchParams.get('page') ?? 1)
    const pageSize = Number(url.searchParams.get('pageSize') ?? 25)
    const slice = items.slice((page - 1) * pageSize, page * pageSize)
    return { page, pageSize, totalCount: items.length, hasNextPage: page * pageSize < items.length, items: slice }
  }

  /** Answers a signed-in request of this part of the API; false when the path is not one of it. */
  async function handle(route: Route, mine: Schemas['MyPermissions'], by = COMPANY_ADMIN_ACTOR): Promise<boolean> {
    actor = by
    const request = route.request()
    const url = new URL(request.url())
    const method = request.method()
    const parts = url.pathname.split('/').slice(2) // after /v1
    const reply = async (status: number, body?: unknown) => {
      await route.fulfill({ status, contentType: status >= 400 ? 'application/problem+json' : 'application/json', body: body === undefined ? '' : JSON.stringify(body) })
      return true
    }
    const problem = (status: number, code: string, title: string, extra: Record<string, unknown> = {}) =>
      reply(status, { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-e2e-2', ...extra } satisfies Schemas['Problem'])
    const can = (module: string, action: Schemas['Action']) => mine.permissions.some((p) => p.module === module && p.actions.includes(action))
    const path = parts.join('/')

    if (path === 'me/permissions') return reply(200, mine satisfies Schemas['MyPermissions'])
    if (path === 'modules') return reply(200, pageOf(url, modules) satisfies Schemas['PageModule'])

    if (parts[0] === 'platform' && parts[1] === 'admin-roles') {
      if (mine.roleKind !== 'super_admin') return problem(403, 'forbidden', 'Forbidden')
      if (!parts[2]) return reply(200, pageOf(url, adminRoles) satisfies Schemas['PageRoleSummary'])
      const role = adminRoles.find((r) => r.id === parts[2])
      return role ? reply(200, role) : problem(404, 'not-found', 'Not found')
    }

    if (parts[0] === 'roles') {
      const action = ({ GET: 'view', POST: 'create', PUT: 'edit', DELETE: 'delete' } as const)[method as 'GET']
      if (!can('roles', action)) return problem(403, 'forbidden', 'Forbidden')
      if (method === 'GET' && !parts[1]) return reply(200, pageOf(url, roles) satisfies Schemas['PageRoleSummary'])
      if (method === 'POST') {
        const body = request.postDataJSON() as Schemas['RoleWrite']
        const refused = body.permissions.flatMap((p) => p.actions.filter((a) => !can(p.module, a)).map((a) => `${p.module}:${a}`))
        if (refused.length) {
          const pairs = refused.map((grant) => ({ module: grant.split(':')[0], action: grant.split(':')[1] }))
          return problem(422, 'permission-not-grantable', 'Not allowed', { errors: { permissions: refused }, refused: pairs })
        }
        const role: Schemas['Role'] = { id: uuid(3, roles.length + 1), name: body.name, description: body.description, isSystem: false, userCount: 0, permissions: body.permissions, version: 1 }
        roles.push(role)
        record('role', role.id, 'create', { name: { old: null, new: role.name }, permissions: { old: null, new: body.permissions.flatMap((p) => p.actions.map((a) => `${p.module}:${a}`)) } })
        return reply(201, role)
      }
      const role = roles.find((r) => r.id === parts[1])
      return role ? reply(200, role) : problem(404, 'not-found', 'Not found')
    }

    if (parts[0] === 'staff') {
      if (!can('staff', method === 'GET' ? 'view' : method === 'POST' && !parts[1] ? 'create' : 'edit')) return problem(403, 'forbidden', 'Forbidden')
      if (method === 'GET' && !parts[1]) return reply(200, pageOf(url, staff.map((s) => s.record)) satisfies Schemas['PageStaffSummary'])
      if (method === 'POST' && !parts[1]) {
        const body = request.postDataJSON() as Schemas['StaffCreate']
        if (staff.some((s) => s.record.email === body.email)) return problem(409, 'email-taken', 'Taken')
        const created: Schemas['Staff'] = {
          id: uuid(4, staff.length + 1),
          fullName: body.fullName,
          email: body.email,
          mobile: body.mobile ?? null,
          status: 'invited',
          roles: body.roleIds.map((id) => ({ id, name: roles.find((r) => r.id === id)?.name })),
          photoFileId: body.photoFileId ?? null,
          version: 1,
        }
        staff.push({ record: created })
        for (const role of roles) if (body.roleIds.includes(role.id)) role.userCount++
        record('user', created.id, 'create', { fullName: { old: null, new: created.fullName } })
        return reply(201, created)
      }
      const account = staff.find((s) => s.record.id === parts[1])
      if (!account) return problem(404, 'not-found', 'Not found')
      if (parts[2]) {
        const status = parts[2] === 'activate' ? 'active' : 'inactive'
        record('user', account.record.id, parts[2], { status: { old: account.record.status, new: status } })
        account.record = { ...account.record, status, version: account.record.version + 1 }
      }
      return reply(200, account.record)
    }

    if (path === 'audit-log') {
      if (!can('audit', 'view')) return problem(403, 'forbidden', 'Forbidden')
      const entityId = url.searchParams.get('entityId')
      return reply(200, pageOf(url, audit.filter((e) => e.entityId === entityId)) satisfies Schemas['PageAuditEntry'])
    }
    return false
  }

  /** The invite link of the newest invited staff member sets the first password. */
  function acceptInvite(password: string) {
    const account = staff.findLast((s) => s.record.status === 'invited')
    if (!account) return false
    account.password = password // secret-scan:ignore (dummy test value or field name, not a secret)
    account.record = { ...account.record, status: 'active' }
    return true
  }

  /** What a Super Admin has while acting as a company. */
  const everything: Schemas['MyPermissions'] = {
    roleKind: 'super_admin',
    impersonating: true,
    permissions: modules.map((m) => ({ module: m.code, actions: m.allowedActions })),
    enabledModules: modules.map((m) => m.code),
  }

  return { staff, handle, permissionsOf, acceptInvite, everything }
}
