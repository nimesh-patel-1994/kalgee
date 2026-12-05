import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import type { components } from '@/api/schema'
import { page } from '@/test/access-fixtures'
import { mySubscription } from '@/test/company-setup-fixtures'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const serve = (answer: components['schemas']['MySubscription']) =>
  server.use(
    http.get('*/v1/company/subscription', () => HttpResponse.json(answer)),
    http.get('*/v1/company/subscription/invoices', () => HttpResponse.json(page([]))),
  )

const plan = async () => within(await screen.findByRole('region', { name: 'Your plan' }))

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-036: SubscriptionPage', () => {
  it('UI-T-036: 3 of 5 staff and the renewal date; a limit that is not set is unlimited', async () => {
    serve(mySubscription)
    renderApp('/settings/subscription')
    const region = await plan()
    expect(await region.findByText('Staff 3 of 5')).toBeInTheDocument()
    expect(region.getByRole('meter', { name: 'Staff' })).toHaveAttribute('aria-valuenow', '3')
    expect(region.getByText('1 Dec 2026')).toBeInTheDocument()
    expect(region.getByText('Starter')).toBeInTheDocument()
    expect(region.getByText('Active')).toBeInTheDocument()
    expect(region.getByText('Unlimited')).toBeInTheDocument()
    expect(region.queryByText('Near the limit')).not.toBeInTheDocument()
    expect(await screen.findByText('No invoices yet.')).toBeInTheDocument()
  })

  it('UI-T-036: from 80% of a limit the meter warns in words; at the limit it says so', async () => {
    serve({ ...mySubscription, renewalDate: null, usage: { ...mySubscription.usage, staff: { used: 4, max: 5 }, products: { used: 500, max: 500 } } })
    renderApp('/settings/subscription')
    const region = await plan()
    expect(await region.findByText('Near the limit')).toBeInTheDocument()
    expect(region.getByText('Limit reached')).toBeInTheDocument()
    expect(region.getByText('No renewal planned')).toBeInTheDocument()
  })

  it('UI-T-036: without a subscription there is an empty state and no meter', async () => {
    serve({ ...mySubscription, subscription: null, renewalDate: null })
    renderApp('/settings/subscription')
    expect(await screen.findByText(/No plan is assigned to your company yet/)).toBeInTheDocument()
    expect(screen.queryByRole('meter')).not.toBeInTheDocument()
  })

  it('UI-T-036: a failed read of the plan offers Retry and leaves the invoices', async () => {
    serve(mySubscription)
    let fail = true
    server.use(http.get('*/v1/company/subscription', () => (fail ? problem(500, 'unexpected', 'Boom') : HttpResponse.json(mySubscription))))
    renderApp('/settings/subscription')
    const retry = await screen.findByRole('button', { name: 'Retry' })
    expect(screen.getByText('No invoices yet.')).toBeInTheDocument()
    fail = false
    await userEvent.click(retry)
    expect(await screen.findByText('Staff 3 of 5')).toBeInTheDocument()
  })
})
