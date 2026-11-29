// User-facing text for the problems of the access, staff and profile requests.
import type { AppProblem } from '@/api/problem'
import { fallbackMessage } from '@/features/auth/messages'

const CHANGED_MESSAGE = 'This record changed since you opened it. We loaded the latest version: check your changes and save again.'

/** The server's explanation for a refused action (403, 409, 422); the shared text otherwise. */
export function writeMessage(problem: AppProblem) {
  if (problem.planLimit) {
    const { limit, used, max, upgradeHint } = problem.planLimit
    return `Plan limit reached (${limit}): ${used} in use, the plan allows ${max}. ${upgradeHint}`.trim()
  }
  if (problem.code === 'conflict-version') return CHANGED_MESSAGE
  if ([403, 409, 422].includes(problem.status)) return problem.detail ?? problem.title
  return fallbackMessage(problem)
}
