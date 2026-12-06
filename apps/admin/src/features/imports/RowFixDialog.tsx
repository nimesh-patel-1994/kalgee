// UI-041: replaces the values of one row; the server checks the row again at once.
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import type { AppProblem } from '@/api/problem'
import { problemOf } from '@/features/auth/messages'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useFixRowMutation, useReloadImport, type ImportJob, type ImportRow } from './api'
import { jobMessage } from './messages'

/** The contract's limit of one value. */
const MAX_LENGTH = 1000

export function RowFixDialog({
  jobId,
  columns,
  row,
  onClose,
  onRefused,
  onCloseAutoFocus,
}: {
  jobId: string
  columns: ImportJob['columns']
  row: ImportRow
  onClose: () => void
  /** The job or the row moved on: the dialog closes and the page shows why. */
  onRefused: (problem: AppProblem) => void
  onCloseAutoFocus: (event: Event) => void
}) {
  /** The row as last answered by the server: its errors and version. */
  const [stored, setStored] = useState(row)
  const fix = useFixRowMutation(jobId)
  const reload = useReloadImport(jobId)
  // By position: a column key comes with the data, so it is not used as a form path.
  const form = useForm<{ values: string[] }>({ defaultValues: { values: columns.map((column) => row.values[column.key] ?? '') } })
  const failure = fix.error ? problemOf(fix.error) : undefined
  const columnKeys = new Set(columns.map((column) => column.key))
  /** `null`: the errors that belong to no column of the form. */
  const errorsOf = (key: string | null) =>
    stored.errors
      .filter((error) => (error.column && columnKeys.has(error.column) ? error.column : null) === key)
      .map((error) => error.message)
      .join(' ')
  const rowError = errorsOf(null)

  const onSubmit = form.handleSubmit(({ values }) => {
    const body = { values: Object.fromEntries(columns.map((column, index) => [column.key, values[index]?.trim() ? values[index] : null])), version: stored.version }
    fix.mutate(
      { rowId: stored.id, body },
      {
        onSuccess: (saved) => {
          setStored(saved)
          if (saved.status === 'invalid') return
          toast.success(`Row ${saved.rowNumber} is valid.`)
          onClose()
        },
        onError: (error) => {
          const problem = problemOf(error)
          if (problem.status !== 409) return
          onRefused(problem)
          void reload()
          onClose()
        },
      },
    )
  })

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Fix row {row.rowNumber}</DialogTitle>
          <DialogDescription>The row is checked again when you save it.</DialogDescription>
        </DialogHeader>
        <form noValidate onSubmit={(event) => void onSubmit(event)} aria-busy={fix.isPending} className="grid gap-4">
          {failure && <FormError>{jobMessage(failure)}</FormError>}
          {stored !== row && stored.status === 'invalid' && <FormError>The row is still invalid. Check the messages.</FormError>}
          {rowError && <FormError>{rowError}</FormError>}
          {columns.map((column, index) => (
            <FormField key={column.key} label={column.header} required={column.required} hint={column.description} error={errorsOf(column.key) || undefined}>
              {(control) => <Input {...control} {...form.register(`values.${index}`)} maxLength={MAX_LENGTH} autoComplete="off" disabled={fix.isPending} />}
            </FormField>
          ))}
          <DialogFooter>
            <Button type="submit" disabled={fix.isPending}>
              {fix.isPending ? 'Saving…' : 'Save row'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
