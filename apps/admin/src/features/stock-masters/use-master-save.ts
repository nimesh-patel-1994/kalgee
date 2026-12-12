// One save of a stock master: a create carries one key per submission, a change the version that was read.
import { useState } from 'react'
import { useIdempotencyKey } from '@/api/idempotency'
import { problemOf } from '@/features/auth/messages'

export function useMasterSave<Write, Stored extends { id: string; version: number }>({
  record,
  create,
  update,
}: {
  record: Stored | undefined
  create: { mutateAsync: (variables: { body: Write; idempotencyKey: string }) => Promise<unknown>; isPending: boolean }
  update: { mutateAsync: (variables: { id: string; body: Write & { version: number } }) => Promise<unknown>; isPending: boolean }
}) {
  /** The record as last read: it moves on after a version conflict. */
  const [stored, setStored] = useState(record)
  const submission = useIdempotencyKey()

  /** Undefined when saved; otherwise why not. */
  async function save(body: Write) {
    try {
      if (stored) await update.mutateAsync({ id: stored.id, body: { ...body, version: stored.version } })
      else await create.mutateAsync({ body, idempotencyKey: submission.keyFor(body) })
    } catch (error) {
      const problem = problemOf(error)
      // A refused request is finished; after a network or server failure the same key goes again.
      if (problem.status >= 400 && problem.status < 500 && problem.status !== 429 && problem.code !== 'idempotency-in-progress') submission.renew()
      return problem
    }
    return undefined
  }

  return { stored, setStored, save, pending: create.isPending || update.isPending }
}
