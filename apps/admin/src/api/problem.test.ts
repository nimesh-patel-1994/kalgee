import { describe, expect, it, vi } from 'vitest'
import { applyFieldErrors, ProblemError, shouldRetry, toProblem } from './problem'

describe('toProblem (UI-T-003)', () => {
  it('maps a 400 with errors.gstin to a field error', () => {
    const problem = toProblem(
      { type: 'urn:kalgee:problem:validation-failed', title: 'Validation failed', status: 400, code: 'validation-failed', traceId: 't1', errors: { gstin: ['GSTIN is not valid'] } },
      400,
    )
    expect(problem.code).toBe('validation-failed')
    expect(problem.fieldErrors).toEqual({ gstin: ['GSTIN is not valid'] })
    const setError = vi.fn()
    applyFieldErrors({ setError }, problem)
    expect(setError).toHaveBeenCalledWith('gstin', { type: 'server', message: 'GSTIN is not valid' })
  })

  it('maps a 403 to the forbidden problem', () => {
    const problem = toProblem({ type: 'urn:kalgee:problem:forbidden', title: 'Not allowed', status: 403, code: 'forbidden', traceId: 't2' }, 403)
    expect(problem).toMatchObject({ status: 403, code: 'forbidden', title: 'Not allowed', traceId: 't2' })
  })

  it('shows a generic message for a 500 without body', () => {
    const problem = toProblem(undefined, 500)
    expect(problem).toMatchObject({ status: 500, code: 'unknown', title: 'Something went wrong. Please try again.' })
    expect(problem.fieldErrors).toEqual({})
  })

  it('keeps the trace id but hides technical text on a 500 with body', () => {
    const problem = toProblem({ type: 'urn:kalgee:problem:internal-error', title: 'NullReferenceException', detail: 'at X.Y()', status: 500, code: 'internal-error', traceId: 'abc' }, 500)
    expect(problem.title).toBe('Something went wrong. Please try again.')
    expect(problem.detail).toBeUndefined()
    expect(problem.traceId).toBe('abc')
  })

  it('derives the code from type when code is missing and ignores malformed errors', () => {
    const problem = toProblem({ type: 'urn:kalgee:problem:email-taken', title: 'Email taken', errors: { email: 'not-an-array' } }, 409)
    expect(problem.code).toBe('email-taken')
    expect(problem.fieldErrors).toEqual({})
  })
})

describe('shouldRetry (UI-002)', () => {
  const p = (status: number, code: string) => new ProblemError(toProblem({ code, title: 'x' }, status))
  it('retries network errors and the two safe 409 codes, at most twice', () => {
    expect(shouldRetry(0, new TypeError('Failed to fetch'))).toBe(true)
    expect(shouldRetry(0, p(409, 'stock-busy'))).toBe(true)
    expect(shouldRetry(1, p(409, 'refresh-race'))).toBe(true)
    expect(shouldRetry(2, new TypeError('Failed to fetch'))).toBe(false)
  })
  it('does not retry other problems', () => {
    expect(shouldRetry(0, p(409, 'email-taken'))).toBe(false)
    expect(shouldRetry(0, p(500, 'internal-error'))).toBe(false)
    expect(shouldRetry(0, p(403, 'forbidden'))).toBe(false)
  })
})
