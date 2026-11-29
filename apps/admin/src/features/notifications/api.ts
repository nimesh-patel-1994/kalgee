// UI-022: query keys and hooks for the notification operations (the caller's own rows).
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'

type Schemas = components['schemas']
export type Notification = Schemas['Notification']
export type NotificationType = Schemas['NotificationType']
export type NotificationPreference = Schemas['NotificationPreference']

export const notificationKeys = {
  all: ['notifications'] as const,
  list: ['notifications', 'list'] as const,
  unread: ['notifications', 'unread'] as const,
  preferences: ['notification-preferences'] as const,
}

const UNREAD_REFRESH_MS = 60_000

export function useUnreadCountQuery() {
  return useQuery({
    queryKey: notificationKeys.unread,
    queryFn: () => unwrap(apiClient.GET('/v1/notifications/unread-count')),
    refetchInterval: UNREAD_REFRESH_MS,
    refetchOnWindowFocus: 'always',
  })
}

/** The last 30 days (the server's default range), newest first, one page at a time. */
export function useNotificationsQuery(enabled: boolean) {
  return useInfiniteQuery({
    queryKey: notificationKeys.list,
    queryFn: ({ pageParam }) => unwrap(apiClient.GET('/v1/notifications', { params: { query: { page: pageParam, pageSize: 25 } } })),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.hasNextPage ? last.page + 1 : undefined),
    enabled,
    refetchOnMount: 'always',
  })
}

function useRefreshNotifications() {
  const queryClient = useQueryClient()
  return () => queryClient.invalidateQueries({ queryKey: notificationKeys.all })
}

export function useMarkReadMutation() {
  const refresh = useRefreshNotifications()
  return useMutation({
    mutationFn: (notificationId: string) =>
      unwrap(apiClient.POST('/v1/notifications/{notificationId}/read', { params: { path: { notificationId } } })),
    onSettled: refresh,
  })
}

export function useMarkAllReadMutation() {
  const refresh = useRefreshNotifications()
  return useMutation({
    mutationFn: () => unwrap(apiClient.POST('/v1/notifications/read-all')),
    onSettled: refresh,
  })
}

export function usePreferencesQuery() {
  return useQuery({
    queryKey: notificationKeys.preferences,
    queryFn: () => unwrap(apiClient.GET('/v1/me/notification-preferences')),
  })
}

export function useUpdatePreferencesMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (preferences: NotificationPreference[]) => unwrap(apiClient.PUT('/v1/me/notification-preferences', { body: { preferences } })),
    onSuccess: (saved) => queryClient.setQueryData(notificationKeys.preferences, saved),
  })
}
