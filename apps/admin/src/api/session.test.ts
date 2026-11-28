import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { problem, tokenResponse } from '@/test/handlers'
import { server } from '@/test/server'
import { apiClient, unwrap } from './client'
import { ProblemError } from './problem'
import { endSession, getSession, refreshSession, resetSession, startSession } from './session'

const bearerOf = (request: Request) => request.headers.get('Authorization')

/** Runs a wait of exactly `waitMs` at once (other timers are untouched) and returns the waits seen. */
function skipWait(waitMs: number) {
  const delays: number[] = []
  const realSetTimeout = globalThis.setTimeout
  vi.spyOn(globalThis, 'setTimeout').mockImplementation(((handler: () => void, ms?: number) => {
    if (ms !== waitMs) return realSetTimeout(handler, ms)
    delays.push(ms)
    return realSetTimeout(handler, 0)
  }) as typeof setTimeout)
  return delays
}

const throttled = (retryAfter: string) => problem(429, 'rate-limited', 'Slow down', {}, { 'Retry-After': retryAfter })

/** `/v1/me` answers 200 only for the given access token, else 401 `unauthenticated`; returns the tokens it saw. */
function meAccepts(validToken: string) {
  const seen: (string | null)[] = []
  server.use(
    http.get('*/v1/me', ({ request }) => {
      seen.push(bearerOf(request))
      return bearerOf(request) === `Bearer ${validToken}` ? HttpResponse.json(tokenResponse().user) : problem(401, 'unauthenticated', 'Sign in')
    }),
  )
  return seen
}

describe('session and auth middleware (UI-T-004)', () => {
  beforeEach(() => {
    resetSession()
    localStorage.clear()
    sessionStorage.clear()
  })

  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('UI-T-004: two parallel 401s share one refresh call and each request is retried once', async () => {
    let refreshCalls = 0
    server.use(
      http.post('*/v1/auth/refresh', ({ request }) => {
        refreshCalls++
        expect(request.headers.get('X-Requested-With')).toBe('kalgee-admin')
        return HttpResponse.json(tokenResponse('access-token-2'))
      }),
    )
    const seen = meAccepts('access-token-2')
    startSession(tokenResponse('access-token-1'))

    const [a, b] = await Promise.all([unwrap(apiClient.GET('/v1/me')), unwrap(apiClient.GET('/v1/me'))])

    expect(a.fullName).toBe('Asha Verma')
    expect(b.fullName).toBe('Asha Verma')
    expect(refreshCalls).toBe(1)
    expect(seen.filter((t) => t === 'Bearer access-token-1')).toHaveLength(2)
    expect(seen.filter((t) => t === 'Bearer access-token-2')).toHaveLength(2)
    expect(getSession().status).toBe('authenticated')
  })

  it('UI-T-004: a refused refresh ends the session as expired and the request fails once, without another retry', async () => {
    const seen = meAccepts('never')
    startSession(tokenResponse())

    const error = await unwrap(apiClient.GET('/v1/me')).catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ProblemError)
    expect(seen).toHaveLength(1)
    expect(getSession()).toMatchObject({ status: 'anonymous', reason: 'expired' })
  })

  it('UI-T-004: no token reaches localStorage, sessionStorage or the URL', async () => {
    server.use(http.post('*/v1/auth/refresh', () => HttpResponse.json(tokenResponse('access-token-2'))))
    meAccepts('access-token-2')
    startSession(tokenResponse('access-token-1'))
    await unwrap(apiClient.GET('/v1/me'))

    expect(localStorage.length).toBe(0)
    expect(sessionStorage.length).toBe(0)
    expect(window.location.href).not.toContain('access-token')
  })

  it('retries the refresh once on 409 refresh-race (another tab rotated the cookie)', async () => {
    let calls = 0
    server.use(
      http.post('*/v1/auth/refresh', () => (++calls === 1 ? problem(409, 'refresh-race', 'Retry') : HttpResponse.json(tokenResponse('access-token-2')))),
    )
    const token = await refreshSession()
    expect(calls).toBe(2)
    expect(token?.accessToken).toBe('access-token-2')
    expect(getSession()).toMatchObject({ status: 'authenticated', idleTimeoutMinutes: 30 })
  })

  it('ends the session on 401 session-expired without calling refresh', async () => {
    let refreshCalls = 0
    server.use(
      http.post('*/v1/auth/refresh', () => {
        refreshCalls++
        return HttpResponse.json(tokenResponse())
      }),
      http.get('*/v1/me', () => problem(401, 'session-expired', 'Session expired')),
    )
    startSession(tokenResponse())
    await unwrap(apiClient.GET('/v1/me')).catch(() => undefined)
    expect(refreshCalls).toBe(0)
    expect(getSession()).toMatchObject({ status: 'anonymous', reason: 'expired' })
  })

  it('keeps the session when the refresh fails on the network', async () => {
    server.use(http.post('*/v1/auth/refresh', () => HttpResponse.error()))
    meAccepts('never')
    startSession(tokenResponse())
    const error = await unwrap(apiClient.GET('/v1/me')).catch((e: unknown) => e)
    expect((error as ProblemError).problem.status).toBe(401)
    expect(getSession().status).toBe('authenticated')
  })

  it.each([500, 502, 503])('UI-T-004: a %i on refresh keeps the session; the request fails with its 401 and is not retried', async (status) => {
    let calls = 0
    server.use(
      http.post('*/v1/auth/refresh', () => {
        calls++
        return problem(status, 'internal-error', 'Server error')
      }),
    )
    const seen = meAccepts('never')
    startSession(tokenResponse())

    const error = await unwrap(apiClient.GET('/v1/me')).catch((e: unknown) => e)

    expect((error as ProblemError).problem.status).toBe(401)
    expect(calls).toBe(1)
    expect(seen).toHaveLength(1)
    expect(getSession().status).toBe('authenticated')
    // The next refresh is a new call, and succeeds once the server is back.
    server.use(http.post('*/v1/auth/refresh', () => HttpResponse.json(tokenResponse('access-token-2'))))
    await expect(refreshSession()).resolves.toMatchObject({ accessToken: 'access-token-2' })
  })

  it('UI-T-004: a body-less 503 on refresh rejects instead of reporting a refused refresh', async () => {
    server.use(http.post('*/v1/auth/refresh', () => new HttpResponse(null, { status: 503 })))
    startSession(tokenResponse())

    await expect(refreshSession()).rejects.toBeInstanceOf(ProblemError)
    expect(getSession().status).toBe('authenticated')
  })

  it('UI-T-004: a 429 on refresh waits for Retry-After, retries once and keeps the user signed in', async () => {
    const delays = skipWait(2000)
    let calls = 0
    server.use(http.post('*/v1/auth/refresh', () => (++calls === 1 ? throttled('2') : HttpResponse.json(tokenResponse('access-token-2')))))
    meAccepts('access-token-2')
    startSession(tokenResponse('access-token-1'))

    await expect(unwrap(apiClient.GET('/v1/me'))).resolves.toMatchObject({ fullName: 'Asha Verma' })
    expect(calls).toBe(2)
    expect(delays).toEqual([2000])
    expect(getSession().status).toBe('authenticated')
  })

  it('UI-T-004: a lasting 429 is retried only once after a capped wait; the request fails and the session stays', async () => {
    const delays = skipWait(5000)
    let calls = 0
    server.use(
      http.post('*/v1/auth/refresh', () => {
        calls++
        return throttled('3600')
      }),
    )
    const seen = meAccepts('never')
    startSession(tokenResponse())

    const error = await unwrap(apiClient.GET('/v1/me')).catch((e: unknown) => e)

    expect((error as ProblemError).problem.status).toBe(401)
    expect(calls).toBe(2)
    expect(delays).toEqual([5000])
    expect(seen).toHaveLength(1)
    expect(getSession().status).toBe('authenticated')
  })

  it('does not retry a throttled refresh or change the end reason when the user signs out during the wait', async () => {
    skipWait(1000)
    let calls = 0
    server.use(
      http.post('*/v1/auth/refresh', () => {
        calls++
        endSession('signed-out')
        return throttled('1')
      }),
    )
    startSession(tokenResponse())

    await expect(refreshSession()).rejects.toBeInstanceOf(ProblemError)
    expect(calls).toBe(1)
    expect(getSession()).toMatchObject({ status: 'anonymous', reason: 'signed-out' })
  })

  it('UI-T-004: a 401 from refresh signs the user out, without a retry', async () => {
    let calls = 0
    server.use(
      http.post('*/v1/auth/refresh', () => {
        calls++
        return problem(401, 'refresh-token-invalid', 'Sign in again')
      }),
    )
    meAccepts('never')
    startSession(tokenResponse())

    await unwrap(apiClient.GET('/v1/me')).catch(() => undefined)

    expect(calls).toBe(1)
    expect(getSession()).toMatchObject({ status: 'anonymous', reason: 'expired' })
  })

  it('sends no bearer token to the anonymous auth operations and none after the session ended', async () => {
    const seen: (string | null)[] = []
    server.use(
      http.post('*/v1/auth/forgot', ({ request }) => {
        seen.push(bearerOf(request))
        return new HttpResponse(null, { status: 202 })
      }),
      http.get('*/v1/me', ({ request }) => {
        seen.push(bearerOf(request))
        return problem(401, 'unauthenticated', 'Sign in')
      }),
    )
    startSession(tokenResponse())
    await apiClient.POST('/v1/auth/forgot', { body: { identifier: 'asha@example.test' } })
    endSession('signed-out')
    await apiClient.GET('/v1/me')
    expect(seen).toEqual([null, null])
  })

  it('carries Retry-After of a 429 on the problem', async () => {
    server.use(http.post('*/v1/auth/forgot', () => problem(429, 'rate-limited', 'Slow down', {}, { 'Retry-After': '120' })))
    const error = await unwrap(apiClient.POST('/v1/auth/forgot', { body: { identifier: 'asha@example.test' } })).catch((e: unknown) => e)
    expect((error as ProblemError).problem).toMatchObject({ status: 429, code: 'rate-limited', retryAfterSeconds: 120 })
  })
})
