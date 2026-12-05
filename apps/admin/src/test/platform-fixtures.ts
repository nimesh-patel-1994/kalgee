// Dummy data of the WB-1.2.3 platform administration operations, typed by the contract so a contract change breaks the fixtures.
import type { components } from '@/api/schema'
import { company } from './company-fixtures'

type Schemas = components['schemas']

const id = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f20${String(n).padStart(2, '0')}`

export const dashboard: Schemas['PlatformDashboard'] = {
  totalCompanies: 10,
  activeCompanies: 7,
  trialCompanies: 3,
  expiredCompanies: 0,
  suspendedCompanies: 0,
  revenueByPlan: [{ planName: 'Starter', taxableValue: 123456 }],
  newSignups: [{ month: '2026-11', count: 2 }],
  expiringSoon: [{ companyId: company.id, companyName: company.name, planName: 'Starter', endDate: '2026-12-03' }],
}

export const maintenance: Schemas['Announcement'] = {
  id: id(1),
  kind: 'maintenance',
  title: 'Planned maintenance',
  body: 'The service pauses on Sunday.\n<b>Save your work.</b>',
  startsAt: '2026-11-28T03:30:00Z',
  endsAt: '2026-12-06T03:30:00Z',
  version: 1,
}

export const profiles: Schemas['ComplianceProfile'][] = [
  {
    code: 'food',
    name: 'Food',
    fields: [
      { code: 'fssai', label: 'FSSAI licence number', type: 'text', required: true },
      { code: 'diet', label: 'Diet mark', type: 'choice', required: false, choices: ['Vegetarian', 'Non-vegetarian'] },
    ],
  },
  { code: 'packaged', name: 'Packaged goods', fields: [] },
  { code: 'other', name: 'Other', fields: [] },
]

export const category: Schemas['GlobalCategory'] = { id: id(2), name: 'Groceries', profileCode: 'other', version: 1 }

export const auditEntry = (n: number, over: Partial<Schemas['AuditEntry']> = {}): Schemas['AuditEntry'] => ({
  id: id(10 + n),
  occurredAt: '2026-11-28T06:00:00Z',
  actorUserId: id(3),
  actorName: 'Platform Owner',
  actorRoleKind: 'super_admin',
  viaImpersonation: false,
  companyId: null,
  entityType: 'plan',
  action: 'create',
  changes: null,
  labels: {},
  ...over,
})

export const offboarding: Schemas['OffboardingRequest'] = {
  id: id(4),
  companyId: company.id,
  companyName: company.name,
  status: 'exported',
  reason: 'The company is closing.',
  retentionUntil: '2027-03-01',
  requestedAt: '2026-11-28T06:00:00Z',
  exportedAt: '2026-11-28T06:15:00Z',
  deletedAt: null,
}
