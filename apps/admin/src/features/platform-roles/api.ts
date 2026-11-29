// UI-014: query keys and hooks for the Company Admin roles (Super Admin).
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { RoleWrite } from '@/features/access/api'

export const adminRoleKeys = {
  all: ['admin-roles'] as const,
  lists: ['admin-roles', 'list'] as const,
  list: (params: object) => ['admin-roles', 'list', params] as const,
  detail: (id: string) => ['admin-roles', 'detail', id] as const,
}

export function useAdminRolesQuery(params: { page: number; pageSize: number }) {
  return useQuery({
    queryKey: adminRoleKeys.list(params),
    queryFn: () => unwrap(apiClient.GET('/v1/platform/admin-roles', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useAdminRoleQuery(roleId: string | undefined) {
  return useQuery({
    queryKey: adminRoleKeys.detail(roleId ?? ''),
    queryFn: () => unwrap(apiClient.GET('/v1/platform/admin-roles/{roleId}', { params: { path: { roleId: roleId ?? '' } } })),
    enabled: Boolean(roleId),
  })
}

export function useCreateAdminRoleMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: RoleWrite; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/platform/admin-roles', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: adminRoleKeys.all }),
  })
}

export function useUpdateAdminRoleMutation(roleId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: RoleWrite & { version: number }) =>
      unwrap(apiClient.PUT('/v1/platform/admin-roles/{roleId}', { params: { path: { roleId } }, body })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: adminRoleKeys.all }),
  })
}

export function useDeleteAdminRoleMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (roleId: string) => unwrap(apiClient.DELETE('/v1/platform/admin-roles/{roleId}', { params: { path: { roleId } } })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: adminRoleKeys.lists }),
  })
}
