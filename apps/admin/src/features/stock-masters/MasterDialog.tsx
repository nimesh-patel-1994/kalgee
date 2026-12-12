// UI-050 to UI-052: the form dialog of a stock master: refusals on their field or above the form, and the version conflict.
import { useState, type ReactNode } from 'react'
import type { FieldValues, Path, UseFormReturn } from 'react-hook-form'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError } from '@/shared/ui/form'

/** What a problem code means on this form; with a field it is shown there. */
export interface Refusal<T extends FieldValues> {
  field?: Path<T>
  message: string
}

export function MasterDialog<T extends FieldValues>({
  title,
  description,
  submitLabel,
  form,
  pending,
  onSubmit,
  onReload,
  onClose,
  onCloseAutoFocus,
  children,
}: {
  title: string
  description: string
  submitLabel: string
  form: UseFormReturn<T>
  pending: boolean
  /** Sends the valid values; answers the problem of a refused save. */
  onSubmit: (values: T) => Promise<{ problem: AppProblem; refusals: Record<string, Refusal<T>> } | undefined>
  /** Reads the record again after a version conflict. */
  onReload: () => Promise<void>
  onClose: () => void
  onCloseAutoFocus: (event: Event) => void
  children: ReactNode
}) {
  const [failure, setFailure] = useState<{ problem: AppProblem; message?: string }>()

  const submit = form.handleSubmit(async (values) => {
    setFailure(undefined)
    const refused = await onSubmit(values)
    if (!refused) return
    const { problem, refusals } = refused
    const known = refusals[problem.code]
    if (known?.field) {
      form.setError(known.field, { type: 'server', message: known.message })
      return
    }
    applyFieldErrors(form, problem)
    if (known || Object.keys(problem.fieldErrors).length === 0) setFailure({ problem, message: known?.message })
  })

  return (
    <Dialog open onOpenChange={(open) => !open && !pending && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>{description}</DialogDescription>
        </DialogHeader>
        <form noValidate aria-label={title} onSubmit={(event) => void submit(event)} aria-busy={pending} className="grid gap-4">
          {failure &&
            (failure.message ? (
              <FormError>{failure.message}</FormError>
            ) : (
              <SaveProblem problem={failure.problem} onReload={() => void onReload().then(() => setFailure(undefined))} />
            ))}
          {children}
          <DialogFooter>
            <Button type="button" variant="outline" disabled={pending} onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" disabled={pending}>
              {pending ? 'Saving…' : submitLabel}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
