// UI-031: offboarding requests (Super Admin).
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { companyKeys } from '@/features/platform-companies/api'
import { saveFile } from '@/shared/lib/download'
import { fetchAllPages } from '@/shared/paging'

export type OffboardingRequest = components['schemas']['OffboardingRequest']

const key = ['offboarding'] as const
/** The server's jobs run every 15 minutes; an open page notices their work within this time. */
const POLL_MS = 60_000

/** Neither deleted nor cancelled. */
export const isOpen = ({ status }: Pick<OffboardingRequest, 'status'>) => status !== 'deleted' && status !== 'cancelled'

const fetchPage = (query: { page: number; pageSize: number }) => unwrap(apiClient.GET('/v1/platform/offboarding-requests', { params: { query } }))

export function useOffboardingListQuery(params: { page: number; pageSize: number }) {
  return useQuery({
    queryKey: [...key, 'list', params],
    queryFn: () => fetchPage(params),
    placeholderData: keepPreviousData,
    refetchInterval: (query) => (query.state.data?.items.some(isOpen) ? POLL_MS : false),
  })
}

/** The requests of one company. The operation has no company filter, so every page is read. */
export function useCompanyOffboardingQuery(companyId: string) {
  return useQuery({
    queryKey: [...key, 'company', companyId],
    queryFn: async () => (await fetchAllPages(fetchPage)).filter((request) => request.companyId === companyId),
  })
}

/** Starting suspends the company; cancelling allows it to be reactivated: both screens read again. */
function useInvalidate() {
  const queryClient = useQueryClient()
  return () => {
    void queryClient.invalidateQueries({ queryKey: key })
    void queryClient.invalidateQueries({ queryKey: companyKeys.all })
  }
}

export function useStartOffboardingMutation(companyId: string) {
  const invalidate = useInvalidate()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: components['schemas']['OffboardingStart']; idempotencyKey: string }) =>
      unwrap(
        apiClient.POST('/v1/platform/companies/{companyId}/offboarding', {
          params: { path: { companyId }, header: { 'Idempotency-Key': idempotencyKey } },
          body,
        }),
      ),
    // Not awaited: the dialog closes before the buttons of the page change.
    onSettled: invalidate,
  })
}

export function useCancelOffboardingMutation() {
  const invalidate = useInvalidate()
  return useMutation({
    mutationFn: (requestId: string) =>
      unwrap(apiClient.POST('/v1/platform/offboarding-requests/{requestId}/cancel', { params: { path: { requestId } } })),
    onSettled: invalidate,
  })
}

/** The zip needs the bearer token, so it is fetched and handed to the browser as a download. */
export function useDownloadExportMutation() {
  const invalidate = useInvalidate()
  return useMutation({
    mutationFn: async (requestId: string) => {
      const content = await unwrap(
        apiClient.GET('/v1/platform/offboarding-requests/{requestId}/export', { params: { path: { requestId } }, parseAs: 'arrayBuffer' }),
      )
      saveFile(content as unknown as ArrayBuffer, 'application/zip', `offboarding-${requestId.replaceAll('-', '')}.zip`)
    },
    // A refused download means the list is out of date.
    onError: invalidate,
  })
}
