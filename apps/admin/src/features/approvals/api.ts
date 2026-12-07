// UI-048: the approval inbox of the Company Admin (TS-017 MS-1.4 step 6).
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'

type Schemas = components['schemas']
export type ApprovalRequest = Schemas['ApprovalRequest']
export type ApprovalStatus = 'pending' | 'approved' | 'rejected' | 'failed' | 'all'

export interface ApprovalListParams {
  page: number
  pageSize: number
  status: ApprovalStatus
}

const approvalKeys = {
  all: ['approvals'] as const,
  list: (params: ApprovalListParams) => ['approvals', 'list', params] as const,
}

export function useApprovalsQuery(params: ApprovalListParams, enabled = true) {
  return useQuery({
    enabled,
    queryKey: approvalKeys.list(params),
    queryFn: () => unwrap(apiClient.GET('/v1/approvals', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

/** The number of pending requests, for the menu entry. */
export const usePendingCount = () => useApprovalsQuery({ page: 1, pageSize: 1, status: 'pending' }).data?.pendingCount

/** The decision of one request; `approvalId` is part of the keyed body, so each request gets its own key. */
export interface Decision {
  approvalId: string
  version: number
  note?: string
}

function useDecisionMutation<Variables>(mutationFn: (variables: Variables) => Promise<ApprovalRequest>) {
  const queryClient = useQueryClient()
  // A decision, whatever its outcome, re-reads the inbox and the stock it may have changed.
  return useMutation({
    mutationFn,
    onSettled: () => Promise.all([queryClient.invalidateQueries({ queryKey: approvalKeys.all }), queryClient.invalidateQueries({ queryKey: ['stock'] })]),
  })
}

export const useApproveMutation = () =>
  useDecisionMutation(({ body: { approvalId, ...body }, idempotencyKey }: { body: Decision; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/approvals/{approvalId}/approve', { params: { path: { approvalId }, header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export const useRejectMutation = () =>
  useDecisionMutation(({ approvalId, ...body }: Decision) => unwrap(apiClient.POST('/v1/approvals/{approvalId}/reject', { params: { path: { approvalId } }, body })))
