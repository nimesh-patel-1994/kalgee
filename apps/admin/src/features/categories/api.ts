// UI-028: global categories and the compliance profiles they point to (Super Admin).
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { fetchAllPages, MAX_PAGE_SIZE } from '@/shared/paging'

export type Category = components['schemas']['GlobalCategory']
export type CategoryWrite = components['schemas']['GlobalCategoryWrite']
export type ComplianceProfile = components['schemas']['ComplianceProfile']

const key = ['global-categories'] as const

/** Both levels, every page: the screen draws the tree. */
export function useCategoriesQuery() {
  return useQuery({
    queryKey: key,
    queryFn: () => fetchAllPages((query) => unwrap(apiClient.GET('/v1/platform/global-categories', { params: { query } }))),
  })
}

export function useProfilesQuery() {
  return useQuery({
    queryKey: ['compliance-profiles'],
    queryFn: () => unwrap(apiClient.GET('/v1/platform/compliance-profiles', { params: { query: { page: 1, pageSize: MAX_PAGE_SIZE } } })),
    staleTime: Infinity,
  })
}

export function useCreateCategoryMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: CategoryWrite; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/platform/global-categories', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: key }),
  })
}

export function useUpdateCategoryMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: components['schemas']['GlobalCategoryUpdate'] }) =>
      unwrap(apiClient.PUT('/v1/platform/global-categories/{categoryId}', { params: { path: { categoryId: id } }, body })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: key }),
  })
}

export function useDeleteCategoryMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (categoryId: string) =>
      unwrap(apiClient.DELETE('/v1/platform/global-categories/{categoryId}', { params: { path: { categoryId } } })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: key }),
  })
}
