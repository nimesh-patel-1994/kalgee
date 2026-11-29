// UI-002: one Idempotency-Key per submission of a create form.
import { useIdempotencyKey } from '@/api/idempotency'
import type { AppProblem } from '@/api/problem'
import { problemOf } from '@/features/auth/messages'

type Mutate<Body, Result> = (
  variables: { body: Body; idempotencyKey: string },
  options: { onSuccess: (result: Result) => void; onError: (error: unknown) => void },
) => void

export function useCreateSubmit<Body, Result = unknown>(mutate: Mutate<Body, Result>) {
  const submission = useIdempotencyKey()
  return (body: Body, onSuccess: (result: Result) => void, onError: (failure: AppProblem) => void) =>
    mutate(
      { body, idempotencyKey: submission.keyFor(body) },
      {
        onSuccess,
        onError: (error) => {
          const failure = problemOf(error)
          // A refused request is finished. The key stays for the retry after a network or server failure, while the first
          // request is still being processed, and when the request was throttled (429).
          const unfinished = failure.status === 429 || failure.code === 'idempotency-in-progress'
          if (failure.status >= 400 && failure.status < 500 && !unfinished) submission.renew()
          onError(failure)
        },
      },
    )
}
