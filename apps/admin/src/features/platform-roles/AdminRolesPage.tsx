// UI-014: Company Admin roles (Super Admin).
import { useState } from 'react'
import { RoleList } from '@/features/access/RoleList'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { useAdminRolesQuery, useDeleteAdminRoleMutation } from './api'

export default function AdminRolesPage() {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useAdminRolesQuery(toPageParams(pagination))
  const remove = useDeleteAdminRoleMutation()

  return (
    <RoleList
      title="Company Admin roles"
      basePath="/platform/admin-roles"
      list={list}
      pagination={pagination}
      onPaginationChange={setPagination}
      remove={remove}
      can={{ create: true, edit: true, delete: true }}
      inUseMessage={() => 'This role is assigned to a Company Admin. Give them another role first.'}
    />
  )
}
