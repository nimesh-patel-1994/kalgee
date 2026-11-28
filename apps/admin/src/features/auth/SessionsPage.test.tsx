import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { getSession, resetSession } from '@/api/session'
import { problem, sessionPage, sessions } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

/** A small stateful list: revoking a session removes it from the next list response. */
function serveSessions(initial = sessions) {
  let items = [...initial]
  const revoked: string[] = []
  server.use(
    http.get('*/v1/auth/sessions', () => HttpResponse.json(sessionPage(items))),
    http.delete('*/v1/auth/sessions/:sessionId', ({ params }) => {
      revoked.push(String(params.sessionId))
      items = items.filter((s) => s.id !== params.sessionId)
      return new HttpResponse(null, { status: 204 })
    }),
  )
  return revoked
}

const rowOf = (device: string) => screen.getByText(device).closest('tr') as HTMLElement

describe('SessionsPage (UI-T-008)', () => {
  beforeEach(() => {
    resetSession()
    setViewport(1280)
  })

  it('UI-T-008: lists 3 sessions; the current one has the badge and no log-out button', async () => {
    let release: () => void = () => {}
    const gate = new Promise<void>((resolve) => (release = resolve))
    server.use(
      http.get('*/v1/auth/sessions', async () => {
        await gate
        return HttpResponse.json(sessionPage(sessions))
      }),
    )
    renderApp('/profile/sessions')
    expect(await screen.findByRole('status', { name: 'Loading sessions' })).toBeInTheDocument()
    release()
    await screen.findByText('Chrome on Windows')

    expect(screen.getAllByRole('row')).toHaveLength(4) // header + 3
    const current = rowOf('Chrome on Windows')
    expect(within(current).getByText('This device')).toBeInTheDocument()
    expect(within(current).queryByRole('button')).not.toBeInTheDocument()
    expect(within(rowOf('Pixel 8')).getByText('Android')).toBeInTheDocument()
    expect(within(rowOf('Pixel 8')).getByRole('button', { name: 'Log out Pixel 8' })).toBeInTheDocument()
    expect(screen.queryByText('No other devices are signed in.')).not.toBeInTheDocument()
  })

  it('UI-T-008: logging out one device removes its row', async () => {
    const revoked = serveSessions()
    renderApp('/profile/sessions')
    await userEvent.click(await screen.findByRole('button', { name: 'Log out Pixel 8' }))
    await waitFor(() => expect(screen.queryByText('Pixel 8')).not.toBeInTheDocument())
    expect(revoked).toEqual([sessions[1].id])
    expect(screen.getByText('Safari on macOS')).toBeInTheDocument()
  })

  it('UI-T-008: "Log out from all devices" asks first, then lands on the login page (AC WB-1.1.2 #3)', async () => {
    let logoutAllCalls = 0
    serveSessions()
    server.use(http.post('*/v1/auth/logout-all', () => (logoutAllCalls++, new HttpResponse(null, { status: 204 }))))
    const { router } = renderApp('/profile/sessions')
    await userEvent.click(await screen.findByRole('button', { name: 'Log out from all devices' }))

    const dialog = await screen.findByRole('alertdialog', { name: 'Log out from all devices?' })
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(logoutAllCalls).toBe(0)

    await userEvent.click(screen.getByRole('button', { name: 'Log out from all devices' }))
    await userEvent.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Log out everywhere' }))

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(logoutAllCalls).toBe(1)
    expect(router.state.location.pathname).toBe('/login')
    expect(getSession().status).toBe('anonymous')
  })

  it('shows the empty state when only this device is signed in', async () => {
    serveSessions([sessions[0]])
    renderApp('/profile/sessions')
    expect(await screen.findByText('No other devices are signed in.')).toBeInTheDocument()
    expect(screen.getByText('This device')).toBeInTheDocument()
  })

  it('shows an error with Retry when the list cannot be loaded', async () => {
    server.use(http.get('*/v1/auth/sessions', () => problem(500, 'internal-error', 'Internal error')))
    renderApp('/profile/sessions')
    expect(await screen.findByRole('alert')).toHaveTextContent('The sessions could not be loaded.')
    expect(screen.queryByRole('button', { name: 'Log out from all devices' })).not.toBeInTheDocument()

    serveSessions()
    await userEvent.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByText('Pixel 8')).toBeInTheDocument()
  })

  it('tells the user when a device could not be logged out and keeps the row', async () => {
    serveSessions()
    server.use(http.delete('*/v1/auth/sessions/:sessionId', () => problem(404, 'not-found', 'This session no longer exists.')))
    renderApp('/profile/sessions')
    await userEvent.click(await screen.findByRole('button', { name: 'Log out Pixel 8' }))
    expect(await screen.findByText('This session no longer exists.')).toBeInTheDocument()
    expect(screen.getByText('Pixel 8')).toBeInTheDocument()
  })
})
