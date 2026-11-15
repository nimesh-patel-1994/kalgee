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
  return { key, renew }
}
