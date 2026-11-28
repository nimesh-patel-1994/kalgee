import { act, fireEvent, render, renderHook, screen } from '@testing-library/react'
import { QueryClientProvider } from '@tanstack/react-query'
import { http, HttpResponse } from 'msw'
import { RouterProvider, createMemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession, startSession } from '@/api/session'
import { AuthProvider } from '@/app/AuthProvider'
import { createQueryClient } from '@/app/query-client'
import { ProtectedRoute } from '@/app/guards'
import { tokenResponse } from '@/test/handlers'
import { server } from '@/test/server'
import { useInactivityTimer } from './use-inactivity-timer'

const MINUTE = 60_000
const realSetTimeout = globalThis.setTimeout // taken before any test installs fake timers

describe('useInactivityTimer (UI-T-009)', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    resetSession()
  })
  afterEach(() => vi.useRealTimers())

  it('UI-T-009: calls onTimeout once after 30 minutes without activity', () => {
    const onTimeout = vi.fn()
    renderHook(() => useInactivityTimer(30, onTimeout))
    vi.advanceTimersByTime(30 * MINUTE - 1)
    expect(onTimeout).not.toHaveBeenCalled()
    vi.advanceTimersByTime(1)
    expect(onTimeout).toHaveBeenCalledTimes(1)
    vi.advanceTimersByTime(60 * MINUTE)
    expect(onTimeout).toHaveBeenCalledTimes(1)
  })

  it.each(['pointerdown', 'keydown', 'scroll', 'focus'])('UI-T-009: %s at 29 minutes resets the timer', (name) => {
    const onTimeout = vi.fn()
    renderHook(() => useInactivityTimer(30, onTimeout))
    vi.advanceTimersByTime(29 * MINUTE)
    fireEvent(window, new Event(name))
    vi.advanceTimersByTime(29 * MINUTE)
    expect(onTimeout).not.toHaveBeenCalled()
    vi.advanceTimersByTime(MINUTE)
    expect(onTimeout).toHaveBeenCalledTimes(1)
  })

  it('signs out on the first action after the limit even when the timer did not run (AC WB-1.1.2 #4)', () => {
    const onTimeout = vi.fn()
    renderHook(() => useInactivityTimer(30, onTimeout))
    vi.setSystemTime(Date.now() + 31 * MINUTE) // the machine slept: the clock moved, no timer fired
    fireEvent(window, new Event('pointerdown'))
    expect(onTimeout).toHaveBeenCalledTimes(1)
  })

  it('uses the timeout of the token response and stops listening after unmount', () => {
    const onTimeout = vi.fn()
    const { unmount } = renderHook(() => useInactivityTimer(5, onTimeout))
    vi.advanceTimersByTime(4 * MINUTE)
    unmount()
    vi.advanceTimersByTime(10 * MINUTE)
    expect(onTimeout).not.toHaveBeenCalled()
  })

  it('UI-T-009: activity reported by another tab (BroadcastChannel) resets the timer', async () => {
    const onTimeout = vi.fn()
    renderHook(() => useInactivityTimer(30, onTimeout))
    const otherTab = new BroadcastChannel('kalgee-activity')
    const listener = new BroadcastChannel('kalgee-activity')
    const delivered = new Promise((resolve) => listener.addEventListener('message', resolve, { once: true }))

    vi.advanceTimersByTime(29 * MINUTE)
    otherTab.postMessage(Date.now())
    await delivered // messages travel on the real event loop, not on the fake timers
    // Delivery order between channels is not guaranteed: give the hook's own channel time to receive it too.
    await new Promise((resolve) => realSetTimeout(resolve, 50))
    vi.advanceTimersByTime(29 * MINUTE)
    expect(onTimeout).not.toHaveBeenCalled()
    vi.advanceTimersByTime(MINUTE)
    expect(onTimeout).toHaveBeenCalledTimes(1)

    otherTab.close()
    listener.close()
  })

  it('UI-T-009: after 30 minutes the app calls logout and shows the login page with the inactivity message', async () => {
    let logoutCalls = 0
    server.use(http.post('*/v1/auth/logout', () => (logoutCalls++, new HttpResponse(null, { status: 204 }))))
    startSession(tokenResponse())
    const router = createMemoryRouter(
      [
        { path: '/', element: <ProtectedRoute>private page</ProtectedRoute> },
        { path: '/login', element: <LocationProbe /> },
      ],
      { initialEntries: ['/'] },
    )
    function LocationProbe() {
      return <p>login page {router.state.location.search}</p>
    }
    const queryClient = createQueryClient()
    queryClient.setQueryData(['auth', 'me'], tokenResponse().user)
    render(
      <QueryClientProvider client={queryClient}>
        <AuthProvider>
          <RouterProvider router={router} />
        </AuthProvider>
      </QueryClientProvider>,
    )
    expect(screen.getByText('private page')).toBeInTheDocument()

    await act(() => vi.advanceTimersByTimeAsync(30 * MINUTE))
    vi.useRealTimers()

    expect(await screen.findByText(/login page/)).toBeInTheDocument()
    expect(router.state.location.pathname + router.state.location.search).toBe('/login?reason=expired')
    expect(logoutCalls).toBe(1)
    expect(queryClient.getQueryData(['auth', 'me'])).toBeUndefined()
  })
})
