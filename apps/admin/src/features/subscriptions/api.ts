// UI-020, UI-021: query keys and hooks for the plan and subscription operations (Super Admin).
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components, operations } from '@/api/schema'
import { companyKeys } from '@/features/platform-companies/api'
import { MAX_PAGE_SIZE } from '@/shared/paging'

type Schemas = components['schemas']
export type Plan = Schemas['Plan']
export type PlanType = Schemas['PlanType']
export type PlanCycle = Schemas['PlanCycle']
export type PlanWrite = Schemas['PlanWrite']
export type PlanUpdate = Schemas['PlanUpdate']
export type BillingCycle = Schemas['BillingCycle']
export type Subscription = Schemas['Subscription']
export type SubscriptionStatus = Schemas['SubscriptionStatus']
export type SubscriptionEvent = Schemas['SubscriptionEvent']
export type SubscriptionActionRequest = Schemas['SubscriptionActionRequest']
export type SubscriptionAction = SubscriptionActionRequest['action']
export type PlanListParams = NonNullable<operations['listPlans']['parameters']['query']>

export const planKeys = {
  all: ['plans'] as const,
  list: (params: PlanListParams) => ['plans', 'list', params] as const,
  one: (id: string) => ['plans', 'one', id] as const,
}

export const subscriptionKeys = {
  one: (companyId: string) => ['subscriptions', companyId] as const,
  current: (companyId: string) => ['subscriptions', companyId, 'current'] as const,
  events: (companyId: string, params: object) => ['subscriptions', companyId, 'events', params] as const,
}

export function usePlansQuery(params: PlanListParams) {
  return useQuery({
    queryKey: planKeys.list(params),
    queryFn: () => unwrap(apiClient.GET('/v1/platform/plans', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

/**
 * The plans that can be assigned (not archived).
 * shortcut(UI-021): the plan picker offers the first 100 plans (one page); upgrade to a searchable picker when there are more.
 */
export const useAssignablePlansQuery = () => usePlansQuery({ page: 1, pageSize: MAX_PAGE_SIZE })

export function usePlanQuery(planId: string, options: { refetchOnMount?: 'always' } = {}) {
  return useQuery({
    queryKey: planKeys.one(planId),
    queryFn: () => unwrap(apiClient.GET('/v1/platform/plans/{planId}', { params: { path: { planId } } })),
    ...options,
  })
}

export function useCreatePlanMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: PlanWrite; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/platform/plans', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: planKeys.all }),
  })
}

export function useUpdatePlanMutation(planId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: PlanUpdate) => unwrap(apiClient.PUT('/v1/platform/plans/{planId}', { params: { path: { planId } }, body })),
    // Not after a failure: a version conflict is resolved by the user with "Reload", never by a silent refetch.
    onSuccess: () => queryClient.invalidateQueries({ queryKey: planKeys.all }),
  })
}

export function useArchivePlanMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, version }: { id: string; version: number }) =>
      unwrap(apiClient.POST('/v1/platform/plans/{planId}/archive', { params: { path: { planId: id } }, body: { version } })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: planKeys.all }), // also after a 409: the latest version
  })
}

export function useSubscriptionQuery(companyId: string) {
  return useQuery({
    queryKey: subscriptionKeys.current(companyId),
    queryFn: () => unwrap(apiClient.GET('/v1/platform/companies/{companyId}/subscription', { params: { path: { companyId } } })),
  })
}

export function useSubscriptionEventsQuery(companyId: string, params: { page: number; pageSize: number }) {
  return useQuery({
    queryKey: subscriptionKeys.events(companyId, params),
    queryFn: () =>
      unwrap(apiClient.GET('/v1/platform/companies/{companyId}/subscription/events', { params: { path: { companyId }, query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useSubscriptionActionMutation(companyId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: SubscriptionActionRequest; idempotencyKey: string }) =>
      unwrap(
        apiClient.POST('/v1/platform/companies/{companyId}/subscription/actions', {
          params: { path: { companyId }, header: { 'Idempotency-Key': idempotencyKey } },
          body,
        }),
      ),
    onSuccess: (result) => queryClient.setQueryData(subscriptionKeys.current(companyId), result),
    // Also after a refusal (409, 422): the panel then shows what the server holds. The company status follows the
    // subscription, so the company is refetched too. Not awaited: the dialog closes at once.
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: subscriptionKeys.one(companyId) })
      void queryClient.invalidateQueries({ queryKey: companyKeys.all })
    },
  })
}
