// A button whose action always asks first (ui-scope section 3: destructive actions confirm in an alert dialog).
import { type RefObject, useRef } from 'react'

import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  AlertDialogTrigger,
} from '@/shared/ui/alert-dialog'
import { Button } from '@/shared/ui/button'

export function ConfirmButton({
  label,
  accessibleLabel,
  title,
  description,
  confirmLabel,
  destructive = false,
  disabled,
  focusAfterClose,
  onConfirm,
}: {
  label: string
  /** Names the record when the button repeats per row. */
  accessibleLabel?: string
  title: string
  description: string
  confirmLabel: string
  destructive?: boolean
  disabled?: boolean
  /** Where the focus goes when the dialog closes, for a row that is replaced after the action (otherwise it returns to this button). */
  focusAfterClose?: RefObject<HTMLElement | null>
  onConfirm: () => void
}) {
  const confirmed = useRef(false)
  return (
    <AlertDialog>
      <AlertDialogTrigger asChild>
        <Button type="button" variant={destructive ? 'destructive' : 'outline'} aria-label={accessibleLabel} disabled={disabled}>
          {label}
        </Button>
      </AlertDialogTrigger>
      <AlertDialogContent
        onCloseAutoFocus={(event) => {
          // Cancel and Escape return to the button as usual; only a confirmed action moves the focus on.
          const target = confirmed.current ? focusAfterClose?.current : null
          confirmed.current = false
          if (!target) return
          event.preventDefault()
          target.focus()
        }}
      >
        <AlertDialogHeader>
          <AlertDialogTitle>{title}</AlertDialogTitle>
          <AlertDialogDescription>{description}</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>Cancel</AlertDialogCancel>
          <AlertDialogAction variant={destructive ? 'destructive' : 'default'} onClick={() => {
              confirmed.current = true
              onConfirm()
            }}
          >
            {confirmLabel}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
