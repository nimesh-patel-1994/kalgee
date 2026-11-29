// Dummy data of the WB-1.1.4 operations, typed by the contract so a contract change breaks the fixtures.
import type { components } from '@/api/schema'
import { adminPermissions } from './access-fixtures'
import { me } from './handlers'

type Schemas = components['schemas']

export const companyId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f08${String(n).padStart(2, '0')}`

export const company: Schemas['Company'] = {
  id: companyId(1),
  name: 'Sunrise Foods',
  gstin: '24AAAAA0000A1Z8',
  pan: 'AAAAA0000A',
  stateCode: '24',
  stateName: 'Gujarat',
  status: 'active',
  adminName: null,
  hasAdmin: false,
  deleted: false,
  createdAt: '2026-11-16T08:00:00Z',
  logoFileId: null,
  address: { line1: '12 Market Road', line2: null, city: 'Ahmedabad', pincode: '380001' },
  contactEmail: 'office@sunrise.example.test',
  contactPhone: '+91 79 4000 0000',
  currency: 'INR',
  timezone: 'Asia/Kolkata',
  fyStartMonth: 4,
  version: 7,
}

export const gstStates: Schemas['PageGstState'] = {
  page: 1,
  pageSize: 100,
  totalCount: 2,
  hasNextPage: false,
  items: [
    { code: '24', name: 'Gujarat' },
    { code: '27', name: 'Maharashtra' },
  ],
}

export const companyAdmin: Schemas['CompanyAdmin'] = {
  id: companyId(11),
  companyId: company.id,
  fullName: 'Asha Verma',
  email: 'asha@example.test',
  mobile: '+919800000000',
  status: 'active',
  adminRoleId: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0310',
  adminRoleName: 'Company Admin – full',
  lastLoginAt: null,
  version: 2,
}

export const usage: Schemas['CompanyUsage'] = { users: 3, products: 0, ordersThisMonth: 0, storageBytes: 1_572_864 }

export const superAdminMe: Schemas['Me'] = { ...me, fullName: 'Platform Owner', email: 'owner@example.test', roleKind: 'super_admin', company: null }

export const impersonationToken = (expiresInMs = 30 * 60_000): Schemas['ImpersonationToken'] => ({
  accessToken: 'company-token-1',
  expiresAt: new Date(Date.now() + expiresInMs).toISOString(),
  companyId: company.id,
  companyName: company.name,
})

/** `/v1/me` of the Super Admin while acting as the company. */
export const impersonatingMe: Schemas['Me'] = {
  ...superAdminMe,
  company: { id: company.id, name: company.name, status: 'active', logoFileId: null },
  impersonation: { companyId: company.id, companyName: company.name, expiresAt: '2026-11-29T10:00:00Z' },
}

export const impersonatingPermissions: Schemas['MyPermissions'] = { ...adminPermissions, roleKind: 'super_admin', impersonating: true }
