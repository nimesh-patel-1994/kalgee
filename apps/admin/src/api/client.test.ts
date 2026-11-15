import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { server } from '@/test/server'
import { problem } from '@/test/handlers'
import { apiClient, unwrap } from './client'
import { newIdempotencyKey } from './idempotency'
import { ProblemError } from './problem'

describe('API client (UI-002)', () => {
  it('returns data for a 200 (getHealth, contract shape)', async () => {
    const data = await unwrap(apiClient.GET('/health'))
    expect(data.status).toBe('healthy')
  })

  it('throws a ProblemError with the code and trace id for a problem response', async () => {
    server.use(http.get('*/health', () => problem(500, 'internal-error', 'Internal error')))
    const error = await unwrap(apiClient.GET('/health')).catch((e: unknown) => e)
    expect(error).toBeInstanceOf(ProblemError)
    expect((error as ProblemError).problem).toMatchObject({ status: 500, code: 'internal-error', traceId: 'trace-test-1' })
  })

  it('throws a generic ProblemError for a body-less 500', async () => {
    server.use(http.get('*/health', () => new HttpResponse(null, { status: 500 })))
    const error = await unwrap(apiClient.GET('/health')).catch((e: unknown) => e)
    expect((error as ProblemError).problem.title).toBe('Something went wrong. Please try again.')
  })

  it('generates distinct idempotency keys', () => {
    expect(newIdempotencyKey()).not.toBe(newIdempotencyKey())
  })
})
