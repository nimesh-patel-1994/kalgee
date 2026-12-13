// MSW handlers with the response shapes of docs/api-contract.yaml (add a handler per operation as features need it).
import { http, HttpResponse } from 'msw'
import type { components } from '@/api/schema'
import { adminPermissions } from './access-fixtures'

type Schemas = components['schemas']

export const problem = (status: number, code: string, title: string, extra: Record<string, unknown> = {}, headers: Record<string, string> = {}) =>
  HttpResponse.json(
    { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-test-1', ...extra },
    { status, headers: { 'Content-Type': 'application/problem+json', ...headers } },
  )

// Dummy data (UI-003..UI-008), typed by the contract so a contract change breaks the fixtures.
export const me: Schemas['Me'] = {
  id: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0001',
  fullName: 'Asha Verma',
  email: 'asha@example.test',
  mobile: '+919800000000',
  photoFileId: null,
  roleKind: 'company_admin',
  company: { id: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0101', name: 'Sunrise Foods', status: 'active', logoFileId: null },
  impersonation: null,
  version: 1,
}

export const tokenResponse = (accessToken = 'access-token-1'): Schemas['TokenResponse'] => ({
  accessToken,
  accessTokenExpiresAt: '2026-11-16T09:10:00Z',
  sessionId: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0201',
  idleTimeoutMinutes: 30,
  user: me,
})

export const sessions: Schemas['Session'][] = [
  { id: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0201', deviceName: 'Chrome on Windows', platform: 'web', appVersion: null, createdAt: '2026-11-16T08:00:00Z', lastActivityAt: '2026-11-16T09:00:00Z', hasPushToken: false, current: true },
  { id: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0202', deviceName: 'Pixel 8', platform: 'android', appVersion: '1.0.0', createdAt: '2026-11-14T06:30:00Z', lastActivityAt: '2026-11-15T18:45:00Z', hasPushToken: true, current: false },
  { id: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0203', deviceName: 'Safari on macOS', platform: 'web', appVersion: null, createdAt: '2026-11-10T04:15:00Z', lastActivityAt: '2026-11-15T11:20:00Z', hasPushToken: false, current: false },
]

export const sessionPage = (items: Schemas['Session'][]): Schemas['PageSession'] => ({
  page: 1,
  pageSize: 100,
  totalCount: items.length,
  hasNextPage: false,
  items,
})

export const handlers = [
  http.get('*/health', () => HttpResponse.json({ status: 'healthy', checks: { database: 'healthy' }, serverTime: '2026-11-15T09:00:00Z' })),
  http.get('*/v1/me', () => HttpResponse.json(me)),
  http.get('*/v1/me/permissions', () => HttpResponse.json(adminPermissions)),
  http.get('*/v1/notifications/unread-count', () => HttpResponse.json({ unread: 0 })),
  http.get('*/v1/me/notification-preferences', () => HttpResponse.json({ preferences: [] })),
  http.get('*/v1/announcements/active', () => HttpResponse.json({ page: 1, pageSize: 100, totalCount: 0, hasNextPage: false, items: [] })),
  http.get('*/v1/platform/offboarding-requests', () => HttpResponse.json({ page: 1, pageSize: 100, totalCount: 0, hasNextPage: false, items: [] })),
  // UI-048: nothing waits for approval unless a test says otherwise (the menu shows the pending count).
  http.get('*/v1/purchase-orders', () => HttpResponse.json({ page: 1, pageSize: 1, totalCount: 0, hasNextPage: false, items: [] })),
  http.get('*/v1/approvals', () => HttpResponse.json({ page: 1, pageSize: 1, totalCount: 0, hasNextPage: false, pendingCount: 0, items: [] })),
  // UI-035: no plan unless a test says otherwise.
  http.get('*/v1/company/subscription', () => HttpResponse.json({ subscription: null, renewalDate: null, usage: { staff: { used: 1 }, products: { used: 0 }, ordersThisMonth: { used: 0 }, storageBytes: 0 } })),
  // No refresh cookie unless a test says otherwise.
  http.post('*/v1/auth/refresh', () => problem(401, 'refresh-token-invalid', 'Sign in again')),
  http.post('*/v1/auth/logout', () => new HttpResponse(null, { status: 204 })),
]
