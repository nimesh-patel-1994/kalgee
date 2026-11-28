// UI-003: restores the session at app start (silent refresh from the HttpOnly cookie) and clears the query cache
// whenever the session ends (logout, idle timeout, refused refresh: SEC-UI-001). The token itself lives in `@/api/session`.
import { useEffect, type ReactNode } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { endSession, getSession, refreshSession, subscribeSession } from '@/api/session'
import { authKeys } from '@/features/auth/api'

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()

  useEffect(() => {
    const unsubscribe = subscribeSession(() => {
      if (getSession().status === 'anonymous') queryClient.clear()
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
