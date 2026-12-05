// UI-033: asks before unsaved changes are lost, on a change of page or tab and when the browser tab is closed.
import { useEffect, useRef } from 'react'
import { useBlocker } from 'react-router'
import { getSession } from '@/api/session'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '@/shared/ui/alert-dialog'

/** Render at most one at a time: the router holds one blocker. */
export function UnsavedGuard({ when }: { when: boolean }) {
  const opener = useRef<Element | null>(null)
  const blocker = useBlocker(({ currentLocation, nextLocation }) => {
    // An ended session must reach the sign-in page.
    const blocked =
      when && getSession().status === 'authenticated' && (currentLocation.pathname !== nextLocation.pathname || currentLocation.search !== nextLocation.search)
    if (blocked) opener.current = document.activeElement
    return blocked
  })

  useEffect(() => {
    if (!when) return
    const warn = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [when])

  return (
    <AlertDialog open={blocker.state === 'blocked'} onOpenChange={(open) => !open && blocker.reset?.()}>
      <AlertDialogContent
        onCloseAutoFocus={(event) => {
          event.preventDefault()
          if (opener.current instanceof HTMLElement && opener.current.isConnected) opener.current.focus()
        }}
      >
        <AlertDialogHeader>
          <AlertDialogTitle>Discard unsaved changes?</AlertDialogTitle>
          <AlertDialogDescription>What you changed here has not been saved.</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>Keep editing</AlertDialogCancel>
          <AlertDialogAction variant="destructive" onClick={() => blocker.proceed?.()}>
            Discard changes
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
