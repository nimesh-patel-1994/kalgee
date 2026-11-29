import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { modules, page, salesRole, staffMember, staffPermissions, superAdminPermissions } from '@/test/access-fixtures'
import { me, problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const permissions = (body: object) => http.get('*/v1/me/permissions', () => HttpResponse.json(body))
const mainMenu = () => screen.getByRole('navigation', { name: 'Main' })

describe('UI-T-010: permission-filtered menu and guards', () => {
  beforeEach(() => {
    resetSession()
    setViewport(1280)
    server.use(
      permissions(staffPermissions([{ module: 'staff', actions: ['view'] }])),
      http.get('*/v1/me', () => HttpResponse.json({ ...me, roleKind: 'staff' })),
      http.get('*/v1/staff', () => HttpResponse.json(page([staffMember]))),
      http.get('*/v1/staff/:userId', () => HttpResponse.json(staffMember)),
    )
  })

  it('UI-T-010: with staff:view only, Staff is in the menu, Roles is not, and every create, edit and deactivate control is hidden', async () => {
    renderApp('/staff')
    expect(await screen.findByRole('link', { name: 'Ravi Kumar' })).toBeInTheDocument()
    const menu = mainMenu()
    expect(within(menu).getByRole('link', { name: 'Staff' })).toBeInTheDocument()
    expect(within(menu).queryByRole('link', { name: 'Roles' })).not.toBeInTheDocument()
    expect(within(menu).queryByRole('link', { name: 'Company Admin roles' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Add staff' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: /^Edit/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^(Deactivate|Activate)/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('combobox', { name: 'Role' })).not.toBeInTheDocument()
  })

  it('UI-T-010: the detail page is read-only without staff:edit and has no History button without audit:view', async () => {
    renderApp(`/staff/${staffMember.id}`)
    expect(await screen.findByLabelText('Full name')).toBeDisabled()
    expect(screen.queryByRole('button', { name: 'Save changes' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Deactivate/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'History' })).not.toBeInTheDocument()
    expect(screen.getByText(/Sales\. You need permission to view roles/)).toBeInTheDocument()
  })

  it.each(['/roles', '/roles/new', `/roles/${salesRole.id}`, '/staff/new', '/platform/admin-roles'])('UI-T-010: %s shows the 403 page', async (path) => {
    renderApp(path)
    expect(await screen.findByText("You don't have access to this page.")).toBeInTheDocument()
  })

  it('shows the Super Admin the platform entry only, and the company pages as denied', async () => {
    server.use(
      permissions(superAdminPermissions),
      http.get('*/v1/me', () => HttpResponse.json({ ...me, roleKind: 'super_admin', company: null })),
    )
    renderApp('/staff')
    expect(await screen.findByText("You don't have access to this page.")).toBeInTheDocument()
    const menu = mainMenu()
    expect(await within(menu).findByRole('link', { name: 'Company Admin roles' })).toBeInTheDocument()
    expect(within(menu).queryByRole('link', { name: 'Staff' })).not.toBeInTheDocument()
  })

  it('shows a menu skeleton while loading, then only Dashboard and Profile with an alert when it fails, and recovers on Retry', async () => {
    let release: () => void = () => {}
    const gate = new Promise<void>((resolve) => (release = resolve))
    server.use(
      http.get('*/v1/me/permissions', async () => {
        await gate
        return problem(500, 'internal-error', 'Internal error')
      }),
    )
    renderApp('/')
    expect(await screen.findByRole('status', { name: 'Loading menu' })).toBeInTheDocument()
    release()
    expect(await screen.findByText('The menu could not be loaded.')).toBeInTheDocument()
    expect(within(mainMenu()).getAllByRole('link').map((link) => link.textContent)).toEqual(['Dashboard', 'Profile'])

    server.use(permissions(staffPermissions([{ module: 'roles', actions: ['view'] }])), http.get('*/v1/modules', () => HttpResponse.json(page(modules))))
    await userEvent.click(within(mainMenu()).getByRole('button', { name: 'Retry' }))
    expect(await within(mainMenu()).findByRole('link', { name: 'Roles' })).toBeInTheDocument()
  })
})
