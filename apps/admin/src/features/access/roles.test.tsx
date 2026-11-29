import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { adminPermissions, modules, page, salesRole } from '@/test/access-fixtures'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const box = (name: string) => screen.getByRole('checkbox', { name })

function serveRoles(items = [salesRole]) {
  server.use(
    http.get('*/v1/modules', () => HttpResponse.json(page(modules))),
    http.get('*/v1/roles', () => HttpResponse.json(page(items))),
    http.get('*/v1/roles/:roleId', () => HttpResponse.json(salesRole)),
  )
}

describe('UI-T-011: PermissionMatrix and the role form', () => {
  beforeEach(() => {
    resetSession()
    setViewport(1280)
    serveRoles()
  })

  it('UI-T-011: a permission the admin lacks is disabled with a tooltip, and unsupported cells are absent (AC WB-1.1.3 #2)', async () => {
    renderApp('/roles/new')
    const exportBox = await screen.findByRole('checkbox', { name: 'Products: Export' })
    expect(exportBox).toHaveAttribute('aria-disabled', 'true')
    expect(exportBox).toHaveAccessibleDescription("You can't grant a permission you don't have.")
    await userEvent.hover(exportBox.parentElement as HTMLElement)
    expect(await screen.findByRole('tooltip')).toHaveTextContent("You can't grant a permission you don't have.")
    await userEvent.click(exportBox)
    expect(exportBox).not.toBeChecked()
    expect(box('Products: View')).not.toBeChecked()
    expect(screen.queryByRole('checkbox', { name: 'Staff: Delete' })).not.toBeInTheDocument()
    expect(screen.queryByRole('checkbox', { name: 'Audit trail: Create' })).not.toBeInTheDocument()
  })

  it('UI-T-011: ticking create ticks view; unticking view clears the row', async () => {
    renderApp('/roles/new')
    await userEvent.click(await screen.findByRole('checkbox', { name: 'Products: Create' }))
    expect(box('Products: View')).toBeChecked()
    expect(box('Products: Create')).toBeChecked()
    await userEvent.click(box('Products: View'))
    expect(box('Products: Create')).not.toBeChecked()
  })

  it('moves between the cells with the arrow keys and skips absent cells', async () => {
    renderApp('/roles/new')
    ;(await screen.findByRole('checkbox', { name: 'Staff: Edit' })).focus()
    await userEvent.keyboard('{ArrowDown}')
    expect(box('Roles: Edit')).toHaveFocus()
    await userEvent.keyboard('{ArrowDown}') // audit has no "edit": on to products
    expect(box('Products: Edit')).toHaveFocus()
    await userEvent.keyboard('{ArrowRight}')
    expect(box('Products: Delete')).toHaveFocus()
    await userEvent.keyboard(' ')
    expect(box('Products: Delete')).toBeChecked()
  })

  it('UI-T-011: a 422 permission-not-grantable highlights the refused cells', async () => {
    const sent: unknown[] = []
    server.use(
      http.post('*/v1/roles', async ({ request }) => {
        sent.push(await request.json())
        return problem(422, 'permission-not-grantable', 'Not allowed', { refused: [{ module: 'products', action: 'create' }] })
      }),
    )
    renderApp('/roles/new')
    await userEvent.type(await screen.findByLabelText('Name'), 'Stock clerk')
    await userEvent.click(box('Products: Create'))
    await userEvent.click(screen.getByRole('button', { name: 'Save role' }))

    expect(await screen.findByRole('alert')).toHaveTextContent("You can't grant these permissions: Products: create.")
    expect(box('Products: Create (not allowed)')).toHaveAttribute('aria-invalid', 'true')
    expect(box('Products: View')).not.toHaveAttribute('aria-invalid')
    expect(sent).toEqual([{ name: 'Stock clerk', description: null, permissions: [{ module: 'products', actions: ['view', 'create'] }] }])
  })

  it('creates a role with an Idempotency-Key and shows a duplicate name on the field', async () => {
    const keys: (string | null)[] = []
    server.use(
      http.post('*/v1/roles', ({ request }) => {
        keys.push(request.headers.get('Idempotency-Key'))
        return keys.length === 1 ? problem(409, 'role-name-taken', 'Taken') : HttpResponse.json(salesRole, { status: 201 })
      }),
    )
    const { router } = renderApp('/roles/new')
    await userEvent.type(await screen.findByLabelText('Name'), 'Sales')
    await userEvent.click(screen.getByRole('button', { name: 'Save role' }))
    expect(await screen.findByText('A role with this name already exists.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByLabelText('Name')).toHaveFocus())

    await userEvent.type(screen.getByLabelText('Name'), ' two')
    await userEvent.click(screen.getByRole('button', { name: 'Save role' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/roles'))
    expect(keys[0]).toMatch(/^[0-9a-f-]{36}$/)
    expect(keys[1]).not.toBe(keys[0])
  })

  it('after a 409 conflict-version loads the latest role, keeps what was typed and saves with the new version', async () => {
    let version = 3
    const sent: { version: number; name: string; description: string }[] = []
    server.use(
      http.get('*/v1/roles/:roleId', () => HttpResponse.json({ ...salesRole, version, description: version === 3 ? 'Counter sales team' : 'Changed elsewhere' })),
      http.put('*/v1/roles/:roleId', async ({ request }) => {
        sent.push((await request.json()) as (typeof sent)[number])
        if (sent.length > 1) return HttpResponse.json(salesRole)
        version = 4
        return problem(409, 'conflict-version', 'Changed')
      }),
    )
    const { router } = renderApp(`/roles/${salesRole.id}`)
    await userEvent.type(await screen.findByLabelText('Name'), ' desk')
    await userEvent.click(screen.getByRole('button', { name: 'Save role' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('This record changed since you opened it.')
    await waitFor(() => expect(screen.getByLabelText('Description')).toHaveValue('Changed elsewhere'))
    expect(screen.getByLabelText('Name')).toHaveValue('Sales desk')
    await userEvent.click(screen.getByRole('button', { name: 'Save role' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/roles'))
    expect(sent.map((body) => body.version)).toEqual([3, 4])
    expect(sent[1]).toMatchObject({ name: 'Sales desk', description: 'Changed elsewhere' })
  })

  it('lists roles, asks before deleting and explains role-in-use', async () => {
    server.use(http.delete('*/v1/roles/:roleId', () => problem(409, 'role-in-use', 'In use')))
    renderApp('/roles')
    await userEvent.click(await screen.findByRole('button', { name: 'Delete Sales' }))
    await userEvent.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Delete role' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Remove this role from 2 staff first.')
    expect(screen.getByRole('link', { name: 'Sales' })).toBeInTheDocument()
  })

  it('shows the empty list with the create action only when permitted', async () => {
    serveRoles([])
    server.use(http.get('*/v1/me/permissions', () => HttpResponse.json({ ...adminPermissions, permissions: [{ module: 'roles', actions: ['view'] }] })))
    renderApp('/roles')
    expect(await screen.findByText('No roles yet.')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Add role' })).not.toBeInTheDocument()
  })

  it('shows a role read-only without roles:edit, and an error with Retry when the list fails', async () => {
    server.use(http.get('*/v1/me/permissions', () => HttpResponse.json({ ...adminPermissions, permissions: [{ module: 'roles', actions: ['view'] }] })))
    server.use(http.get('*/v1/roles', () => problem(500, 'internal-error', 'Internal error'), { once: true }))
    const { router } = renderApp('/roles')
    expect(await screen.findByRole('alert')).toHaveTextContent('The roles could not be loaded.')
    await userEvent.click(screen.getByRole('button', { name: 'Retry' }))
    await userEvent.click(await screen.findByRole('link', { name: 'Sales' }))
    expect(await screen.findByRole('checkbox', { name: 'Products: View' })).toHaveAttribute('aria-disabled', 'true')
    expect(screen.queryByRole('button', { name: 'Save role' })).not.toBeInTheDocument()
    expect(router.state.location.pathname).toBe(`/roles/${salesRole.id}`)
  })
})
