// UI-003: route wrappers. UX only: the API authorises every request (SEC-UI-003).
import type { ReactNode } from 'react'
import { Navigate, useLocation } from 'react-router'
import type { components } from '@/api/schema'
import { signOut, useMeQuery, useSession } from '@/features/auth/api'
import { useInactivityTimer } from '@/features/auth/use-inactivity-timer'
import { Button } from '@/shared/ui/button'
import { Spinner } from '@/shared/ui/spinner'

type Me = components['schemas']['Me']

/** UI-008: signs out after the idle timeout of the token response; the login page then shows the inactivity message. */
function InactivityWatcher({ minutes }: { minutes: number }) {
  useInactivityTimer(minutes, () => void signOut('expired'))
  return null
}

/** Signed-in users only; others go to the login page, which returns them here after sign-in. */
export function ProtectedRoute({ children }: { children: ReactNode }) {
  const { status, reason, idleTimeoutMinutes } = useSession()
  const location = useLocation()

  if (status === 'loading') return <Spinner label="Checking your session" className="min-h-screen" />
  if (status === 'anonymous') {
    return (
      <Navigate
        replace
        to={reason === 'expired' ? '/login?reason=expired' : '/login'}
        state={reason === 'signed-out' ? undefined : { from: location.pathname + location.search }}
      />
    )
  }
  return (
    <>
      <InactivityWatcher minutes={idleTimeoutMinutes} />
      {children}
    </>
  )
}

function RoleRoute({ allowed, children }: { allowed: (me: Me) => boolean; children: ReactNode }) {
  const me = useMeQuery()
  if (me.isPending) return <Spinner label="Loading" />
  if (me.isError) {
    return (
      <section role="alert" className="mx-auto flex max-w-md flex-col items-center gap-3 py-16 text-center">
        <p className="text-muted-foreground">Your account could not be loaded. Please try again.</p>
        <Button onClick={() => void me.refetch()}>Retry</Button>
      </section>
    )
  }
  if (!allowed(me.data)) {
    // shortcut(UI-003): inline denied message; upgrade to the shared 403 page when UI-009 adds it.
    return (
      <section className="mx-auto flex max-w-md flex-col items-center gap-3 py-16 text-center">
        <h1 className="text-2xl font-semibold">No access</h1>
        <p className="text-muted-foreground">You don't have access to this page.</p>
      </section>
    )
  }
  return children
}

/** Platform pages: the Super Admin, and not while acting as a company. Use inside `ProtectedRoute`. */
export function SuperAdminRoute({ children }: { children: ReactNode }) {
  return <RoleRoute allowed={(me) => me.roleKind === 'super_admin' && !me.impersonation}>{children}</RoleRoute>
}

/** Company pages: Company Admin and staff, or the Super Admin while acting as a company. Use inside `ProtectedRoute`. */
export function CompanyRoute({ children }: { children: ReactNode }) {
  return <RoleRoute allowed={(me) => me.roleKind !== 'super_admin' || Boolean(me.impersonation)}>{children}</RoleRoute>
}
