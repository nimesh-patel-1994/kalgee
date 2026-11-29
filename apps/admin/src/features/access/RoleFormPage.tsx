// UI-010: new, edit or view one staff role.
import { useNavigate, useParams } from 'react-router'
import { toast } from 'sonner'
import { HistoryButton } from '@/features/audit/HistoryButton'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useCreateRoleMutation, useModulesQuery, useMyPermissionsQuery, useRoleQuery, useUpdateRoleMutation } from './api'
import { toGrants } from './grants'
import { writeMessage } from './messages'
import { usePermission } from './permissions'
import { RoleForm } from './RoleForm'
import { useCreateSubmit } from './use-create-submit'

export default function RoleFormPage() {
  const { roleId } = useParams()
  const navigate = useNavigate()
  const role = useRoleQuery(roleId)
  const modules = useModulesQuery()
  const mine = useMyPermissionsQuery()
  const create = useCreateRoleMutation()
  const update = useUpdateRoleMutation(roleId ?? '')
  const submitNew = useCreateSubmit(create.mutate)
  const canEdit = usePermission('roles', 'edit')
  const save = roleId ? update : create
  const title = !roleId ? 'Add role' : (role.data?.name ?? 'Role')
  // A failed background refetch keeps the loaded form (and what the user typed).
  const failed = [role, modules, mine].find((query) => query.isError && !query.data)

  const saved = () => {
    toast.success('Role saved.')
    void navigate('/roles')
  }

  function content() {
    if (failed) {
      return <ErrorWithRetry message={`The role could not be loaded. ${writeMessage(problemOf(failed.error))}`} onRetry={() => void failed.refetch()} />
    }
    if (!modules.data || !mine.data || (roleId && !role.data)) return <LoadingRows label="Loading role" />
    return (
      <RoleForm
        key={roleId ?? 'new'}
        role={role.data}
        modules={modules.data.items}
        grantable={toGrants(mine.data.permissions)}
        readOnly={Boolean(roleId) && !canEdit}
        pending={save.isPending}
        problem={save.isError ? problemOf(save.error) : undefined}
        backTo="/roles"
        onSave={(body, onError) => {
          if (role.data) {
            update.mutate({ ...body, version: role.data.version }, { onSuccess: saved, onError: (error) => onError(problemOf(error)) })
          } else submitNew(body, saved, onError)
        }}
      />
    )
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Roles', to: '/roles' }, { label: title }]}>
        {roleId && role.data && <HistoryButton entityType="role" entityId={roleId} />}
      </PageHeader>
      {content()}
    </>
  )
}
