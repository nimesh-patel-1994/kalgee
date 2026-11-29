// UI-011: status badge and the activate / deactivate action with its confirmation.
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { ConfirmButton } from '@/shared/confirm-button'
import { Badge } from '@/shared/ui/badge'
import { useIsChangingStatus, useStaffStatusMutation, type StaffSummary } from './api'

// One mapping of status words and colours (DES-041); the text carries the meaning, not the colour.
const BADGES = {
  invited: { label: 'Invited', variant: 'outline' },
  active: { label: 'Active', variant: 'default' },
  inactive: { label: 'Inactive', variant: 'secondary' },
} as const

export function StatusBadge({ status }: { status: StaffSummary['status'] }) {
  return (
    <span className="flex items-center gap-2">
      <Badge variant={BADGES[status].variant}>{BADGES[status].label}</Badge>
      {status === 'invited' && <span className="text-sm text-muted-foreground">Invitation sent</span>}
    </span>
  )
}

export function StatusAction({ staff }: { staff: Pick<StaffSummary, 'id' | 'fullName' | 'status'> }) {
  const mutation = useStaffStatusMutation()
  const changing = useIsChangingStatus(staff.id)
  const activate = staff.status === 'inactive'
  const verb = activate ? 'Activate' : 'Deactivate'
  return (
    <ConfirmButton
      label={verb}
      accessibleLabel={`${verb} ${staff.fullName}`}
      title={`${verb} ${staff.fullName}?`}
      description={activate ? 'They can sign in again.' : 'They are signed out everywhere and cannot sign in until you activate them.'}
      confirmLabel={`${verb} staff member`}
      destructive={!activate}
      disabled={changing}
      // A promise, not the callbacks of `mutate`: the list refetch re-creates this row before the answer is handled,
      // and the callbacks of an unmounted component never run.
      onConfirm={() =>
        void mutation.mutateAsync({ userId: staff.id, change: activate ? 'activate' : 'deactivate' }).then(
          () => toast.success(`${staff.fullName} was ${activate ? 'activated' : 'deactivated'}.`),
          (error: unknown) => toast.error(writeMessage(problemOf(error))),
        )
      }
    />
  )
}
