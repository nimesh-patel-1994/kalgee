// MSW handlers with the response shapes of docs/api-contract.yaml (add a handler per operation as features need it).
import { http, HttpResponse } from 'msw'

export const problem = (status: number, code: string, title: string, extra: Record<string, unknown> = {}) =>
  HttpResponse.json(
    { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-test-1', ...extra },
    { status, headers: { 'Content-Type': 'application/problem+json' } },
  )

export const handlers = [
  http.get('*/health', () => HttpResponse.json({ status: 'healthy', checks: { database: 'healthy' }, serverTime: '2026-11-15T09:00:00Z' })),
]
