// UI-010: staff roles of the company.
import { useState } from 'react'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { useDeleteRoleMutation, useRolesQuery } from './api'
import { usePermission } from './permissions'
import { RoleList } from './RoleList'

export default function RolesPage() {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useRolesQuery(toPageParams(pagination))
  const remove = useDeleteRoleMutation()
  const can = { create: usePermission('roles', 'create'), edit: usePermission('roles', 'edit'), delete: usePermission('roles', 'delete') }

  return (
    <RoleList
      title="Roles"
      basePath="/roles"
      list={list}
      pagination={pagination}
      onPaginationChange={setPagination}
      remove={remove}
      can={can}
      inUseMessage={(role) => (role.userCount > 0 ? `Remove this role from ${role.userCount} staff first.` : 'Remove this role from the staff who have it first.')}
    />
  )
}
