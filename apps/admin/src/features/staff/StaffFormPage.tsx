// UI-011: add, edit or view one staff member.
import { useNavigate, useParams } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { HistoryButton } from '@/features/audit/HistoryButton'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormNotice } from '@/shared/ui/form'
import { useCreateStaffMutation, useStaffQuery, useUpdateStaffMutation } from './api'
import { StaffForm } from './StaffForm'
import { StatusAction, StatusBadge } from './StaffStatus'
import { useUnmanageableReason } from './use-manageable'

export default function StaffFormPage() {
  const { userId } = useParams()
  const navigate = useNavigate()
  const staff = useStaffQuery(userId)
  const create = useCreateStaffMutation()
  const update = useUpdateStaffMutation(userId ?? '')
  const submitNew = useCreateSubmit(create.mutate)
  const canEdit = usePermission('staff', 'edit')
  const unmanageable = useUnmanageableReason()
  const reason = staff.data && unmanageable(staff.data)
  const readOnly = Boolean(userId) && (!canEdit || Boolean(reason))
  const save = userId ? update : create
  const title = !userId ? 'Add staff' : (staff.data?.fullName ?? 'Staff member')

  const saved = (message: string) => () => {
    toast.success(message)
    void navigate('/staff')
  }

  function content() {
    if (userId && !staff.data) {
      if (!staff.isError) return <LoadingRows label="Loading staff member" />
      return <ErrorWithRetry message={`The staff member could not be loaded. ${writeMessage(problemOf(staff.error))}`} onRetry={() => void staff.refetch()} />
    }
    return (
      <>
        {canEdit && reason && <FormNotice className="mb-4">{reason}</FormNotice>}
        <StaffForm
          key={userId ?? 'new'}
          staff={staff.data}
          readOnly={readOnly}
          pending={save.isPending}
          problem={save.isError ? problemOf(save.error) : undefined}
          onSave={(values, changed, onError) => {
            const { fullName, email, mobile, roleIds, photoFileId } = values
            if (!staff.data) {
              const body = { fullName, email, roleIds, ...(mobile && { mobile }), ...(photoFileId && { photoFileId }) }
              submitNew(body, saved('Staff member added. We emailed them a link to set a password.'), onError)
              return
            }
            update.mutate(
              {
                version: staff.data.version,
                ...(changed.has('fullName') && { fullName }),
                ...(changed.has('email') && { email }),
                ...(changed.has('mobile') && { mobile: mobile || null }),
                ...(changed.has('roleIds') && { roleIds }),
                ...(changed.has('photoFileId') && { photoFileId }),
              },
              { onSuccess: saved('Changes saved.'), onError: (error) => onError(problemOf(error)) },
            )
          }}
        />
      </>
    )
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Staff', to: '/staff' }, { label: title }]}>
        {userId && staff.data && (
          <div className="flex flex-wrap items-center gap-2">
            <StatusBadge status={staff.data.status} />
            {canEdit && !reason && <StatusAction staff={staff.data} />}
            <HistoryButton entityType="user" entityId={userId} />
          </div>
        )}
      </PageHeader>
      {content()}
    </>
  )
}
