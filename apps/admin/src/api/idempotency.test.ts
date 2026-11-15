import { renderHook } from '@testing-library/react'
import { expect, it } from 'vitest'
import { useIdempotencyKey } from './idempotency'

it('keeps one key across retries of a submit until renewed (UI-002)', () => {
  const { result } = renderHook(() => useIdempotencyKey())
  const first = result.current.key()
  expect(result.current.key()).toBe(first)
  result.current.renew()
  expect(result.current.key()).not.toBe(first)
})
