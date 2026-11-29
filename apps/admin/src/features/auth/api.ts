// UI-003..UI-008: query keys and hooks for the /v1/auth operations and /v1/me (components never call the client).
import { useSyncExternalStore } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import { endSession, getSession, startSession, subscribeSession, type SessionEndReason } from '@/api/session'
import type { components } from '@/api/schema'
import { deviceName } from './device'

export type Session = components['schemas']['Session']

export const authKeys = {
  me: ['auth', 'me'] as const,
  sessions: ['auth', 'sessions'] as const,
}

/** The in-memory session state (status, idle timeout); the user itself is server state: `useMeQuery`. */
export const useSession = () => useSyncExternalStore(subscribeSession, getSession)

export function useMeQuery() {
  const { status } = useSession()
  return useQuery({
    queryKey: authKeys.me,
    queryFn: () => unwrap(apiClient.GET('/v1/me')),
    enabled: status === 'authenticated',
  })
}

export function useLoginMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (credentials: { identifier: string; password: string }) =>
      unwrap(
        apiClient.POST('/v1/auth/login', {
          body: { ...credentials, clientType: 'web', device: { name: deviceName(navigator.userAgent), platform: 'web' } },
        }),
      ),
    onSuccess: (token) => {
      queryClient.setQueryData(authKeys.me, token.user)
      startSession(token)
    },
  })
}

/** Logs out the current session on the server (best effort) and always clears the token; the cache is cleared by `AuthProvider`. */
export async function signOut(reason: SessionEndReason = 'signed-out') {
  try {
    // While acting as a company, end that session first (it would otherwise live until it expires).
    if (getSession().impersonation) await apiClient.POST('/v1/platform/impersonation/end').catch(() => undefined)
    await apiClient.POST('/v1/auth/logout')
  } catch {
    // offline: the server ends the session by its own idle timeout
  } finally {
    endSession(reason)
  }
}

export function useForgotPasswordMutation() {
  return useMutation({
    mutationFn: (body: { identifier: string }) => unwrap(apiClient.POST('/v1/auth/forgot', { body })),
  })
}

export function useResetPasswordMutation() {
  return useMutation({
    mutationFn: (body: { token: string; newPassword: string }) => unwrap(apiClient.POST('/v1/auth/reset', { body })),
    onSuccess: () => endSession(), // the server revoked every session of this user, including one in this browser
  })
}

export function useChangePasswordMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: { currentPassword: string; newPassword: string }) => unwrap(apiClient.POST('/v1/auth/change-password', { body })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: authKeys.sessions }),
  })
}

export function useSessionsQuery() {
  return useQuery({
    queryKey: authKeys.sessions,
    // shortcut(UI-007): one page of 100 sessions and no pager; upgrade when a user can hold more than 100 active sessions.
    queryFn: () => unwrap(apiClient.GET('/v1/auth/sessions', { params: { query: { page: 1, pageSize: 100 } } })),
  })
}

export function useRevokeSessionMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (sessionId: string) => unwrap(apiClient.DELETE('/v1/auth/sessions/{sessionId}', { params: { path: { sessionId } } })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: authKeys.sessions }),
  })
}

export function useLogoutAllMutation() {
  return useMutation({
    mutationFn: () => unwrap(apiClient.POST('/v1/auth/logout-all')),
    onSuccess: () => endSession('signed-out'),
  })
}
