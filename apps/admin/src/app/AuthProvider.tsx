// UI-003: restores the session at app start (silent refresh from the HttpOnly cookie) and clears the query cache
// whenever the session ends (logout, idle timeout, refused refresh: SEC-UI-001) or 'login as' starts or ends
// (SEC-UI-006). The tokens themselves live in `@/api/session`.
import { useEffect, type ReactNode } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { endSession, getSession, refreshSession, subscribeSession } from '@/api/session'
import { authKeys } from '@/features/auth/api'

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()

  useEffect(() => {
    let context = getSession().impersonation?.companyId
    const unsubscribe = subscribeSession(() => {
      const { status, impersonation } = getSession()
      // Cached data belongs to one context: it is dropped when 'login as' starts or ends (no tenant data carries over).
      if (status === 'anonymous' || impersonation?.companyId !== context) queryClient.clear()
      context = impersonation?.companyId
    })
    if (getSession().status === 'loading') {
      refreshSession().then(
        (token) => {
          if (token) queryClient.setQueryData(authKeys.me, token.user)
          else if (getSession().status === 'loading') endSession() // no cookie or refused: plain sign-in, no message
        },
        () => endSession(),
      )
    }
    return unsubscribe
  }, [queryClient])

  return children
}
