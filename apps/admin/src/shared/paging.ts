// UI-002: binds TanStack Table pagination and sorting state to the contract's `page`, `pageSize` (max 100) and `sort`.
import type { PaginationState, SortingState } from '@tanstack/react-table'

export const MAX_PAGE_SIZE = 100

export function toPageParams(pagination: PaginationState, sorting: SortingState = []) {
  const first = sorting[0]
  return {
    page: Math.max(1, pagination.pageIndex + 1),
    pageSize: Math.min(MAX_PAGE_SIZE, Math.max(1, pagination.pageSize)),
    ...(first ? { sort: first.desc ? `-${first.id}` : first.id } : {}),
  }
}
