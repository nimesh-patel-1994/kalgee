// UI-002 / UI-T-003: RFC 7807 problem details from the API (contract schema `Problem`) as one UI shape.
import type { FieldValues, Path, UseFormReturn } from 'react-hook-form'
import type { components } from './schema'

type ProblemBody = components['schemas']['Problem']

export interface AppProblem {
  status: number
  /** Machine code, e.g. `gstin-taken`; `unknown` when the server sent no usable body. */
  code: string
  title: string
  detail?: string
  traceId?: string
  /** Seconds from the `Retry-After` header of a 429 (set by `unwrap`). */
  retryAfterSeconds?: number
  /** Field path -> messages (validation only). */
  fieldErrors: Record<string, string[]>
  /** The pairs of a 422 `permission-not-grantable` (contract extension `refused`). */
  refused?: { module: string; action: string }[]
  /** The details of a refused import file (422 `template-mismatch`, `import-too-many-rows`). */
  importFile?: { missingColumns: string[]; unknownColumns: string[]; maxRows?: number }
  /** The numbers of a 422 `plan-limit-reached` (TS-009). */
  planLimit?: { limit: string; used: number; max: number; upgradeHint: string }
  /** The numbers of a 422 `insufficient-stock` (TS-017): nothing was posted. */
  shortage?: { itemName: string; available: number; requested: number; unitCode: string }
  /** The line of a 422 `receipt-exceeds-open-quantity` (TS-026): nothing was received. */
  overReceipt?: { purchaseOrderLineId: string; open: number; requested: number }
  /** The request line a sales refusal is about (TS-030), with the MRP of a `price-above-mrp`. */
  lineIndex?: number
  mrp?: number
}

const GENERIC_TITLE = 'Something went wrong. Please try again.'

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function str(value: unknown): string | undefined {
  return typeof value === 'string' && value !== '' ? value : undefined
}

function isRefused(value: unknown): value is { module: string; action: string } {
  return isRecord(value) && typeof value.module === 'string' && typeof value.action === 'string'
}

function toPlanLimit({ limit, used, max, upgradeHint }: Record<string, unknown>): AppProblem['planLimit'] {
  if (typeof limit !== 'string' || typeof used !== 'number' || typeof max !== 'number') return undefined
  return { limit, used, max, upgradeHint: str(upgradeHint) ?? '' }
}

function toShortage({ itemName, available, requested, unitCode }: Record<string, unknown>): AppProblem['shortage'] {
  if (typeof available !== 'number' || typeof requested !== 'number') return undefined
  return { itemName: str(itemName) ?? '', available, requested, unitCode: str(unitCode) ?? '' }
}

function toImportFile({ missingColumns, unknownColumns, maxRows }: Record<string, unknown>): AppProblem['importFile'] {
  const names = (value: unknown) => (Array.isArray(value) ? value.filter((name): name is string => typeof name === 'string') : [])
  return { missingColumns: names(missingColumns), unknownColumns: names(unknownColumns), ...(typeof maxRows === 'number' && { maxRows }) }
}

function toOverReceipt({ purchaseOrderLineId, open, requested }: Record<string, unknown>): AppProblem['overReceipt'] {
  if (typeof purchaseOrderLineId !== 'string' || typeof open !== 'number' || typeof requested !== 'number') return undefined
  return { purchaseOrderLineId, open, requested }
}

/** Maps a problem+json body (or anything else, or nothing) and the HTTP status to an `AppProblem`. Never throws. */
export function toProblem(body: unknown, status: number): AppProblem {
  if (!isRecord(body)) {
    return { status, code: 'unknown', title: GENERIC_TITLE, fieldErrors: {} }
  }
  const b = body as Partial<ProblemBody> & Record<string, unknown>
  const type = str(b.type)
  const code = str(b.code) ?? type?.split(':').pop() ?? 'unknown'
  const fieldErrors: Record<string, string[]> = {}
  if (isRecord(b.errors)) {
    for (const [path, messages] of Object.entries(b.errors)) {
      if (Array.isArray(messages)) fieldErrors[path] = messages.filter((m): m is string => typeof m === 'string')
    }
  }
  const planLimit = code === 'plan-limit-reached' ? toPlanLimit(b) : undefined
  const shortage = code === 'insufficient-stock' ? toShortage(b) : undefined
  const overReceipt = code === 'receipt-exceeds-open-quantity' ? toOverReceipt(b) : undefined
  return {
    status: typeof b.status === 'number' ? b.status : status,
    code,
    // A 5xx title/detail may be technical: show the generic text and keep the trace id for support.
    title: status >= 500 ? GENERIC_TITLE : (str(b.title) ?? GENERIC_TITLE),
    detail: status >= 500 ? undefined : str(b.detail),
    traceId: str(b.traceId),
    fieldErrors,
    ...(planLimit && { planLimit }),
    ...(shortage && { shortage }),
    ...(overReceipt && { overReceipt }),
    ...(typeof b.lineIndex === 'number' && { lineIndex: b.lineIndex }),
    ...(typeof b.mrp === 'number' && { mrp: b.mrp }),
    ...((code === 'template-mismatch' || code === 'import-too-many-rows') && { importFile: toImportFile(b) }),
    ...(Array.isArray(b.refused) && { refused: b.refused.filter(isRefused) }),
  }
}

/** Thrown by `unwrap` so TanStack Query hooks see a typed error. */
export class ProblemError extends Error {
  readonly problem: AppProblem
  constructor(problem: AppProblem) {
    super(problem.title)
    this.name = 'ProblemError'
    this.problem = problem
  }
}

/** Sets each server field error (`errors.gstin` -> field `gstin`) on the React Hook Form form. */
export function applyFieldErrors<T extends FieldValues>(
  form: Pick<UseFormReturn<T>, 'setError'>,
  problem: AppProblem,
): void {
  for (const [path, messages] of Object.entries(problem.fieldErrors)) {
    if (messages.length === 0) continue
    form.setError(path as Path<T>, { type: 'server', message: messages.join(' ') })
  }
}

/** Retry only network failures and the two 409 codes that are safe to repeat (UI-002). */
export function shouldRetry(failureCount: number, error: unknown): boolean {
  if (failureCount >= 2) return false
  if (error instanceof TypeError) return true // fetch network failure
  return error instanceof ProblemError && error.problem.status === 409 && ['stock-busy', 'refresh-race'].includes(error.problem.code)
}
