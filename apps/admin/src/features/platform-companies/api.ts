// UI-015..UI-018: query keys and hooks for the platform company operations (Super Admin).
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import { ProblemError } from '@/api/problem'
import type { components, operations } from '@/api/schema'
import { endImpersonationSession, startImpersonationSession } from '@/api/session'
import { problemOf } from '@/features/auth/messages'
import { MAX_PAGE_SIZE } from '@/shared/paging'
import { toast } from 'sonner'

type Schemas = components['schemas']
export type Company = Schemas['Company']
export type CompanySummary = Schemas['CompanySummary']
export type CompanyStatus = Schemas['CompanyStatus']
export type CompanyCreate = Schemas['CompanyCreate']
export type CompanyUpdate = Schemas['CompanyUpdate']
export type CompanyStatusChange = Schemas['CompanyStatusChange']
export type CompanyStatusHistoryEntry = Schemas['CompanyStatusHistoryEntry']
export type CompanyAdmin = Schemas['CompanyAdmin']
export type CompanyAdminCreate = Schemas['CompanyAdminCreate']
export type CompanyAdminUpdate = Schemas['CompanyAdminUpdate']
export type CompanyListParams = NonNullable<operations['listCompanies']['parameters']['query']>

export const companyKeys = {
  all: ['companies'] as const,
  lists: ['companies', 'list'] as const,
  list: (params: CompanyListParams) => ['companies', 'list', params] as const,
  one: (id: string) => ['companies', 'one', id] as const,
  detail: (id: string) => ['companies', 'one', id, 'detail'] as const,
  history: (id: string, params: object) => ['companies', 'one', id, 'history', params] as const,
  admin: (id: string) => ['companies', 'one', id, 'admin'] as const,
  usage: (id: string) => ['companies', 'one', id, 'usage'] as const,
  gstStates: ['gst-states'] as const,
}

const path = (companyId: string) => ({ params: { path: { companyId } } })

export function useCompaniesQuery(params: CompanyListParams) {
  return useQuery({
    queryKey: companyKeys.list(params),
    queryFn: () => unwrap(apiClient.GET('/v1/platform/companies', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useCompanyQuery(companyId: string, options: { refetchOnMount?: 'always' } = {}) {
  return useQuery({
    queryKey: companyKeys.detail(companyId),
    queryFn: () => unwrap(apiClient.GET('/v1/platform/companies/{companyId}', path(companyId))),
    enabled: Boolean(companyId),
    ...options,
  })
}

/** State code to name; the list is small and fixed, so one page holds it. */
export function useGstStatesQuery() {
  return useQuery({
    queryKey: companyKeys.gstStates,
    queryFn: () => unwrap(apiClient.GET('/v1/reference/gst-states', { params: { query: { page: 1, pageSize: MAX_PAGE_SIZE } } })),
    select: (page) => new Map(page.items.map((state) => [state.code, state.name])),
    staleTime: Infinity,
  })
}

export function useCreateCompanyMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: CompanyCreate; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/platform/companies', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: companyKeys.lists }),
  })
}

export function useUpdateCompanyMutation(companyId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: CompanyUpdate) => unwrap(apiClient.PATCH('/v1/platform/companies/{companyId}', { ...path(companyId), body })),
    // Not after a failure: a version conflict is resolved by the user with "Reload", never by a silent refetch.
    onSuccess: () => queryClient.invalidateQueries({ queryKey: companyKeys.all }),
  })
}

export function useCompanyStatusMutation(companyId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: CompanyStatusChange) => unwrap(apiClient.POST('/v1/platform/companies/{companyId}/status', { ...path(companyId), body })),
    // Not awaited: the dialog closes and returns the focus before its button changes with the new status.
    onSettled: () => void queryClient.invalidateQueries({ queryKey: companyKeys.all }),
  })
}

export function useDeleteCompanyMutation(companyId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => unwrap(apiClient.DELETE('/v1/platform/companies/{companyId}', path(companyId))),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: companyKeys.all }),
  })
}

export function useStatusHistoryQuery(companyId: string, params: { page: number; pageSize: number }) {
  return useQuery({
    queryKey: companyKeys.history(companyId, params),
    queryFn: () =>
      unwrap(apiClient.GET('/v1/platform/companies/{companyId}/status-history', { params: { path: { companyId }, query: params } })),
    placeholderData: keepPreviousData,
  })
}

/** `null` when the company has no Admin yet (the API answers 404). */
export function useCompanyAdminQuery(companyId: string) {
  return useQuery({
    queryKey: companyKeys.admin(companyId),
    queryFn: async () => {
      try {
        return await unwrap(apiClient.GET('/v1/platform/companies/{companyId}/admin', path(companyId)))
      } catch (error) {
        if (error instanceof ProblemError && error.problem.status === 404) return null
        throw error
      }
    },
  })
}

/** The Admin shows in the list, the detail (`hasAdmin`, `adminName`) and the usage count: refetch the company. */
function useInvalidateAdmin() {
  const queryClient = useQueryClient()
  return () => queryClient.invalidateQueries({ queryKey: companyKeys.all })
}

export function useCreateCompanyAdminMutation(companyId: string) {
  const invalidate = useInvalidateAdmin()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: CompanyAdminCreate; idempotencyKey: string }) =>
      unwrap(
        apiClient.POST('/v1/platform/companies/{companyId}/admin', {
          params: { path: { companyId }, header: { 'Idempotency-Key': idempotencyKey } },
          body,
        }),
      ),
    onSettled: invalidate, // also after a 409: the existing Admin is then shown
  })
}

export function useUpdateCompanyAdminMutation(companyId: string) {
  const invalidate = useInvalidateAdmin()
  return useMutation({
    mutationFn: (body: CompanyAdminUpdate) => unwrap(apiClient.PATCH('/v1/platform/companies/{companyId}/admin', { ...path(companyId), body })),
    onSettled: invalidate, // also after a 409: the form needs the latest version
  })
}

export function useResetAdminCredentialsMutation(companyId: string) {
  const invalidate = useInvalidateAdmin()
  return useMutation({
    mutationFn: () => unwrap(apiClient.POST('/v1/platform/companies/{companyId}/admin/reset-credentials', path(companyId))),
    onSettled: invalidate,
  })
}

export function useCompanyUsageQuery(companyId: string) {
  return useQuery({
    queryKey: companyKeys.usage(companyId),
    queryFn: () => unwrap(apiClient.GET('/v1/platform/companies/{companyId}/usage', path(companyId))),
  })
}

export function useStartImpersonationMutation(companyId: string, companyDeleted: boolean) {
  return useMutation({
    // The token goes straight to the session module, never into the query cache (SEC-UI-006).
    mutationFn: async (reason: string) => {
      const token = await unwrap(apiClient.POST('/v1/platform/companies/{companyId}/impersonation', { ...path(companyId), body: { reason } }))
      startImpersonationSession(token, companyDeleted)
    },
    retry: false,
  })
}

/** "End" always returns to the Super Admin, also when the server cannot be told. */
export function useEndImpersonationMutation() {
  return useMutation({
    mutationFn: async () => {
      try {
        await unwrap(apiClient.POST('/v1/platform/impersonation/end'))
      } catch (error) {
        if (problemOf(error).status !== 401) {
          toast.error('The server could not be told. The login-as session expires by itself within 30 minutes.')
        }
      } finally {
        endImpersonationSession()
      }
    },
    retry: false,
  })
}
