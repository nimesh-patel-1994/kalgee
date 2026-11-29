// UI-010, UI-014: modules (rows) against actions (columns). Cells a module does not support are absent.
import { useId, type KeyboardEvent } from 'react'
import { CircleAlert } from 'lucide-react'
import { Checkbox } from '@/shared/ui/checkbox'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/shared/ui/table'
import { Tooltip, TooltipContent, TooltipTrigger } from '@/shared/ui/tooltip'
import type { Module } from './api'
import { ACTIONS, grantKey, type Action } from './grants'

const NOT_HELD = "You can't grant a permission you don't have."
const ACTION_LABELS: Record<Action, string> = { view: 'View', create: 'Create', edit: 'Edit', delete: 'Delete', export: 'Export' }

const STEPS: Record<string, [row: number, column: number]> = { ArrowUp: [-1, 0], ArrowDown: [1, 0], ArrowLeft: [0, -1], ArrowRight: [0, 1] }

/** Arrow keys move to the next existing cell in that direction. */
function moveFocus(event: KeyboardEvent<HTMLElement>, rows: number) {
  const step = STEPS[event.key]
  if (!step) return
  event.preventDefault()
  const table = event.currentTarget.closest('table')
  let row = Number(event.currentTarget.dataset.row)
  let column = Number(event.currentTarget.dataset.column)
  for (;;) {
    row += step[0]
    column += step[1]
    if (row < 0 || row >= rows || column < 0 || column >= ACTIONS.length) return
    const next = table?.querySelector<HTMLElement>(`[data-row="${row}"][data-column="${column}"]`)
    if (next) return next.focus()
  }
}

export function PermissionMatrix({
  modules,
  value,
  onChange,
  grantable,
  refused = [],
  readOnly = false,
}: {
  modules: Module[]
  /** Ticked grants, "module:action". */
  value: string[]
  onChange: (next: string[]) => void
  /** The caller's own grants (the ceiling); leave out when there is none (Super Admin). */
  grantable?: ReadonlySet<string>
  /** Grants the server refused, highlighted. */
  refused?: string[]
  readOnly?: boolean
}) {
  const hintId = useId()
  const ticked = new Set(value)
  const canGrant = (grant: string) => !grantable || grantable.has(grant)

  function toggle(module: Module, action: Action) {
    const next = new Set(ticked)
    const grant = grantKey(module.code, action)
    if (next.has(grant)) {
      // Without "view" the other actions of the module are of no use: clearing it clears the row.
      for (const a of action === 'view' ? ACTIONS : [action]) next.delete(grantKey(module.code, a))
    } else {
      next.add(grant)
      const view = grantKey(module.code, 'view')
      if (module.allowedActions.includes('view') && canGrant(view)) next.add(view)
    }
    onChange([...next])
  }

  return (
    <>
      <span id={hintId} className="sr-only">
        {NOT_HELD}
      </span>
      <Table aria-label="Permissions">
        <TableHeader>
          <TableRow>
            <TableHead className="sticky left-0 z-10 bg-background">Module</TableHead>
            {ACTIONS.map((action) => (
              <TableHead key={action} className="text-center">
                {ACTION_LABELS[action]}
              </TableHead>
            ))}
          </TableRow>
        </TableHeader>
        <TableBody>
          {modules.map((module, row) => (
            <TableRow key={module.code}>
              <th scope="row" className="sticky left-0 z-10 bg-background p-2 text-left font-medium whitespace-nowrap">
                {module.name}
              </th>
              {ACTIONS.map((action, column) => {
                const grant = grantKey(module.code, action)
                if (!module.allowedActions.includes(action)) return <TableCell key={action} />
                const checked = ticked.has(grant)
                const notHeld = !readOnly && !canGrant(grant)
                // A ticked permission the caller lacks stays removable; it cannot be ticked again.
                const locked = readOnly || (notHeld && !checked)
                const isRefused = refused.includes(grant)
                const box = (
                  <Checkbox
                    aria-label={`${module.name}: ${ACTION_LABELS[action]}${isRefused ? ' (not allowed)' : ''}`}
                    aria-disabled={locked || undefined}
                    aria-invalid={isRefused || undefined}
                    aria-describedby={notHeld ? hintId : undefined}
                    checked={checked}
                    data-row={row}
                    data-column={column}
                    className="size-6 aria-disabled:cursor-not-allowed aria-disabled:opacity-50"
                    onCheckedChange={() => {
                      if (!locked) toggle(module, action)
                    }}
                    onKeyDown={(event) => moveFocus(event, modules.length)}
                  />
                )
                return (
                  <TableCell key={action} className="text-center">
                    <span className="inline-flex items-center gap-1">
                      {notHeld ? (
                        <Tooltip>
                          <TooltipTrigger asChild>
                            <span className="inline-flex">{box}</span>
                          </TooltipTrigger>
                          <TooltipContent>{NOT_HELD}</TooltipContent>
                        </Tooltip>
                      ) : (
                        box
                      )}
                      {isRefused && <CircleAlert aria-hidden="true" className="size-4 text-destructive" />}
                    </span>
                  </TableCell>
                )
              })}
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </>
  )
}
