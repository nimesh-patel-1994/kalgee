import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { myBillingKeys } from '@/features/billing/company-api'
import type { components } from '@/api/schema'
import { page, roleId, salesRole, staffId, staffMember, staffPermissions } from '@/test/access-fixtures'
import { me, problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

type Staff = components['schemas']['Staff']

const canViewStaffOnly = () =>
  http.get('*/v1/me/permissions', () => HttpResponse.json(staffPermissions([{ module: 'staff', actions: ['view'] }])))

/** A small stateful staff record: deactivating changes what the list and the detail answer. */
function serveStaff(initial: Staff[] = [staffMember]) {
  const state = { items: initial, queries: [] as URLSearchParams[] }
  server.use(
    http.get('*/v1/roles', () => HttpResponse.json(page([salesRole]))),
    http.get('*/v1/staff', ({ request }) => {
      state.queries.push(new URL(request.url).searchParams)
      return HttpResponse.json(page(state.items))
    }),
    http.get('*/v1/staff/:userId', ({ params }) => HttpResponse.json(state.items.find((s) => s.id === params.userId))),
  )
  return state
}

async function fillNewStaff(email: string) {
  await userEvent.type(await screen.findByLabelText('Full name'), 'Meena Iyer')
  await userEvent.type(screen.getByLabelText('Email'), email)
  await userEvent.click(await screen.findByRole('checkbox', { name: 'Sales' }))
  await userEvent.click(screen.getByRole('button', { name: 'Add staff member' }))
}

describe('UI-T-012: StaffForm and StaffList', () => {
  beforeEach(() => {
    resetSession()
    setViewport(1280)
  })

  it('UI-T-012: an invalid email and a missing role are field errors and nothing is sent', async () => {
    serveStaff()
    let posts = 0
    server.use(http.post('*/v1/staff', () => (posts++, HttpResponse.json(staffMember, { status: 201 }))))
    renderApp('/staff/new')
    await userEvent.type(await screen.findByLabelText('Full name'), 'Meena Iyer')
    await userEvent.type(screen.getByLabelText('Email'), 'meena@')
    await userEvent.type(screen.getByLabelText('Mobile number'), '12345')
    await userEvent.click(screen.getByRole('button', { name: 'Add staff member' }))
    expect(await screen.findByText('Enter a valid email address.')).toBeInTheDocument()
    expect(screen.getByText('Enter a 10-digit mobile number.')).toBeInTheDocument()
    expect(screen.getByText('Choose at least one role.')).toBeInTheDocument()
    expect(screen.getByLabelText('Email')).toHaveAttribute('aria-invalid', 'true')
    expect(posts).toBe(0)
  })

  it('UI-T-012: 409 email-taken is shown on the email field', async () => {
    serveStaff()
    const sent: unknown[] = []
    server.use(
      http.post('*/v1/staff', async ({ request }) => {
        sent.push(await request.json())
        return problem(409, 'email-taken', 'Taken')
      }),
    )
    renderApp('/staff/new')
    await fillNewStaff('meena@example.test')
    expect(await screen.findByText('This email address is already used by another user.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByLabelText('Email')).toHaveFocus())
    expect(sent).toEqual([{ fullName: 'Meena Iyer', email: 'meena@example.test', roleIds: [salesRole.id] }])
  })

  it('creates a staff member and returns to the list', async () => {
    serveStaff()
    server.use(http.post('*/v1/staff', () => HttpResponse.json(staffMember, { status: 201 })))
    const { router } = renderApp('/staff/new')
    await fillNewStaff('meena@example.test')
    expect(await screen.findByText('Staff member added. We emailed them a link to set a password.')).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/staff')
  })

  it('UI-043: adding a staff member marks the staff meter of the subscription page stale', async () => {
    serveStaff()
    server.use(http.post('*/v1/staff', () => HttpResponse.json(staffMember, { status: 201 })))
    const { queryClient } = renderApp('/staff/new')
    queryClient.setQueryData(myBillingKeys.subscription, {})
    await fillNewStaff('meena@example.test')
    await waitFor(() => expect(queryClient.getQueryState(myBillingKeys.subscription)?.isInvalidated).toBe(true))
  })

  it.each([true, false])('UI-T-012: the empty list offers "Add staff" only with staff:create (%s)', async (permitted) => {
    serveStaff([])
    if (!permitted) server.use(canViewStaffOnly())
    renderApp('/staff')
    expect(await screen.findByText('No staff yet.')).toBeInTheDocument()
    expect(screen.queryAllByRole('link', { name: 'Add staff' })).toHaveLength(permitted ? 1 : 0)
  })

  it('UI-T-012: deactivate asks first, reads the version, retries once after a version conflict and shows Inactive', async () => {
    const state = serveStaff()
    const sent: unknown[] = []
    server.use(
      http.post('*/v1/staff/:userId/deactivate', async ({ request }) => {
        sent.push(await request.json())
        if (sent.length === 1) {
          state.items = [{ ...staffMember, version: 6 }] // a sign-in attempt moved the version
          return problem(409, 'conflict-version', 'Changed')
        }
        state.items = [{ ...staffMember, version: 7, status: 'inactive' }]
        return HttpResponse.json(state.items[0])
      }),
    )
    renderApp('/staff')
    await userEvent.click(await screen.findByRole('button', { name: 'Deactivate Ravi Kumar' }))
    const dialog = await screen.findByRole('alertdialog', { name: 'Deactivate Ravi Kumar?' })
    expect(sent).toHaveLength(0)
    await userEvent.click(within(dialog).getByRole('button', { name: 'Deactivate staff member' }))
    expect(await within(await screen.findByRole('table', { name: 'Staff' })).findByText('Inactive')).toBeInTheDocument()
    expect(sent).toEqual([{ version: 5 }, { version: 6 }])
    expect(screen.getByRole('button', { name: 'Activate Ravi Kumar' })).toBeInTheDocument()
  })

  it('sends search, status and sort to the server, shows invited users and the no-match text', async () => {
    const state = serveStaff([{ ...staffMember, status: 'invited' }])
    renderApp('/staff')
    expect(await screen.findByText('Invitation sent')).toBeInTheDocument()
    expect(Object.fromEntries(state.queries[0])).toEqual({ page: '1', pageSize: '25', sort: 'fullName' })

    await userEvent.click(screen.getByRole('button', { name: 'Name' }))
    await waitFor(() => expect(state.queries.at(-1)?.get('sort')).toBe('-fullName'))
    await userEvent.click(screen.getByRole('combobox', { name: 'Status' }))
    await userEvent.click(await screen.findByRole('option', { name: 'Inactive' }))
    await waitFor(() => expect(state.queries.at(-1)?.get('status')).toBe('inactive'))
    state.items = []
    await userEvent.type(screen.getByRole('searchbox', { name: 'Search' }), 'zz')
    expect(await screen.findByText('No staff match these filters.')).toBeInTheDocument()
    expect(state.queries.at(-1)?.get('q')).toBe('zz')
  })

  it('pages on the server', async () => {
    const pages: (string | null)[] = []
    serveStaff()
    server.use(
      http.get('*/v1/staff', ({ request }) => {
        pages.push(new URL(request.url).searchParams.get('page'))
        return HttpResponse.json({ ...page([staffMember]), totalCount: 30, hasNextPage: true })
      }),
    )
    renderApp('/staff')
    await userEvent.click(await screen.findByRole('button', { name: 'Next' }))
    expect(await screen.findByText('Page 2 of 2 (30 in total)')).toBeInTheDocument()
    await waitFor(() => expect(pages).toEqual(['1', '2']))
  })

  it('shows an error with Retry when the list fails', async () => {
    serveStaff()
    server.use(http.get('*/v1/staff', () => problem(500, 'internal-error', 'Internal error'), { once: true }))
    renderApp('/staff')
    expect(await screen.findByRole('alert')).toHaveTextContent('The staff list could not be loaded.')
    await userEvent.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByRole('link', { name: 'Ravi Kumar' })).toBeInTheDocument()
  })

  it('edits only the changed fields, and removes the mobile with null', async () => {
    serveStaff()
    const sent: unknown[] = []
    server.use(http.patch('*/v1/staff/:userId', async ({ request }) => (sent.push(await request.json()), HttpResponse.json(staffMember))))
    renderApp(`/staff/${staffMember.id}`)
    await userEvent.clear(await screen.findByLabelText('Mobile number'))
    await userEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    expect(await screen.findByText('Changes saved.')).toBeInTheDocument()
    expect(sent).toEqual([{ version: 5, mobile: null }])
  })

  it('does not offer to manage your own account', async () => {
    serveStaff([{ ...staffMember, id: me.id, fullName: me.fullName }])
    renderApp(`/staff/${me.id}`)
    expect(await screen.findByText("You can't manage your own account here.")).toBeInTheDocument()
    expect(screen.getByLabelText('Full name')).toBeDisabled()
    expect(screen.queryByRole('button', { name: /Deactivate/ })).not.toBeInTheDocument()
  })

  it('a staff caller cannot assign a role, or manage a holder of a role, beyond their own permissions', async () => {
    const manager = { ...salesRole, id: roleId(2), name: 'Manager', permissions: [{ module: 'products', actions: ['view' as const, 'delete' as const] }] }
    const boss: Staff = { ...staffMember, id: staffId(2), fullName: 'Boss Lady', roles: [{ id: manager.id, name: manager.name }] }
    serveStaff([staffMember, boss])
    server.use(
      http.get('*/v1/me/permissions', () =>
        HttpResponse.json(
          staffPermissions([
            { module: 'staff', actions: ['view', 'create', 'edit'] },
            { module: 'roles', actions: ['view'] },
            { module: 'products', actions: ['view'] },
          ]),
        ),
      ),
      http.get('*/v1/roles', () => HttpResponse.json(page([salesRole, manager]))),
      http.get('*/v1/roles/:roleId', ({ params }) => HttpResponse.json(params.roleId === manager.id ? manager : salesRole)),
    )
    const { router } = renderApp('/staff')
    await screen.findByRole('link', { name: 'Boss Lady' })
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Deactivate Boss Lady' })).not.toBeInTheDocument())
    expect(screen.getByRole('button', { name: 'Deactivate Ravi Kumar' })).toBeInTheDocument()

    await router.navigate('/staff/new')
    expect(await screen.findByRole('checkbox', { name: 'Manager' })).toBeDisabled()
    expect(screen.getByRole('checkbox', { name: 'Sales' })).toBeEnabled()
  })
})
