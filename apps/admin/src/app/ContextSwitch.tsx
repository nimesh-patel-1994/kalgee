// UI-018: moving between the own session and 'login as'. The old page is taken down first, the app goes to the target
// (company dashboard, or back to the company detail) and only then renders again, so no page loads with the wrong token.
// While acting as a company it also ends the session at its expiry and keeps the own session alive.
import { useEffect, useState, type ReactNode } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { toast } from 'sonner'
import { endImpersonationSession, endSession, refreshSession } from '@/api/session'
import { useSession } from '@/features/auth/api'
import { Spinner } from '@/shared/ui/spinner'

function useImpersonationLifetime(expiresAt: string | undefined, idleTimeoutMinutes: number) {
  useEffect(() => {
    if (!expiresAt) return
    // shortcut(UI-018): the browser clock decides the client-side expiry; upgrade to a lifetime from the server if
    // clock skew is reported (the server refuses an expired token anyway).
    const expiry = setTimeout(endImpersonationSession, Math.max(0, Date.parse(expiresAt) - Date.now()))
    // The company token does not count as activity of the own session, which would idle out underneath.
    const keepAlive = setInterval(
      () => {
        refreshSession().then(
          (token) => {
            if (!token) endSession('expired')
          },
          () => undefined, // offline or throttled: the next round tries again
        )
      },
      Math.max(1, Math.floor(idleTimeoutMinutes / 3)) * 60_000,
    )
    return () => {
      clearTimeout(expiry)
      clearInterval(keepAlive)
    }
  }, [expiresAt, idleTimeoutMinutes])
}

export function ContextSwitch({ children }: { children: ReactNode }) {
  const { impersonation, idleTimeoutMinutes } = useSession()
  const context = impersonation?.companyId ?? null
  const [shown, setShown] = useState(context)
  const { pathname } = useLocation()
  const navigate = useNavigate()
  const target = context ? '/' : `/platform/companies/${shown}`
  const switching = shown !== context

  if (switching && pathname === target) setShown(context)

  useImpersonationLifetime(impersonation?.expiresAt, idleTimeoutMinutes)

  useEffect(() => {
    if (!switching) return
    if (!context) toast.info('Login-as ended. You are back as Super Admin.', { id: 'impersonation-ended' })
    void navigate(target, { replace: true })
  }, [switching, context, target, navigate])

  return switching ? <Spinner label="Switching account" className="min-h-screen" /> : children
}
