// UI-002: the only place that talks HTTP. Types come from `schema.ts` (generated: `npm run gen:api`, never edit).
import createClient from 'openapi-fetch'
import type { paths } from './schema'
import { ProblemError, toProblem } from './problem'

// VITE_API_URL is public (no secrets). Unset = same origin; the dev server proxies /v1 and /health (vite.config.ts).
export const apiClient = createClient<paths>({
  baseUrl: import.meta.env.VITE_API_URL ?? window.location.origin,
  fetch: (request) => globalThis.fetch(request), // late-bound so test servers (MSW) can intercept
  credentials: 'include', // refresh token travels as an httpOnly cookie (SEC-UI-001)
})

interface Result<T> {
  data?: T
  error?: unknown
  response: Response
}

/** Returns `data` or throws a `ProblemError` built from the problem+json body. */
export async function unwrap<T>(request: Promise<Result<T>>): Promise<T> {
  const { data, error, response } = await request
  if (!response.ok) throw new ProblemError(toProblem(error, response.status))
  return data as T
}
