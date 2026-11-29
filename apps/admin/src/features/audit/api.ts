// UI-013: the audit trail of one record.
import { useInfiniteQuery } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'

export type AuditEntry = components['schemas']['AuditEntry']

const PAGE_SIZE = 25
/** The API answers the last 30 days unless asked, and at most 366 days. */
const HISTORY_DAYS = 365

export function useRecordHistoryQuery(entityType: string, entityId: string) {
  return useInfiniteQuery({
    queryKey: ['audit', entityType, entityId],
    // shortcut(UI-013): the last 12 months only; upgrade with a date filter when older changes must be shown.
    queryFn: ({ pageParam }) => {
      const from = new Date(Date.now() - HISTORY_DAYS * 86_400_000).toISOString()
      return unwrap(apiClient.GET('/v1/audit-log', { params: { query: { entityType, entityId, from, page: pageParam, pageSize: PAGE_SIZE } } }))
    },
    initialPageParam: 1,
    getNextPageParam: (last) => (last.hasNextPage ? (last.page ?? 1) + 1 : undefined),
    staleTime: 0, // opened right after a change, it must show that change
  })
}
