// UI-033, UI-034, UI-038: why a save was refused; a version conflict offers the latest record.
import type { AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'

export function SaveProblem({ problem, onReload, prefix }: { problem: AppProblem; onReload: () => void; prefix?: string }) {
  if (problem.code === 'conflict-version') {
    return (
      <FormError className="flex flex-wrap items-center justify-between gap-3">
        <span>{prefix} Changed by someone else, reload.</span>
        <Button type="button" variant="outline" onClick={onReload}>
          Reload
        </Button>
      </FormError>
    )
  }
  return (
    <FormError>
      {prefix} {writeMessage(problem)}
    </FormError>
  )
}
