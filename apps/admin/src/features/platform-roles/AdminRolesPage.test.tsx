import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { modules, page, roleId, superAdminPermissions, systemAdminRole } from '@/test/access-fixtures'
import { me, problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const basic = { ...systemAdminRole, id: roleId(11), name: 'Basic admin', isSystem: false, userCount: 1, version: 2 }

describe('UI-T-015: AdminRolesPage', () => {
  beforeEach(() => {
    resetSession()
    setViewport(1280)
    server.use(
      http.get('*/v1/me', () => HttpResponse.json({ ...me, roleKind: 'super_admin', company: null })),
      http.get('*/v1/me/permissions', () => HttpResponse.json(superAdminPermissions)),
      http.get('*/v1/modules', () => HttpResponse.json(page(modules))),
      http.get('*/v1/platform/admin-roles', () => HttpResponse.json(page([systemAdminRole, basic]))),
      http.get('*/v1/platform/admin-roles/:roleId', ({ params }) => HttpResponse.json(params.roleId === basic.id ? basic : systemAdminRole)),
    )
  })

  it('UI-T-015: the system role has no edit or delete in the list and opens read-only', async () => {
    renderApp('/platform/admin-roles')
    const link = await screen.findByRole('link', { name: systemAdminRole.name })
    const row = link.closest('tr') as HTMLElement
    expect(within(row).getByText('System role')).toBeInTheDocument()
    expect(within(row).queryByRole('button')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Delete Basic admin' })).toBeInTheDocument()

    await userEvent.click(link)
    expect(await screen.findByText('The system role cannot be changed or deleted.')).toBeInTheDocument()
    expect(screen.getByLabelText('Name')).toHaveAttribute('readonly')
    expect(screen.getByRole('checkbox', { name: 'Products: Export' })).toHaveAttribute('aria-disabled', 'true')
    expect(screen.queryByRole('button', { name: 'Save role' })).not.toBeInTheDocument()
  })

  it('UI-T-015: 409 role-in-use shows the message', async () => {
    server.use(http.delete('*/v1/platform/admin-roles/:roleId', () => problem(409, 'role-in-use', 'In use')))
    renderApp('/platform/admin-roles')
    await userEvent.click(await screen.findByRole('button', { name: 'Delete Basic admin' }))
    await userEvent.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Delete role' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('This role is assigned to a Company Admin.')
  })

  it('explains the 409 system-role of a save', async () => {
    server.use(http.put('*/v1/platform/admin-roles/:roleId', () => problem(409, 'system-role', 'System role')))
    renderApp(`/platform/admin-roles/${basic.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Save role' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('The system role cannot be changed or deleted.')
  })

  it('creates a role with any permission (no ceiling)', async () => {
    const sent: unknown[] = []
    server.use(http.post('*/v1/platform/admin-roles', async ({ request }) => (sent.push(await request.json()), HttpResponse.json(basic, { status: 201 }))))
    const { router } = renderApp('/platform/admin-roles/new')
    await userEvent.type(await screen.findByLabelText('Name'), 'Exporter')
    await userEvent.click(screen.getByRole('checkbox', { name: 'Products: Export' }))
    await userEvent.click(screen.getByRole('button', { name: 'Save role' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/platform/admin-roles'))
    expect(sent).toEqual([{ name: 'Exporter', description: null, permissions: [{ module: 'products', actions: ['view', 'export'] }] }])
  })
})
