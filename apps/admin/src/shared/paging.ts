// UI-002: binds TanStack Table pagination and sorting state to the contract's `page`, `pageSize` (max 100) and `sort`.
import type { PaginationState, SortingState } from '@tanstack/react-table'

export const MAX_PAGE_SIZE = 100
/** Page sizes of the list screens (DES-040); the first is the default. */
export const PAGE_SIZES = [25, 50, 100]
export const FIRST_PAGE = { pageIndex: 0, pageSize: 25 }

/** Every page of a list whose screen needs the whole of it (a tree, or a lookup by another field). */
export async function fetchAllPages<T>(fetchPage: (params: { page: number; pageSize: number }) => Promise<{ items: T[]; hasNextPage: boolean }>) {
  const items: T[] = []
  for (let page = 1; ; page++) {
    const result = await fetchPage({ page, pageSize: MAX_PAGE_SIZE })
    items.push(...result.items)
    if (!result.hasNextPage) return items
  }
}

export function toPageParams(pagination: PaginationState, sorting: SortingState = []) {
  const first = sorting[0]
  return {
    page: Math.max(1, pagination.pageIndex + 1),
    pageSize: Math.min(MAX_PAGE_SIZE, Math.max(1, pagination.pageSize)),
    ...(first ? { sort: first.desc ? `-${first.id}` : first.id } : {}),
  }
}
