// UI-014: new or edit one Company Admin role; the system role is read-only. No grant ceiling (the Super Admin holds all).
import { useNavigate, useParams } from 'react-router'
import { toast } from 'sonner'
import type { AppProblem } from '@/api/problem'
import { useModulesQuery } from '@/features/access/api'
import { writeMessage } from '@/features/access/messages'
import { RoleForm } from '@/features/access/RoleForm'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormNotice } from '@/shared/ui/form'
import { useAdminRoleQuery, useCreateAdminRoleMutation, useUpdateAdminRoleMutation } from './api'

const SYSTEM_MESSAGE = 'The system role cannot be changed or deleted.'

const withSystemText = (problem: AppProblem) => (problem.code === 'system-role' ? { ...problem, detail: SYSTEM_MESSAGE } : problem)

export default function AdminRoleFormPage() {
  const { roleId } = useParams()
  const navigate = useNavigate()
  const role = useAdminRoleQuery(roleId)
  const modules = useModulesQuery()
  const create = useCreateAdminRoleMutation()
  const update = useUpdateAdminRoleMutation(roleId ?? '')
  const submitNew = useCreateSubmit(create.mutate)
  const save = roleId ? update : create
  const title = !roleId ? 'Add Company Admin role' : (role.data?.name ?? 'Company Admin role')
  const failed = [role, modules].find((query) => query.isError && !query.data)

  const saved = () => {
    toast.success('Role saved.')
    void navigate('/platform/admin-roles')
  }

  function content() {
    if (failed) {
      return <ErrorWithRetry message={`The role could not be loaded. ${writeMessage(problemOf(failed.error))}`} onRetry={() => void failed.refetch()} />
    }
    if (!modules.data || (roleId && !role.data)) return <LoadingRows label="Loading role" />
    return (
      <>
        {role.data?.isSystem && <FormNotice className="mb-4">{SYSTEM_MESSAGE}</FormNotice>}
        <RoleForm
          key={roleId ?? 'new'}
          role={role.data}
          modules={modules.data.items}
          readOnly={role.data?.isSystem}
          pending={save.isPending}
          problem={save.isError ? withSystemText(problemOf(save.error)) : undefined}
          backTo="/platform/admin-roles"
          onSave={(body, onError) => {
            if (role.data) {
              update.mutate({ ...body, version: role.data.version }, { onSuccess: saved, onError: (error) => onError(problemOf(error)) })
            } else submitNew(body, saved, onError)
          }}
        />
      </>
    )
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Company Admin roles', to: '/platform/admin-roles' }, { label: title }]} />
      {content()}
    </>
  )
}
