import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession } from '@/api/session'
import { page, superAdminPermissions } from '@/test/access-fixtures'
import { notification, preferences } from '@/test/billing-fixtures'
import { superAdminMe } from '@/test/company-fixtures'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import type { Notification } from './api'

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

afterEach(() => {
  vi.useRealTimers()
})

/** Serves the count and the list from `items`, and marks them read as the server does. */
function serve(items: Notification[]) {
  const state = { items }
  const calls: string[] = []
  const readAt = '2026-11-29T07:00:00Z'
  server.use(
    http.get('*/v1/notifications/unread-count', () => HttpResponse.json({ unread: state.items.filter((item) => !item.readAt).length })),
    http.get('*/v1/notifications', () => HttpResponse.json(page(state.items))),
    http.post('*/v1/notifications/read-all', () => {
      calls.push('read-all')
      state.items = state.items.map((item) => ({ ...item, readAt }))
      return new HttpResponse(null, { status: 204 })
    }),
    http.post('*/v1/notifications/:id/read', ({ params }) => {
      calls.push(`read ${String(params.id)}`)
      state.items = state.items.map((item) => (item.id === params.id ? { ...item, readAt } : item))
      return new HttpResponse(null, { status: 204 })
    }),
  )
  return calls
}

describe('UI-T-023: notification bell', () => {
  it('UI-T-023: a new notification is listed unread, and read after opening it (AC REQ-123 #1)', async () => {
    const calls = serve([notification])
    renderApp('/')
    const bell = await screen.findByRole('button', { name: 'Notifications, 1 unread' })
    await userEvent.click(bell)
    const panel = screen.getByRole('dialog', { name: 'Notifications' })
    const item = await within(panel).findByRole('button', { name: /Your subscription ends in 3 days/ })
    expect(within(item).getByText('Unread')).toBeInTheDocument()

    await userEvent.click(item)

    await waitFor(() => expect(within(panel).queryByText('Unread')).not.toBeInTheDocument())
    expect(within(panel).getByText('Your subscription ends in 3 days')).toBeInTheDocument()
    expect(calls).toEqual([`read ${notification.id}`])
    await userEvent.keyboard('{Escape}')
    const closed = await screen.findByRole('button', { name: 'Notifications' })
    expect(closed).toHaveFocus()
  })

  it('UI-T-023: marks all as read', async () => {
    const calls = serve([notification, { ...notification, id: 'second', title: 'Payment received' }])
    renderApp('/')
    await userEvent.click(await screen.findByRole('button', { name: 'Notifications, 2 unread' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Mark all as read' }))
    await waitFor(() => expect(screen.queryByText('Unread')).not.toBeInTheDocument())
    expect(calls).toEqual(['read-all'])
    expect(screen.queryByRole('button', { name: 'Mark all as read' })).not.toBeInTheDocument()
  })

  it('UI-T-023: follows an app-relative link and ignores any other', async () => {
    serve([
      { ...notification, link: '/profile' },
      { ...notification, id: 'outside', title: 'Outside', link: '//evil.example.test', readAt: '2026-11-29T07:00:00Z' },
    ])
    const { router } = renderApp('/')
    await userEvent.click(await screen.findByRole('button', { name: 'Notifications, 1 unread' }))
    const panel = screen.getByRole('dialog')
    await within(panel).findByText('Outside')
    expect(within(panel).queryByRole('button', { name: /Outside/ })).not.toBeInTheDocument()
    await userEvent.click(within(panel).getByRole('button', { name: /ends in 3 days/ }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/profile'))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it.each(['/\t/evil.example', '/\\evil.example', '/.//evil.example', 'https://evil.example/', 'profile'])(
    'UI-T-023: does not follow the link %j',
    async (link) => {
      serve([{ ...notification, link }])
      const { router } = renderApp('/')
      await userEvent.click(await screen.findByRole('button', { name: 'Notifications, 1 unread' }))
      await userEvent.click(await screen.findByRole('button', { name: /ends in 3 days/ }))
      await waitFor(() => expect(screen.queryByText('Unread')).not.toBeInTheDocument())
      expect(router.state.location.pathname).toBe('/')
      expect(screen.getByRole('dialog')).toBeInTheDocument()
    },
  )

  it('UI-T-023: refreshes the unread count every 60 seconds', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'], shouldAdvanceTime: true })
    let unread = 0
    server.use(http.get('*/v1/notifications/unread-count', () => HttpResponse.json({ unread: unread++ })))
    renderApp('/')
    await screen.findByRole('button', { name: 'Notifications' })
    await vi.waitFor(() => expect(unread).toBe(1))
    await vi.advanceTimersByTimeAsync(50_000)
    expect(unread).toBe(1)
    await vi.advanceTimersByTimeAsync(11_000)
    expect(await screen.findByRole('button', { name: 'Notifications, 1 unread' })).toBeInTheDocument()
  })

  it('UI-T-023: shows the empty state, and the wait after a 429', async () => {
    serve([])
    renderApp('/')
    await userEvent.click(await screen.findByRole('button', { name: 'Notifications' }))
    expect(await screen.findByText('No notifications in the last 30 days.')).toBeInTheDocument()
    await userEvent.keyboard('{Escape}')
    server.use(http.get('*/v1/notifications', () => problem(429, 'rate-limited', 'Slow down', {}, { 'Retry-After': '12' })))
    await userEvent.click(screen.getByRole('button', { name: 'Notifications' }))
    expect(await screen.findByText(/Too many requests\. Try again in 12 seconds\./)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument()
  })

  it('UI-T-023: is hidden for the Super Admin, also on the profile', async () => {
    server.use(
      http.get('*/v1/me', () => HttpResponse.json(superAdminMe)),
      http.get('*/v1/me/permissions', () => HttpResponse.json(superAdminPermissions)),
    )
    renderApp('/profile')
    await screen.findByLabelText('Full name')
    expect(screen.queryByRole('button', { name: /Notifications/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Email notifications' })).not.toBeInTheDocument()
  })

  it('UI-T-023: an email switch on the profile saves every preference; a refusal restores it', async () => {
    const saved: unknown[] = []
    server.use(
      http.get('*/v1/me/notification-preferences', () => HttpResponse.json(preferences)),
      http.put('*/v1/me/notification-preferences', async ({ request }) => {
        const body = (await request.json()) as typeof preferences
        saved.push(body)
        return saved.length === 1 ? HttpResponse.json(body) : problem(403, 'forbidden', 'You may not change this.')
      }),
    )
    renderApp('/profile')
    const box = await screen.findByRole('checkbox', { name: 'Payment received' })
    expect(box).not.toBeChecked()
    await userEvent.click(box)
    expect(await screen.findByText('Email settings saved.')).toBeInTheDocument()
    expect(box).toBeChecked()
    expect(saved[0]).toEqual({
      preferences: [preferences.preferences[0], preferences.preferences[1], { type: 'payment-received', email: true }],
    })
    await userEvent.click(box)
    expect(await screen.findByText('You may not change this.')).toBeInTheDocument()
    expect(box).toBeChecked()
  })
})
