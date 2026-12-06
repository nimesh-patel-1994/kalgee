// UI-041: confirmation of an import. One Idempotency-Key per opened dialog, kept for a retry, so rows are imported once.
import { useRef, useState } from 'react'
import { newIdempotencyKey } from '@/api/idempotency'
import type { AppProblem } from '@/api/problem'
import { problemOf } from '@/features/auth/messages'
import { formatNumber } from '@/shared/lib/format'
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '@/shared/ui/alert-dialog'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { useConfirmImportMutation, useReloadImport, type ImportJob } from './api'
import { jobMessage } from './messages'

const rows = (count: number, kind: string) => `${formatNumber(count)} ${kind} ${count === 1 ? 'row' : 'rows'}`

/** No answer, a server fault or a first request still running: the same request may be sent again. */
const canRetry = (problem: AppProblem) => problem.status === 0 || problem.status >= 500 || problem.code === 'idempotency-in-progress'

export function ConfirmImport({
  job,
  rechecking,
  onStart,
  onRefused,
  focusAfter,
}: {
  job: ImportJob
  /** A re-validation is on its way: its result is not known yet. */
  rechecking: boolean
  onStart: () => void
  onRefused: (problem: AppProblem) => void
  /** Takes the focus after a confirmation, when the button is disabled. */
  focusAfter: () => void
}) {
  const confirm = useConfirmImportMutation(job.id)
  const reload = useReloadImport(job.id)
  /** What the open dialog says and sends. */
  const [asked, setAsked] = useState<{ key: string; version: number; valid: number; invalid: number }>()
  const sending = useRef(false)
  const sent = useRef(false)
  const opener = useRef<HTMLButtonElement>(null)
  const ready = job.status === 'previewed'
  const failure = confirm.error ? problemOf(confirm.error) : undefined

  const send = () => {
    // A second click arrives before the button is drawn as disabled.
    if (!asked || sending.current) return
    sending.current = true
    confirm.mutate(
      { idempotencyKey: asked.key, version: asked.version },
      {
        onSuccess: () => {
          sent.current = true
          setAsked(undefined)
        },
        onError: (error) => {
          sending.current = false
          const problem = problemOf(error)
          if (canRetry(problem)) return
          onRefused(problem)
          void reload()
          setAsked(undefined)
        },
      },
    )
  }

  return (
    <div className="space-y-2">
      <Button
        ref={opener}
        type="button"
        size="lg"
        disabled={!ready || rechecking || job.validRows === 0 || confirm.isPending}
        onClick={() => {
          onStart()
          confirm.reset()
          sending.current = false
          sent.current = false
          setAsked({ key: newIdempotencyKey(), version: job.version, valid: job.validRows, invalid: job.invalidRows })
        }}
      >
        Confirm import
      </Button>
      {ready && job.validRows === 0 && <p className="text-sm text-muted-foreground">There is no valid row to import. Fix a row first.</p>}
      <AlertDialog open={asked !== undefined} onOpenChange={(open) => !open && !confirm.isPending && setAsked(undefined)}>
        <AlertDialogContent
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            if (sent.current) focusAfter()
            else opener.current?.focus()
          }}
        >
          <AlertDialogHeader>
            <AlertDialogTitle>Import the rows?</AlertDialogTitle>
            <AlertDialogDescription>
              {asked && `Import ${rows(asked.valid, 'valid')}; ${rows(asked.invalid, 'invalid')} ${asked.invalid === 1 ? 'is' : 'are'} skipped.`}
            </AlertDialogDescription>
          </AlertDialogHeader>
          {failure && canRetry(failure) && <FormError>{jobMessage(failure)}</FormError>}
          <AlertDialogFooter>
            <AlertDialogCancel disabled={confirm.isPending}>Cancel</AlertDialogCancel>
            <Button type="button" disabled={confirm.isPending || confirm.isSuccess} onClick={send}>
              {confirm.isPending ? 'Starting…' : 'Import'}
            </Button>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  )
}
