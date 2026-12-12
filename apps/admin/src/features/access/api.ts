// UI-009, UI-010: query keys and hooks for the permissions, module and staff-role operations.
import { keepPreviousData, useMutation, useQueries, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { useSession } from '@/features/auth/api'
import { MAX_PAGE_SIZE } from '@/shared/paging'
import { toGrants } from './grants'

export type Role = components['schemas']['Role']
export type RoleSummary = components['schemas']['RoleSummary']
export type RoleWrite = components['schemas']['RoleWrite']
export type Module = components['schemas']['Module']
export type MyPermissions = components['schemas']['MyPermissions']

export const accessKeys = {
  all: ['access'] as const,
  permissions: ['access', 'permissions'] as const,
  modules: ['access', 'modules'] as const,
  roleLists: ['access', 'roles', 'list'] as const,
  roleList: (params: object) => ['access', 'roles', 'list', params] as const,
  role: (id: string) => ['access', 'roles', 'detail', id] as const,
}

export function useMyPermissionsQuery({ retryOnMount = true }: { retryOnMount?: boolean } = {}) {
  const { status } = useSession()
  return useQuery({
    queryKey: accessKeys.permissions,
    queryFn: () => unwrap(apiClient.GET('/v1/me/permissions')),
    enabled: status === 'authenticated',
    retryOnMount,
  })
}

export function useModulesQuery() {
  return useQuery({
    queryKey: accessKeys.modules,
    queryFn: () => unwrap(apiClient.GET('/v1/modules', { params: { query: { page: 1, pageSize: MAX_PAGE_SIZE } } })),
  })
}

export function useRolesQuery(params: { page: number; pageSize: number }, enabled = true) {
  return useQuery({
    queryKey: accessKeys.roleList(params),
    queryFn: () => unwrap(apiClient.GET('/v1/roles', { params: { query: params } })),
    placeholderData: keepPreviousData,
    enabled,
  })
}

/**
 * shortcut(UI-011): role pickers and filters offer the first 100 roles (one page); upgrade to a searchable picker
 * when a company can have more than 100 staff roles.
 */
export const useRoleOptionsQuery = (enabled: boolean) => useRolesQuery({ page: 1, pageSize: MAX_PAGE_SIZE }, enabled)

const roleDetail = (roleId: string) => ({
  queryKey: accessKeys.role(roleId),
  queryFn: () => unwrap(apiClient.GET('/v1/roles/{roleId}', { params: { path: { roleId } } })),
})

export const useRoleQuery = (roleId: string | undefined) => useQuery({ ...roleDetail(roleId ?? ''), enabled: Boolean(roleId) })

/**
 * Grant ceiling for a caller who is not the Company Admin: the ids of roles holding a permission the caller lacks.
 * They cannot be assigned, and their holders cannot be managed (the server enforces both).
 * shortcut(UI-011): reads every role one by one (at most 100, cached); upgrade when the API returns an `assignable`
 * flag on the role list.
 */
export function useRestrictedRoleIds(): ReadonlySet<string> {
  const mine = useMyPermissionsQuery().data
  const limited = mine?.roleKind === 'staff' && mine.permissions.some((p) => p.module === 'roles' && p.actions.includes('view'))
  const list = useRoleOptionsQuery(limited)
  const details = useQueries({ queries: (limited ? (list.data?.items ?? []) : []).map((role) => roleDetail(role.id)) })
  if (!mine || !limited) return new Set()
  const held = toGrants(mine.permissions)
  return new Set(details.flatMap(({ data }) => (data && [...toGrants(data.permissions)].some((grant) => !held.has(grant)) ? [data.id] : [])))
}

/** A role change can change the caller's own permissions and the user counts: refetch everything under `access`. */
function useInvalidateAccess() {
  const queryClient = useQueryClient()
  return () => queryClient.invalidateQueries({ queryKey: accessKeys.all })
}

export function useCreateRoleMutation() {
  const invalidate = useInvalidateAccess()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: RoleWrite; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/roles', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSettled: invalidate, // also after a failure: a 422 needs the latest own permissions
  })
}

export function useUpdateRoleMutation(roleId: string) {
  const invalidate = useInvalidateAccess()
  return useMutation({
    mutationFn: (body: RoleWrite & { version: number }) => unwrap(apiClient.PUT('/v1/roles/{roleId}', { params: { path: { roleId } }, body })),
    onSettled: invalidate, // also after a failure: a 409 needs the latest version
  })
}

export function useDeleteRoleMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (roleId: string) => unwrap(apiClient.DELETE('/v1/roles/{roleId}', { params: { path: { roleId } } })),
    // Only the lists: refetching the deleted role would answer 404.
    onSettled: () => queryClient.invalidateQueries({ queryKey: accessKeys.roleLists }),
  })
}
