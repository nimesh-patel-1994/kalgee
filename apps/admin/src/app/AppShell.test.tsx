import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { RouterProvider, createMemoryRouter } from 'react-router'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession, startSession } from '@/api/session'
import { createQueryClient } from '@/app/query-client'
import { routes } from '@/app/router'
import { tokenResponse } from '@/test/handlers'
import { server } from '@/test/server'
import { setViewport } from '@/test/matchMedia'
import { TooltipProvider } from '@/shared/ui/tooltip'

function renderApp(path = '/') {
  startSession(tokenResponse()) // the shell is behind ProtectedRoute since UI-003
  const router = createMemoryRouter(routes, { initialEntries: [path] })
  return render(
    <QueryClientProvider client={createQueryClient()}>
      <TooltipProvider>
        <RouterProvider router={router} />
      </TooltipProvider>
    </QueryClientProvider>,
  )
}

describe('AppShell (UI-T-001)', () => {
  beforeEach(() => resetSession())

  it.each([768, 1280])('shows the side menu at %i px', async (width) => {
    setViewport(width)
    renderApp()
    const nav = await screen.findByRole('navigation', { name: 'Main' })
    expect(within(nav).getByRole('link', { name: 'Dashboard' })).toHaveAttribute('href', '/')
    expect(screen.queryByRole('button', { name: 'Open menu' })).not.toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'Dashboard', level: 1 })).toBeInTheDocument()
    expect(screen.getByText('Kalagee')).toBeInTheDocument()
    expect(screen.getByTestId('company-name')).toBeInTheDocument()
  })

  it('collapses the side menu on desktop and keeps the labels for assistive tech', async () => {
    setViewport(1280)
    renderApp()
    await userEvent.click(await screen.findByRole('button', { name: 'Collapse side menu' }))
    expect(screen.getByRole('button', { name: 'Expand side menu' })).toHaveAttribute('aria-expanded', 'false')
    expect(screen.getByRole('link', { name: 'Dashboard' })).toBeInTheDocument()
  })

  it('opens the menu as a sheet at 375 px and every item is reachable', async () => {
    setViewport(375)
    renderApp()
    expect(screen.queryByRole('navigation', { name: 'Main' })).not.toBeInTheDocument()
    await userEvent.click(await screen.findByRole('button', { name: 'Open menu' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByRole('link', { name: 'Dashboard' })).toBeInTheDocument()
    await userEvent.keyboard('{Escape}')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('shows the empty dashboard and the breadcrumb', async () => {
    setViewport(1280)
    renderApp()
    expect(await screen.findByText('Nothing to show yet')).toBeInTheDocument()
    expect(screen.getByRole('navigation', { name: 'Breadcrumb' })).toBeInTheDocument()
  })

  it('shows the 404 page for an unknown route', async () => {
    setViewport(1280)
    renderApp('/nope')
    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument()
  })

  it('shows a Retry button when a route fails, without technical detail', async () => {
    setViewport(1280)
    vi.spyOn(console, 'error').mockImplementation(() => {})
    const Broken = () => {
      throw new Error('boom: secret detail')
    }
    const router = createMemoryRouter([{ path: '/', element: <Broken />, errorElement: routes[0].errorElement }])
    render(<RouterProvider router={router} />)
    expect(await screen.findByRole('button', { name: 'Retry' })).toBeInTheDocument()
    expect(screen.queryByText(/secret detail/)).not.toBeInTheDocument()
  })

  it('shows the development banner only when the API is unhealthy', async () => {
    setViewport(1280)
    server.use(http.get('*/health', () => HttpResponse.json({ status: 'unhealthy', checks: { database: 'unreachable' } }, { status: 503 })))
    renderApp()
    expect(await screen.findByText(/the API is not healthy/)).toBeInTheDocument()
  })

  it('shows no banner when the API is healthy', async () => {
    setViewport(1280)
    renderApp()
    await screen.findByRole('heading', { name: 'Dashboard', level: 1 })
    expect(screen.queryByText(/the API is not healthy/)).not.toBeInTheDocument()
  })
})
