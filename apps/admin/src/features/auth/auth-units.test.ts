import { describe, expect, it } from 'vitest'
import { ProblemError, type AppProblem } from '@/api/problem'
import { formatDateTime } from '@/shared/lib/format'
import { deviceName } from './device'
import { fallbackMessage, loginMessage, problemOf, tooManyMessage } from './messages'
import { loginSchema, resetPasswordSchema } from './schemas'

const problem = (over: Partial<AppProblem>): AppProblem => ({ status: 400, code: 'x', title: 'Title', fieldErrors: {}, ...over })

describe('deviceName (UI-004)', () => {
  it.each([
    ['Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36', 'Chrome on Windows'],
    ['Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/130.0 Safari/537.36 Edg/130.0', 'Edge on Windows'],
    ['Mozilla/5.0 (Macintosh; Intel Mac OS X 14_5) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Safari/605.1.15', 'Safari on macOS'],
    ['Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 Chrome/130.0 Mobile Safari/537.36', 'Chrome on Android'],
    ['Mozilla/5.0 (X11; Linux x86_64; rv:131.0) Gecko/20100101 Firefox/131.0', 'Firefox on Linux'],
    ['something else', 'Browser'],
  ])('%s -> %s', (userAgent, expected) => {
    expect(deviceName(userAgent)).toBe(expected)
  })
})

describe('auth schemas (UI-004, UI-005)', () => {
  it.each(['asha@example.test', '9800000000', '+919800000000', '  9800000000  '])('accepts identifier "%s"', (identifier) => {
    expect(loginSchema.safeParse({ identifier, password: 'x' }).success).toBe(true)
  })

  it.each(['', '98000', '98000000001', '+929800000000', 'asha@', 'asha'])('rejects identifier "%s"', (identifier) => {
    expect(loginSchema.safeParse({ identifier, password: 'x' }).success).toBe(false)
  })

  it('new password: 8 to 128 characters, no composition rules, must match', () => {
    const parse = (newPassword: string, confirmPassword = newPassword) => resetPasswordSchema.safeParse({ newPassword, confirmPassword }).success // secret-scan:ignore (dummy test value or field name, not a secret)
    expect(parse('a'.repeat(7))).toBe(false)
    expect(parse('a'.repeat(8))).toBe(true)
    expect(parse('a'.repeat(128))).toBe(true)
    expect(parse('a'.repeat(129))).toBe(false)
    expect(parse('aaaaaaaa', 'aaaaaaab')).toBe(false)
  })
})

describe('auth messages', () => {
  it('rounds Retry-After up to whole minutes and copes without the header', () => {
    expect(tooManyMessage(problem({ status: 429, code: 'login-locked', retryAfterSeconds: 61 }))).toBe('Too many attempts. Try again in 2 minutes.')
    expect(tooManyMessage(problem({ status: 429, code: 'rate-limited' }))).toBe('Too many requests. Try again later.')
  })

  it('never says which part of the credentials was wrong', () => {
    expect(loginMessage(problem({ status: 401, code: 'invalid-credentials', title: 'Unknown user' }))).toBe('The email/mobile number or password is wrong.')
  })

  it('turns a network failure into a readable problem', () => {
    expect(problemOf(new TypeError('Failed to fetch')).title).toMatch(/could not reach the server/)
    expect(problemOf(new ProblemError(problem({ code: 'abc' }))).code).toBe('abc')
    expect(fallbackMessage(problem({ status: 409, title: 'Already done.' }))).toBe('Already done.')
  })
})

describe('formatDateTime', () => {
  it('formats a server time for en-IN', () => {
    expect(formatDateTime('2026-11-16T12:00:00Z')).toMatch(/16 Nov 2026/)
  })
})
