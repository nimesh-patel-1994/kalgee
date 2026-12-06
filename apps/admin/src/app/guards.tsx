// UI-003: route wrappers. UX only: the API authorises every request (SEC-UI-003).
import type { ReactNode } from 'react'
import { Navigate, useLocation, useSearchParams } from 'react-router'
import type { components } from '@/api/schema'
import { useMyPermissionsQuery } from '@/features/access/api'
import { isAllowed, type Access } from '@/features/access/permissions'
import { signOut, useMeQuery, useSession } from '@/features/auth/api'
import { rateLimitNote } from '@/features/auth/messages'
import { useInactivityTimer } from '@/features/auth/use-inactivity-timer'
import { isImportEntity } from '@/features/imports/entities'
import ForbiddenPage from '@/features/shell/ForbiddenPage'
import NotFoundPage from '@/features/shell/NotFoundPage'
import { Button } from '@/shared/ui/button'
import { Spinner } from '@/shared/ui/spinner'
import { ContextSwitch } from './ContextSwitch'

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
      <ContextSwitch>{children}</ContextSwitch>
    </>
  )
}

function RoleRoute({ allowed, children }: { allowed: (me: Me) => boolean; children: ReactNode }) {
  const me = useMeQuery()
  if (me.isPending) return <Spinner label="Loading" />
  if (me.isError) {
    return (
      <section role="alert" className="mx-auto flex max-w-md flex-col items-center gap-3 py-16 text-center">
        <p className="text-muted-foreground">Your account could not be loaded. Please try again.{rateLimitNote(me.error)}</p>
        <Button onClick={() => void me.refetch()}>Retry</Button>
      </section>
    )
  }
  return allowed(me.data) ? children : <ForbiddenPage />
}

/** Pages of the own account (UI-018): closed while acting as a company, whose token would act on the Super Admin. */
export function OwnAccountRoute({ children }: { children: ReactNode }) {
  return useSession().impersonation ? <ForbiddenPage /> : children
}

/** Pages that need a permission (UI-009): the same rule as the menu entry; the 403 page otherwise. */
export function PermissionRoute({ access, children }: { access: Access; children: ReactNode }) {
  const mine = useMyPermissionsQuery()
  if (mine.isPending) return <Spinner label="Loading" />
  if (!mine.data) {
    return (
      <section role="alert" className="mx-auto flex max-w-md flex-col items-center gap-3 py-16 text-center">
        <p className="text-muted-foreground">Your permissions could not be loaded. Please try again.{rateLimitNote(mine.error)}</p>
        <Button onClick={() => void mine.refetch()}>Retry</Button>
      </section>
    )
  }
  return isAllowed(mine.data, access) ? children : <ForbiddenPage />
}

/** The import wizard (UI-041): `<entity>:create` of the entity in the address; an unknown entity is no page. */
export function ImportRoute({ children }: { children: ReactNode }) {
  const entity = useSearchParams()[0].get('entity')
  return isImportEntity(entity) ? <PermissionRoute access={{ module: entity, action: 'create' }}>{children}</PermissionRoute> : <NotFoundPage />
}

/** Platform pages: the Super Admin, and not while acting as a company. Use inside `ProtectedRoute`. */
export function SuperAdminRoute({ children }: { children: ReactNode }) {
  return <RoleRoute allowed={(me) => me.roleKind === 'super_admin' && !me.impersonation}>{children}</RoleRoute>
}

/** Pages for the Company Admin only (UI-025). Use inside `ProtectedRoute`. */
export function CompanyAdminRoute({ children }: { children: ReactNode }) {
  return <RoleRoute allowed={(me) => me.roleKind === 'company_admin' && !me.impersonation}>{children}</RoleRoute>
}

/** The company's setup (UI-033, UI-034): its Admin, or the Super Admin while acting as the company. Use inside `ProtectedRoute`. */
export function CompanySetupRoute({ children }: { children: ReactNode }) {
  return <RoleRoute allowed={(me) => me.roleKind === 'company_admin' || Boolean(me.impersonation)}>{children}</RoleRoute>
}

/** Company pages: Company Admin and staff, or the Super Admin while acting as a company. Use inside `ProtectedRoute`. */
export function CompanyRoute({ children }: { children: ReactNode }) {
  return <RoleRoute allowed={(me) => me.roleKind !== 'super_admin' || Boolean(me.impersonation)}>{children}</RoleRoute>
}
