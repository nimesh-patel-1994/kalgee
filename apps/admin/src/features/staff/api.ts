// UI-011: query keys and hooks for the staff operations.
import { keepPreviousData, useIsMutating, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import { ProblemError } from '@/api/problem'
import type { components, operations } from '@/api/schema'
import { accessKeys } from '@/features/access/api'
import { myBillingKeys } from '@/features/billing/company-api'

export type Staff = components['schemas']['Staff']
export type StaffSummary = components['schemas']['StaffSummary']
export type StaffListParams = NonNullable<operations['listStaff']['parameters']['query']>

export const staffKeys = {
  all: ['staff'] as const,
  list: (params: StaffListParams) => ['staff', 'list', params] as const,
  detail: (id: string) => ['staff', 'detail', id] as const,
}

export function useStaffListQuery(params: StaffListParams) {
  return useQuery({
    queryKey: staffKeys.list(params),
    queryFn: () => unwrap(apiClient.GET('/v1/staff', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

const getStaff = (userId: string) => unwrap(apiClient.GET('/v1/staff/{userId}', { params: { path: { userId } } }))

export function useStaffQuery(userId: string | undefined) {
  return useQuery({ queryKey: staffKeys.detail(userId ?? ''), queryFn: () => getStaff(userId ?? ''), enabled: Boolean(userId) })
}

/** Staff changes also change the user counts of roles and the staff meter of the subscription page. */
function useInvalidateStaff() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: staffKeys.all }),
      queryClient.invalidateQueries({ queryKey: accessKeys.all }),
      queryClient.invalidateQueries({ queryKey: myBillingKeys.subscription }),
    ])
}

export function useCreateStaffMutation() {
  const invalidate = useInvalidateStaff()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: components['schemas']['StaffCreate']; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/staff', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSuccess: invalidate,
  })
}

export function useUpdateStaffMutation(userId: string) {
  const invalidate = useInvalidateStaff()
  return useMutation({
    mutationFn: (body: components['schemas']['StaffUpdate']) => unwrap(apiClient.PATCH('/v1/staff/{userId}', { params: { path: { userId } }, body })),
    onSettled: invalidate, // also after a 409: the form needs the latest version
  })
}

export type StatusChange = 'activate' | 'deactivate'

const statusKey = ['staff', 'status'] as const

/** True while a status change of this person is on its way, also in a row that was re-created meanwhile. */
export const useIsChangingStatus = (userId: string) =>
  useIsMutating({ mutationKey: statusKey, predicate: (mutation) => (mutation.state.variables as { userId: string }).userId === userId }) > 0

export function useStaffStatusMutation() {
  const invalidate = useInvalidateStaff()
  return useMutation({
    mutationKey: statusKey,
    mutationFn: async ({ userId, change }: { userId: string; change: StatusChange }) => {
      // The list has no version, and sign-in attempts move it: read it now, and once more after a version conflict.
      const attempt = async () => {
        const { version } = await getStaff(userId)
        const options = { params: { path: { userId } }, body: { version } }
        return unwrap(
          change === 'activate'
            ? apiClient.POST('/v1/staff/{userId}/activate', options)
            : apiClient.POST('/v1/staff/{userId}/deactivate', options),
        )
      }
      try {
        return await attempt()
      } catch (error) {
        if (error instanceof ProblemError && error.problem.code === 'conflict-version') return attempt()
        throw error
      }
    },
    onSettled: invalidate,
  })
}
