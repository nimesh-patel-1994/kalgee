// User-facing text for the problems of the access, staff and profile requests.
import type { AppProblem } from '@/api/problem'
import { fallbackMessage } from '@/features/auth/messages'

const CHANGED_MESSAGE = 'This record changed since you opened it. We loaded the latest version: check your changes and save again.'
const OFFBOARDING_MESSAGE =
  'This company is being offboarded, so this action is not allowed. Cancel the request on the Offboarding screen first.'

/** The server's explanation for a refused action (403, 409, 422); the shared text otherwise. */
export function writeMessage(problem: AppProblem) {
  if (problem.planLimit) {
    const { limit, used, max, upgradeHint } = problem.planLimit
    return `Plan limit reached (${limit}): ${used} in use, the plan allows ${max}. ${upgradeHint}`.trim()
  }
  if (problem.code === 'conflict-version') return CHANGED_MESSAGE
  // 422: an action on a company that is being offboarded. (409 with this code refuses a second request and explains itself.)
  if (problem.code === 'offboarding-open' && problem.status === 422) return OFFBOARDING_MESSAGE
  if ([403, 409, 422].includes(problem.status)) return problem.detail ?? problem.title
  return fallbackMessage(problem)
}
