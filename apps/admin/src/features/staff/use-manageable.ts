// Who the signed-in user may manage: never themselves, and a caller who is not the Company Admin only staff within
// their own permissions. UX only: the API enforces both (SEC-UI-003).
import { useRestrictedRoleIds } from '@/features/access/api'
import { useMeQuery } from '@/features/auth/api'
import type { StaffSummary } from './api'

export function useUnmanageableReason() {
  const myId = useMeQuery().data?.id
  const restricted = useRestrictedRoleIds()
  return (staff: Pick<StaffSummary, 'id' | 'roles'>) => {
    if (staff.id === myId) return "You can't manage your own account here."
    if (staff.roles.some((role) => role.id && restricted.has(role.id))) {
      return "This staff member has permissions you don't have, so you can't manage them."
    }
    return undefined
  }
}
