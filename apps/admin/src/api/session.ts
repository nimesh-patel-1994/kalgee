// UI-003 / TS-002 / SEC-UI-001: the web session. The access token lives in this module's memory only (never in
// web storage or URLs); the refresh token is an HttpOnly cookie the browser sends to /v1/auth/refresh.
import type { Middleware } from 'openapi-fetch'
import { apiClient } from './client'
import { ProblemError, toProblem } from './problem'
import type { components } from './schema'

export type TokenResponse = components['schemas']['TokenResponse']
export type ImpersonationToken = components['schemas']['ImpersonationToken']
/** UI-018: the company the Super Admin is acting as. The token itself stays private to this module. */
export interface Impersonation {
  companyId: string
  companyName: string
  expiresAt: string
  /** Known from the page that started it; `/v1/me` does not carry it. */
  companyDeleted: boolean
}
/** Why the session ended: `expired` = idle timeout or refresh refused, `signed-out` = the user chose to. */
export type SessionEndReason = 'expired' | 'signed-out'

export interface SessionState {
  /** `loading` until the silent refresh at app start has answered. */
  status: 'loading' | 'authenticated' | 'anonymous'
  sessionId?: string
  idleTimeoutMinutes: number
  reason?: SessionEndReason
  /** Set while acting as a company; the own session continues underneath. */
  impersonation?: Impersonation
}

const DEFAULT_IDLE_MINUTES = 30 // TS-002 / OQ-T1 default; the token response overrides it
const START: SessionState = { status: 'loading', idleTimeoutMinutes: DEFAULT_IDLE_MINUTES }

let accessToken: string | null = null
// SEC-UI-006: memory only, separate from the own token, no refresh.
let impersonationToken: string | null = null
let state: SessionState = START
const listeners = new Set<() => void>()

function setState(next: SessionState) {
  state = next
  listeners.forEach((listener) => listener())
}

export const getSession = () => state

export function subscribeSession(listener: () => void) {
  listeners.add(listener)
  return () => {
    listeners.delete(listener)
  }
}

export function startSession(token: TokenResponse) {
  accessToken = token.accessToken
  setState({
    status: 'authenticated',
    sessionId: token.sessionId,
    idleTimeoutMinutes: token.idleTimeoutMinutes || DEFAULT_IDLE_MINUTES,
    impersonation: state.impersonation, // a refresh of the own session leaves 'login as' running
  })
}

export function startImpersonationSession({ accessToken: token, companyId, companyName, expiresAt }: ImpersonationToken, companyDeleted = false) {
  if (state.status !== 'authenticated') return
  impersonationToken = token
  setState({ ...state, impersonation: { companyId, companyName, expiresAt, companyDeleted } })
}

/** Back to the own session (End, expiry or a refused company token). */
export function endImpersonationSession() {
  if (!state.impersonation) return
  impersonationToken = null
  setState({ ...state, impersonation: undefined })
}

export function endSession(reason?: SessionEndReason) {
  accessToken = null
  impersonationToken = null
  setState({ status: 'anonymous', idleTimeoutMinutes: DEFAULT_IDLE_MINUTES, reason })
}

/** Back to the state before the silent refresh (used by tests). */
export function resetSession() {
  accessToken = null
  impersonationToken = null
  refreshing = null
  setState(START)
}

let refreshing: Promise<TokenResponse | null> | null = null

const MAX_THROTTLE_WAIT_SECONDS = 5

/** `Retry-After` in milliseconds, capped so that waiting requests are not held for long; 1 s when absent. */
function throttleWaitMs(response: Response) {
  const seconds = Number.parseInt(response.headers.get('Retry-After') ?? '', 10)
  return Math.min(seconds >= 0 ? seconds : 1, MAX_THROTTLE_WAIT_SECONDS) * 1000
}

// Each kind of temporary answer is retried at most once.
async function requestRefresh(retryRace = true, retryThrottled = true): Promise<TokenResponse | null> {
  const { data, error, response } = await apiClient.POST('/v1/auth/refresh', {
    params: { header: { 'X-Requested-With': 'kalgee-admin' } },
  })
  if (response.ok && data) {
    startSession(data)
    return data
  }
  const problem = toProblem(error, response.status)
  // 429 (rate limit) says nothing about the session: wait, retry, and if still throttled reject like a network failure.
  if (response.status === 429) {
    if (retryThrottled) {
      await new Promise((resolve) => setTimeout(resolve, throttleWaitMs(response)))
      // The user may have signed out during the wait: then there is nothing left to refresh.
      if (state.status !== 'anonymous') return requestRefresh(retryRace, false)
    }
    throw new ProblemError(problem)
  }
  // A server error says nothing about the session either: reject, so the session stays.
  if (response.status >= 500) throw new ProblemError(problem)
  // A second tab may have rotated the cookie a moment ago: 409 `refresh-race` is retried with the new cookie.
  if (retryRace && response.status === 409 && problem.code === 'refresh-race') return requestRefresh(false, retryThrottled)
  return null
}

/**
 * One shared (single-flight) refresh. Resolves to the new token, or `null` when the server refused it;
 * rejects when the network failed, the server errored (5xx) or still throttles (429): the session is then left as it is.
 */
export function refreshSession(): Promise<TokenResponse | null> {
  refreshing ??= requestRefresh().finally(() => {
    refreshing = null
  })
  return refreshing
}

// Anonymous operations: no bearer token, and a 401 from them is an answer, not an expired access token.
const ANONYMOUS_PATHS = new Set(['/v1/auth/login', '/v1/auth/refresh', '/v1/auth/forgot', '/v1/auth/reset'])
// Signing out always ends the own session, also while acting as a company.
const OWN_SESSION_PATHS = new Set(['/v1/auth/logout'])
const bearer = (token: string) => `Bearer ${token}`
const companyRequests = new WeakMap<Request, string>()
const retryCopies = new WeakMap<Request, Request>()

const authMiddleware: Middleware = {
  onRequest({ request, schemaPath }) {
    if (!accessToken || ANONYMOUS_PATHS.has(schemaPath)) return
    if (impersonationToken && !OWN_SESSION_PATHS.has(schemaPath)) {
      request.headers.set('Authorization', bearer(impersonationToken))
      companyRequests.set(request, impersonationToken)
      return
    }
    request.headers.set('Authorization', bearer(accessToken))
    retryCopies.set(request, request.clone()) // the body can be read only once; the copy is for the single retry
  },
  async onResponse({ request, response }) {
    const companyToken = companyRequests.get(request)
    if (companyToken) {
      // Never retried with the own token: the request was meant for the company, so a 401 only ends 'login as'.
      if (response.status === 401 && companyToken === impersonationToken) endImpersonationSession()
      return
    }
    const copy = retryCopies.get(request)
    if (response.status !== 401 || !copy) return
    const body: unknown = await response.clone().json().catch(() => null)
    const code = toProblem(body, 401).code
    if (code === 'session-expired') {
      endSession('expired')
      return
    }
    // `unauthenticated` = access token expired; a body-less 401 is treated the same way.
    if (code !== 'unauthenticated' && code !== 'unknown') return
    // Another request may already have refreshed while this one was in flight: then only retry.
    if (!accessToken || request.headers.get('Authorization') === bearer(accessToken)) {
      let token: TokenResponse | null
      try {
        token = await refreshSession()
      } catch {
        return // network failure, 5xx or 429: the caller sees the 401, the session stays
      }
      if (!token) {
        endSession('expired')
        return
      }
    }
    if (!accessToken) return
    copy.headers.set('Authorization', bearer(accessToken))
    return globalThis.fetch(copy)
  },
}

apiClient.use(authMiddleware)
