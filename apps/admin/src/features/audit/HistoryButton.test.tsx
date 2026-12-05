import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import type { components } from '@/api/schema'
import { page, salesRole, staffMember } from '@/test/access-fixtures'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const entries: components['schemas']['AuditEntry'][] = [
  {
    id: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0601',
    occurredAt: '2026-11-16T09:00:00Z',
    actorName: 'Platform Owner',
    actorRoleKind: 'super_admin',
    viaImpersonation: true,
    entityType: 'user',
    entityId: staffMember.id,
    action: 'update',
    labels: { [salesRole.id]: 'Sales' },
    changes: {
      fullName: { old: 'Ravi', new: '<b>Ravi Kumar</b>' },
      jobNote: { old: '2026-02-01T00:00:00Z', new: '2026-99-99T99:99:99Z' },
      lockedAt: { old: null, new: '2026-99-99T99:99:99Z' },
      passwordHash: { old: '***', new: '***' },
      roleIds: { old: null, new: [salesRole.id] },
      sessionId: { old: null, new: '01a22562-e6bb-7a03-9999-3815bd3586e0' },
      passwordChangedAt: { old: null, new: '2026-11-29T03:39:22.4298697+00:00' },
    },
  },
  {
    id: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0602',
    occurredAt: '2026-11-15T08:00:00Z',
    actorName: null,
    actorRoleKind: 'system',
    entityType: 'user',
    entityId: staffMember.id,
    action: 'create',
    labels: {},
    changes: null,
  },
]

async function openHistory() {
  renderApp(`/staff/${staffMember.id}`)
  await userEvent.click(await screen.findByRole('button', { name: 'History' }))
  return screen.findByRole('dialog', { name: 'History' })
}

describe('UI-T-014: HistoryDrawer', () => {
  beforeEach(() => {
    resetSession()
    setViewport(1280)
    server.use(
      http.get('*/v1/staff/:userId', () => HttpResponse.json(staffMember)),
      http.get('*/v1/roles', () => HttpResponse.json(page([salesRole]))),
    )
  })

  it('UI-T-014: shows who, when, old and new values, "hidden", "via login-as", and no edit control (AC REQ-NFR-005)', async () => {
    let query: URLSearchParams | undefined
    server.use(
      http.get('*/v1/audit-log', ({ request }) => {
        query = new URL(request.url).searchParams
        return HttpResponse.json(page(entries))
      }),
    )
    const dialog = await openHistory()
    const list = await within(dialog).findByRole('list', { name: 'Changes, newest first' })
    const [update, create] = within(list).getAllByRole('listitem')
    expect(update).toHaveTextContent('Updateby Platform Owner')
    expect(within(update).getByText('via login-as')).toBeInTheDocument()
    expect(update.querySelector('time')).toHaveAttribute('dateTime', entries[0].occurredAt)
    expect(update).toHaveTextContent('Full name:Ravi →changed to <b>Ravi Kumar</b>')
    expect(update.querySelector('b')).toBeNull() // audit values are text (SEC-UI-002)
    expect(update).toHaveTextContent('Password hash:hidden →changed to hidden')
    expect(update).toHaveTextContent('Roles:empty →changed to Sales')
    // BUG-004: no internal identifiers, no raw server timestamps.
    expect(update).not.toHaveTextContent('Session id')
    expect(update).toHaveTextContent(/Password changed at:empty →changed to 29 Nov 2026/)
    expect(update).not.toHaveTextContent('2026-11-29T03:39')
    // BUG-004: typed text that looks like a time stays as typed, and an impossible time does not break the drawer.
    expect(update).toHaveTextContent('Job note:2026-02-01T00:00:00Z →changed to 2026-99-99T99:99:99Z')
    expect(update).toHaveTextContent('Locked at:empty →changed to 2026-99-99T99:99:99Z')
    expect(create).toHaveTextContent('Createby System')

    expect(within(dialog).queryByRole('textbox')).not.toBeInTheDocument()
    expect(within(dialog).getAllByRole('button').map((b) => b.textContent)).toEqual(['Close'])
    expect(query?.get('entityType')).toBe('user')
    expect(query?.get('entityId')).toBe(staffMember.id)
    expect(query?.get('from')).toBeTruthy()
    await userEvent.keyboard('{Escape}')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'History' })).toHaveFocus()
  })

  it('UI-T-060: shows the server names in place of ids, and "Unknown" for an id without a label', async () => {
    const [company, photo, gone] = ['0801', '0802', '0803'].map((end) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f${end}`)
    const entry: components['schemas']['AuditEntry'] = {
      ...entries[0],
      labels: { [company]: 'Sunrise Foods', [photo]: 'ravi.png', [salesRole.id]: 'Sales' },
      changes: {
        companyId: { old: null, new: company },
        photoFileId: { old: gone, new: photo },
        adminRoleId: { old: null, new: gone },
        roleIds: { old: [salesRole.id], new: [salesRole.id, gone] },
      },
    }
    server.use(http.get('*/v1/audit-log', () => HttpResponse.json(page([entry]))))
    const dialog = await openHistory()
    const item = await within(dialog).findByRole('listitem')
    expect(item).toHaveTextContent('Company:empty →changed to Sunrise Foods')
    expect(item).toHaveTextContent('Photo:Unknown →changed to ravi.png')
    expect(item).toHaveTextContent('Admin role:empty →changed to Unknown')
    expect(item).toHaveTextContent('Roles:Sales →changed to Sales, Unknown')
    expect(item.textContent).not.toContain('0b0f6f5e')
  })

  it('UI-T-014: shows the empty text', async () => {
    server.use(http.get('*/v1/audit-log', () => HttpResponse.json(page([]))))
    expect(await within(await openHistory()).findByText('No changes recorded yet.')).toBeInTheDocument()
  })

  it('shows an error with Retry, then pages to older changes', async () => {
    server.use(http.get('*/v1/audit-log', () => problem(500, 'internal-error', 'Internal error'), { once: true }))
    const dialog = await openHistory()
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The history could not be loaded.')
    server.use(
      http.get('*/v1/audit-log', ({ request }) => {
        const current = Number(new URL(request.url).searchParams.get('page'))
        return HttpResponse.json({ ...page([entries[current - 1]]), page: current, hasNextPage: current === 1 })
      }),
    )
    await userEvent.click(within(dialog).getByRole('button', { name: 'Retry' }))
    await userEvent.click(await within(dialog).findByRole('button', { name: 'Show older changes' }))
    expect(await within(dialog).findByText('by System')).toBeInTheDocument()
    expect(within(dialog).queryByRole('button', { name: 'Show older changes' })).not.toBeInTheDocument()
  })
})
