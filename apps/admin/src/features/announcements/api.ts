// UI-027: announcement management (Super Admin) and the running announcements of a company user.
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { MAX_PAGE_SIZE } from '@/shared/paging'

export type Announcement = components['schemas']['Announcement']
export type AnnouncementWrite = components['schemas']['AnnouncementWrite']

const keys = { list: ['announcements', 'list'] as const, active: ['announcements', 'active'] as const }
/** A new or ended announcement reaches an open page within this time. */
const ACTIVE_REFRESH_MS = 5 * 60_000

export function useAnnouncementsQuery(params: { page: number; pageSize: number }) {
  return useQuery({
    queryKey: [...keys.list, params],
    queryFn: () => unwrap(apiClient.GET('/v1/platform/announcements', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useCreateAnnouncementMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: AnnouncementWrite; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/platform/announcements', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: keys.list }),
  })
}

export function useUpdateAnnouncementMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: components['schemas']['AnnouncementUpdate'] }) =>
      unwrap(apiClient.PUT('/v1/platform/announcements/{announcementId}', { params: { path: { announcementId: id } }, body })),
    // Also after a version conflict, so the next save carries the latest version.
    onSettled: () => queryClient.invalidateQueries({ queryKey: keys.list }),
  })
}

export function useActiveAnnouncementsQuery() {
  return useQuery({
    queryKey: keys.active,
    queryFn: () => unwrap(apiClient.GET('/v1/announcements/active', { params: { query: { page: 1, pageSize: MAX_PAGE_SIZE } } })),
    refetchInterval: ACTIVE_REFRESH_MS,
  })
}

export function useDismissMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (announcementId: string) =>
      unwrap(apiClient.POST('/v1/announcements/{announcementId}/dismiss', { params: { path: { announcementId } } })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: keys.active }),
  })
}
