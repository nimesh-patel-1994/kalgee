// UI-004..UI-007: user-facing text for the auth problems (codes from docs/api-contract.yaml).
import { ProblemError, type AppProblem } from '@/api/problem'

/** The problem of a failed query or mutation; a network failure becomes a problem with its own text. */
export function problemOf(error: unknown): AppProblem {
  if (error instanceof ProblemError) return error.problem
  return { status: 0, code: 'network', title: 'We could not reach the server. Check your connection and try again.', fieldErrors: {} }
}

function waitText(problem: AppProblem) {
  if (!problem.retryAfterSeconds) return 'Try again later.'
  const seconds = problem.retryAfterSeconds
  // A fair-use limit lasts seconds: do not round that up to a minute.
  if (seconds < 60) return `Try again in ${seconds} ${seconds === 1 ? 'second' : 'seconds'}.`
  const minutes = Math.ceil(problem.retryAfterSeconds / 60)
  return `Try again in ${minutes} ${minutes === 1 ? 'minute' : 'minutes'}.`
}

/** 429: `login-locked` (5 failures, TS-002) or `rate-limited`, with the wait from `Retry-After`. */
export const tooManyMessage = (problem: AppProblem) =>
  `${problem.code === 'login-locked' ? 'Too many attempts.' : 'Too many requests.'} ${waitText(problem)}`

/** Added to a load failure that has its own text: the wait of a 429, otherwise nothing. */
export function rateLimitNote(error: unknown) {
  const problem = error ? problemOf(error) : undefined
  return problem?.status === 429 ? ` ${tooManyMessage(problem)}` : ''
}

/** Text for a problem no screen has a specific message for; a 5xx keeps the trace id for support. */
export function fallbackMessage(problem: AppProblem) {
  if (problem.status === 429) return tooManyMessage(problem)
  if (problem.status === 400) return 'Check the highlighted fields and try again.'
  return problem.status >= 500 && problem.traceId ? `${problem.title} (Reference: ${problem.traceId})` : problem.title
}

export function loginMessage(problem: AppProblem) {
  if (problem.status === 401) return 'The email/mobile number or password is wrong.'
  if (problem.code === 'account-inactive') return 'Your account is not active. Contact your administrator.'
  if (problem.code === 'company-suspended') return "Your company's access is suspended."
  return fallbackMessage(problem)
}
