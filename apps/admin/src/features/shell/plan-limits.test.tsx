import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { adminPermissions, modules, page, superAdminPermissions } from '@/test/access-fixtures'
import { company, superAdminMe, usage } from '@/test/company-fixtures'
import { me, problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const HINT = 'Upgrade the plan to add more staff, or deactivate a staff member.'
const limitReached = () =>
  problem(422, 'plan-limit-reached', 'Plan limit reached', { limit: 'staff', used: 5, max: 5, upgradeHint: HINT, detail: 'Server text' })
const MESSAGE = `Plan limit reached (staff): 5 in use, the plan allows 5. ${HINT}`

beforeEach(() => {
  resetSession()
  setViewport(1280)
  server.use(
    http.get('*/v1/modules', () => HttpResponse.json(page(modules))),
    http.get('*/v1/roles', () => HttpResponse.json(page([{ id: 'role-1', name: 'Sales', isSystem: false, userCount: 0 }]))),
  )
})

describe('UI-T-024: plan limits, module gating and expiry', () => {
  it('UI-T-024: a 422 on createStaff shows the limit, the use and the upgrade hint (AC WB-1.2.2 #1)', async () => {
    server.use(http.post('*/v1/staff', limitReached))
    renderApp('/staff/new')
    await userEvent.type(await screen.findByLabelText('Full name'), 'Meera Nair')
    await userEvent.type(screen.getByLabelText('Email'), 'meera@example.test')
    await userEvent.click(await screen.findByRole('checkbox', { name: 'Sales' }))
    await userEvent.click(screen.getByRole('button', { name: 'Add staff member' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(MESSAGE)
    expect(screen.getByLabelText('Full name')).toHaveValue('Meera Nair')
  })

  it('UI-T-024: a refused activation shows the same message', async () => {
    const staff = { id: 'staff-1', fullName: 'Ravi Kumar', email: 'ravi@example.test', mobile: null, status: 'inactive' as const, roles: [] }
    server.use(
      http.get('*/v1/staff', () => HttpResponse.json(page([staff]))),
      http.get('*/v1/staff/staff-1', () => HttpResponse.json({ ...staff, photoFileId: null, version: 1 })),
      http.post('*/v1/staff/staff-1/activate', limitReached),
    )
    renderApp('/staff')
    await userEvent.click(await screen.findByRole('button', { name: 'Activate Ravi Kumar' }))
    await userEvent.click(screen.getByRole('button', { name: 'Activate staff member' }))
    expect(await screen.findByText(MESSAGE)).toBeInTheDocument()
  })

  it('UI-T-024: an activation cannot be sent twice while it is on its way, also after the list re-renders', async () => {
    const staff = { id: 'staff-1', fullName: 'Ravi Kumar', email: 'ravi@example.test', mobile: null, status: 'inactive' as const, roles: [] }
    let sent = 0
    let release = () => {}
    const held = new Promise<void>((resolve) => (release = resolve))
    server.use(
      http.get('*/v1/staff', () => HttpResponse.json(page([staff]))),
      http.get('*/v1/staff/staff-1', () => HttpResponse.json({ ...staff, photoFileId: null, version: 1 })),
      http.post('*/v1/staff/staff-1/activate', async () => {
        sent++
        await held
        return limitReached()
      }),
    )
    renderApp('/staff')
    await userEvent.click(await screen.findByRole('button', { name: 'Activate Ravi Kumar' }))
    await userEvent.click(screen.getByRole('button', { name: 'Activate staff member' }))
    await waitFor(() => expect(sent).toBe(1))
    await userEvent.type(screen.getByLabelText('Search'), 'Ravi')
    expect(screen.getByRole('button', { name: 'Activate Ravi Kumar' })).toBeDisabled()
    release()
    expect(await screen.findByText(MESSAGE)).toBeInTheDocument()
  })

  it('UI-T-024: the menu offers only what the permissions of the enabled modules allow', async () => {
    server.use(
      http.get('*/v1/me/permissions', () =>
        HttpResponse.json({ ...adminPermissions, permissions: adminPermissions.permissions.filter((p) => p.module !== 'roles') }),
      ),
    )
    renderApp('/roles')
    expect(await screen.findByText("You don't have access to this page.")).toBeInTheDocument()
    const menu = screen.getByRole('navigation', { name: 'Main' })
    expect(await within(menu).findByRole('link', { name: 'Staff' })).toBeInTheDocument()
    expect(within(menu).queryByRole('link', { name: 'Roles' })).not.toBeInTheDocument()
  })

  it('UI-T-024: an expired company sees the renewal banner', async () => {
    server.use(http.get('*/v1/me', () => HttpResponse.json({ ...me, company: { ...me.company, status: 'expired' } })))
    renderApp('/')
    expect(await screen.findByText(/subscription has expired\. Renew it now/)).toBeInTheDocument()
  })

  it('UI-T-024: an active company sees no banner', async () => {
    renderApp('/')
    await screen.findByRole('button', { name: 'Notifications' })
    expect(screen.queryByText(/subscription has expired/)).not.toBeInTheDocument()
  })

  it('UI-T-024: a 429 shows "Too many requests" with the wait time', async () => {
    server.use(http.get('*/v1/me/permissions', () => problem(429, 'rate-limited', 'Slow down', {}, { 'Retry-After': '30' })))
    renderApp('/staff')
    expect(await screen.findAllByText(/Too many requests\. Try again in 30 seconds\./)).not.toHaveLength(0)
  })

  it.each([
    [{ maxStaff: 2, maxProducts: 500, maxOrdersPerMonth: null }, ['2', '500', 'Unlimited']],
    [{}, ['Unlimited', 'Unlimited', 'Unlimited']],
  ])('UI-T-024: the usage card shows the plan maximums %o', async (limits, shown) => {
    server.use(
      http.get('*/v1/me', () => HttpResponse.json(superAdminMe)),
      http.get('*/v1/me/permissions', () => HttpResponse.json(superAdminPermissions)),
      http.get(`*/v1/platform/companies/${company.id}`, () => HttpResponse.json(company)),
      http.get(`*/v1/platform/companies/${company.id}/usage`, () => HttpResponse.json({ ...usage, ...limits })),
    )
    renderApp(`/platform/companies/${company.id}`)
    await userEvent.click(await screen.findByRole('tab', { name: 'Usage' }))
    await screen.findByText('Staff limit (invited and active staff)')
    const value = (label: string) => screen.getByText(label, { selector: 'dt' }).nextElementSibling
    expect(value('Users')).toHaveTextContent('3')
    expect(['Staff limit (invited and active staff)', 'Product limit', 'Orders per month limit'].map((label) => value(label)?.textContent)).toEqual(shown)
  })
})
