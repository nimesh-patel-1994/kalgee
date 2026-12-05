// UI-030: the Super Admin's actions across the platform.
import { useInfiniteQuery } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'

export interface ActivityFilter {
  /** Inclusive, and exclusive end, as server date-times. */
  from: string
  to: string
  companyId?: string
  actorUserId?: string
}

const PAGE_SIZE = 25

export function useActivityQuery(filter: ActivityFilter, enabled: boolean) {
  return useInfiniteQuery({
    queryKey: ['audit', 'platform', filter],
    queryFn: ({ pageParam }) =>
      unwrap(apiClient.GET('/v1/platform/audit-log', { params: { query: { ...filter, page: pageParam, pageSize: PAGE_SIZE } } })),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.hasNextPage ? last.page + 1 : undefined),
    enabled,
    staleTime: 0,
  })
}
