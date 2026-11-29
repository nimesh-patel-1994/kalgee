// Dummy data of the WB-1.1.3 operations, typed by the contract so a contract change breaks the fixtures.
import type { components } from '@/api/schema'

type Schemas = components['schemas']

export const modules: Schemas['Module'][] = [
  { code: 'staff', name: 'Staff', allowedActions: ['view', 'create', 'edit'] },
  { code: 'roles', name: 'Roles', allowedActions: ['view', 'create', 'edit', 'delete'] },
  { code: 'audit', name: 'Audit trail', allowedActions: ['view', 'export'] },
  { code: 'products', name: 'Products', allowedActions: ['view', 'create', 'edit', 'delete', 'export'] },
]

/** A Company Admin whose role holds everything except `export`. */
export const adminPermissions: Schemas['MyPermissions'] = {
  roleKind: 'company_admin',
  impersonating: false,
  permissions: [
    { module: 'staff', actions: ['view', 'create', 'edit'] },
    { module: 'roles', actions: ['view', 'create', 'edit', 'delete'] },
    { module: 'audit', actions: ['view'] },
    { module: 'products', actions: ['view', 'create', 'edit', 'delete'] },
  ],
  enabledModules: ['staff', 'roles', 'audit', 'products'],
}

export const staffPermissions = (permissions: Schemas['ModulePermission'][]): Schemas['MyPermissions'] => ({
  roleKind: 'staff',
  impersonating: false,
  permissions,
  enabledModules: ['staff', 'roles', 'audit', 'products'],
})

export const superAdminPermissions: Schemas['MyPermissions'] = { roleKind: 'super_admin', permissions: [], enabledModules: [] }

export const roleId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f03${String(n).padStart(2, '0')}`
export const staffId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f04${String(n).padStart(2, '0')}`

export const salesRole: Schemas['Role'] = {
  id: roleId(1),
  name: 'Sales',
  description: 'Counter sales team',
  isSystem: false,
  userCount: 2,
  permissions: [{ module: 'products', actions: ['view'] }],
  version: 3,
}

export const staffMember: Schemas['Staff'] = {
  id: staffId(1),
  fullName: 'Ravi Kumar',
  email: 'ravi@example.test',
  mobile: '+919811111111',
  status: 'active',
  roles: [{ id: salesRole.id, name: salesRole.name }],
  photoFileId: null,
  lastLoginAt: null,
  version: 5,
}

export const systemAdminRole: Schemas['Role'] = {
  id: roleId(10),
  name: 'Company Admin – full',
  description: 'Every action of every module',
  isSystem: true,
  userCount: 1,
  permissions: modules.map((m) => ({ module: m.code, actions: m.allowedActions })),
  version: 1,
}

export const page = <T>(items: T[]) => ({ page: 1, pageSize: 25, totalCount: items.length, hasNextPage: false, items })
