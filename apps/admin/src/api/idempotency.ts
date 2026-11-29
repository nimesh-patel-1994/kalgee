// UI-002: one Idempotency-Key per form submission, kept across retries of the same submit.
import { useCallback, useRef } from 'react'

export function newIdempotencyKey(): string {
  return crypto.randomUUID()
}

/** `key()` stays the same until `renew()` (call it after the submit succeeded or the form was edited). */
export function useIdempotencyKey() {
  const ref = useRef<string | null>(null)
  const key = useCallback(() => (ref.current ??= newIdempotencyKey()), [])
  const renew = useCallback(() => {
    ref.current = null
  }, [])
  const signature = useRef<string | null>(null)
  /** The key of this submission: a changed body is a new submission (the server refuses a reused key with another body). */
  const keyFor = useCallback(
    (body: unknown) => {
      const next = JSON.stringify(body)
      if (next !== signature.current) renew()
      signature.current = next
      return key()
    },
    [key, renew],
  )
  return { key, keyFor, renew }
}
