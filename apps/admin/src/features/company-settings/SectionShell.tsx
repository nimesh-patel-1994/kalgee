// UI-033: the frame of a settings section: its messages, fields, save button and the unsaved-changes prompt.
import type { ReactNode } from 'react'
import type { AppProblem } from '@/api/problem'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { FormNotice } from '@/shared/ui/form'
import { UnsavedGuard } from '@/shared/unsaved-guard'

export function SectionShell({
  label,
  section,
  dirty,
  busy,
  children,
}: {
  /** Names the section, also in its save button: "Save <label>". */
  label: string
  section: { onSubmit: (event: React.FormEvent) => unknown; pending: boolean; problem?: AppProblem; unchanged: boolean; reload: () => void }
  dirty: boolean
  /** Something else keeps the section from being saved, such as an upload. */
  busy?: boolean
  children: ReactNode
}) {
  const { onSubmit, pending, problem, unchanged, reload } = section
  return (
    <form noValidate aria-label={label} onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid max-w-3xl gap-4">
      {problem && <SaveProblem problem={problem} onReload={reload} />}
      {unchanged && !dirty && <FormNotice>Nothing has changed.</FormNotice>}
      {children}
      <Button type="submit" size="lg" disabled={pending || busy} className="justify-self-start">
        {pending ? 'Saving…' : `Save ${label.toLowerCase()}`}
      </Button>
      <UnsavedGuard when={dirty} />
    </form>
  )
}
