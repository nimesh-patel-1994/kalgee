import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { components } from '@/api/schema'
import { resetSession } from '@/api/session'
import { modules, page, superAdminPermissions } from '@/test/access-fixtures'
import { company, superAdminMe } from '@/test/company-fixtures'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { assignedEvent, futureStartErrors, growthPlan, reactivatedStatus, starterPlan, subscription } from '@/test/subscription-fixtures'
import type { Subscription, SubscriptionEvent } from './api'

type Schemas = components['schemas']
const base = `*/v1/platform/companies/${company.id}`

afterEach(() => {
  vi.useRealTimers()
})

beforeEach(() => {
  // Only the date is fixed: the offered actions depend on today.
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime('2026-11-15T06:00:00Z')
  resetSession()
  setViewport(1280)
  server.use(
    http.get('*/v1/me', () => HttpResponse.json(superAdminMe)),
    http.get('*/v1/me/permissions', () => HttpResponse.json(superAdminPermissions)),
    http.get('*/v1/modules', () => HttpResponse.json(page(modules))),
    http.get('*/v1/platform/plans', () => HttpResponse.json(page([starterPlan, growthPlan]))),
    http.get(base, () => HttpResponse.json(company)),
  )
})

/** Serves the subscription and its history from `state`, and answers each action with `apply`. */
function serve(current: Subscription | null, apply?: (body: Schemas['SubscriptionActionRequest']) => Response | Subscription) {
  const state = { current, events: current ? [assignedEvent] : ([] as SubscriptionEvent[]) }
  const requests: { body: Schemas['SubscriptionActionRequest']; key: string | null }[] = []
  server.use(
    http.get(`${base}/subscription`, () => HttpResponse.json({ subscription: state.current } satisfies Schemas['CompanySubscription'])),
    http.get(`${base}/subscription/events`, () => HttpResponse.json(page(state.events))),
    http.post(`${base}/subscription/actions`, async ({ request }) => {
      const body = (await request.json()) as Schemas['SubscriptionActionRequest']
      requests.push({ body, key: request.headers.get('Idempotency-Key') })
      const errors = futureStartErrors(body.startDate, '2026-11-15')
      if (errors) return problem(400, 'validation', 'The request is not valid.', { errors })
      const answer = apply?.(body) ?? subscription
      if (answer instanceof Response) return answer
      state.current = answer
      state.events = [
        { ...assignedEvent, id: `event-${requests.length}`, action: body.action, toStatus: answer.status, reason: body.reason, planName: answer.planName },
        ...state.events,
      ]
      return HttpResponse.json({ subscription: answer })
    }),
  )
  return { requests, state }
}

async function openPanel() {
  renderApp(`/platform/companies/${company.id}`)
  await userEvent.click(await screen.findByRole('tab', { name: 'Subscription' }))
  await screen.findByRole('heading', { name: 'Current plan' })
}

const value = (label: string) => screen.getByText(label, { selector: 'dt' }).nextElementSibling

async function choose(combobox: string, option: string | RegExp) {
  await userEvent.click(await screen.findByRole('combobox', { name: combobox }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}

const actionButtons = () =>
  ['Assign plan', 'Upgrade', 'Downgrade', 'Renew', 'Pause', 'Resume', 'Cancel subscription'].filter((name) => screen.queryByRole('button', { name }))

describe('UI-T-022: subscription panel', () => {
  it('UI-T-022: an upgrade shows the new limits and the history row at once (AC WB-1.2.1 #2)', async () => {
    const upgraded: Subscription = {
      ...subscription,
      planId: growthPlan.id,
      planName: 'Growth',
      planType: 'inventory_ecommerce',
      price: 2499,
      limits: { ...subscription.limits, maxStaff: 25, maxProducts: null, ecommerce: true },
      version: 5,
    }
    const { requests } = serve(subscription, () => upgraded)
    await openPanel()
    expect(value('Plan')).toHaveTextContent('Starter')
    expect(value('Staff limit')).toHaveTextContent('5')
    expect(value('End date')).toHaveTextContent('30 Nov 2026')
    await waitFor(() => expect(value('Modules')).toHaveTextContent('Staff, Products'))

    await userEvent.click(screen.getByRole('button', { name: 'Upgrade' }))
    const dialog = screen.getByRole('dialog', { name: 'Upgrade the plan' })
    await choose('Plan', 'Growth')
    // The current cycle is kept when the new plan offers it.
    expect(within(dialog).getByRole('combobox', { name: 'Billing cycle' })).toHaveTextContent('Monthly')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'More staff')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Upgrade plan' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(await screen.findByText('Plan upgraded.')).toBeInTheDocument()
    await waitFor(() => expect(value('Staff limit')).toHaveTextContent('25'))
    expect(value('Product limit')).toHaveTextContent('Unlimited')
    expect(value('eCommerce website')).toHaveTextContent('Included')
    const history = screen.getByRole('table', { name: 'Subscription history' })
    const row = (await within(history).findByText('Upgraded')).closest('tr') as HTMLElement
    expect(within(row).getByText('More staff')).toBeInTheDocument()
    expect(within(row).getByText('Growth')).toBeInTheDocument()
    expect(requests).toHaveLength(1)
    expect(requests[0].key).toBeTruthy()
    expect(requests[0].body).toEqual({ action: 'upgrade', reason: 'More staff', planId: growthPlan.id, cycle: 'monthly', version: 4 })
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Current plan' })).toHaveFocus())
  })

  it('UI-T-022: with no plan it offers only Assign, which needs a plan, a cycle and a reason', async () => {
    const { requests } = serve(null)
    await openPanel()
    expect(screen.getByText('No plan. Assign one to start a subscription.')).toBeInTheDocument()
    expect(await screen.findByText('No subscription changes yet.')).toBeInTheDocument()
    expect(actionButtons()).toEqual(['Assign plan'])

    await userEvent.click(screen.getByRole('button', { name: 'Assign plan' }))
    const dialog = screen.getByRole('dialog', { name: 'Assign a plan' })
    await userEvent.click(await within(dialog).findByRole('button', { name: 'Assign plan' }))
    expect(await within(dialog).findByText('Choose a plan.')).toBeInTheDocument()
    expect(within(dialog).getByText('Choose a billing cycle.')).toBeInTheDocument()
    expect(within(dialog).getByText('Enter a reason.')).toBeInTheDocument()
    expect(requests).toHaveLength(0)

    await choose('Plan', 'Growth')
    await choose('Billing cycle', /Yearly/)
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'New customer')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Assign plan' }))
    await waitFor(() => expect(requests).toHaveLength(1))
    // No start date and no version: the server takes today.
    expect(requests[0].body).toEqual({ action: 'assign', reason: 'New customer', planId: growthPlan.id, cycle: 'yearly' })
    expect(await screen.findByRole('button', { name: 'Upgrade' })).toBeInTheDocument()
  })

  it.each([
    ['trial', false, ['Upgrade', 'Downgrade', 'Renew', 'Cancel subscription']],
    ['active', false, ['Upgrade', 'Downgrade', 'Renew', 'Pause', 'Cancel subscription']],
    ['active', true, ['Upgrade', 'Downgrade', 'Renew', 'Pause']],
    ['grace', false, ['Upgrade', 'Downgrade', 'Renew', 'Cancel subscription']],
    ['paused', false, ['Upgrade', 'Downgrade', 'Resume']],
    ['expired', false, ['Assign plan', 'Renew']],
    ['cancelled', true, ['Assign plan', 'Renew']],
  ] as const)('UI-T-022: %s (cancel at end: %s) offers only the valid actions', async (status, cancelAtEnd, expected) => {
    serve({ ...subscription, status, cancelAtEnd })
    await openPanel()
    expect(actionButtons()).toEqual(expected)
  })

  it('UI-T-022: a cancellation asks for a reason and is announced with its end date', async () => {
    const { requests } = serve(subscription, () => ({ ...subscription, cancelAtEnd: true, version: 5 }))
    await openPanel()
    await userEvent.click(screen.getByRole('button', { name: 'Cancel subscription' }))
    const dialog = screen.getByRole('dialog', { name: 'Cancel the subscription?' })
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Closing down')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel at the end date' }))
    expect(await screen.findByText('Cancelled: the subscription ends on 30 Nov 2026 without a grace period.')).toBeInTheDocument()
    expect(requests[0].body).toEqual({ action: 'cancel', reason: 'Closing down', version: 4 })
    expect(screen.queryByRole('button', { name: 'Cancel subscription' })).not.toBeInTheDocument()
  })

  it.each([
    ['in the grace period', 'grace', '2026-12-01T06:00:00Z'],
    ['past the end date', 'active', '2026-12-01T06:00:00Z'],
  ] as const)('UI-T-022: a cancellation %s says that it ends now and suspends the company', async (_, status, now) => {
    vi.setSystemTime(now)
    serve({ ...subscription, status }, () => ({ ...subscription, status: 'cancelled', cancelAtEnd: true, version: 5 }))
    await openPanel()
    await userEvent.click(screen.getByRole('button', { name: 'Cancel subscription' }))
    const dialog = screen.getByRole('dialog', { name: 'Cancel the subscription?' })
    expect(dialog).toHaveAccessibleDescription(/ends now: the company is suspended and its users are signed out/)
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Closing down')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel and suspend now' }))
    expect(await screen.findByText('Subscription ended. The company is suspended and its users are signed out.')).toBeInTheDocument()
  })

  it.each([
    ['active on its end date', 'active', false, '2026-11-30T06:00:00Z', ['Upgrade', 'Downgrade', 'Renew', 'Pause', 'Cancel subscription']],
    // 30 Nov 20:00 UTC is already 1 Dec in the company time zone.
    ['active past the end date', 'active', false, '2026-11-30T20:00:00Z', ['Upgrade', 'Downgrade', 'Renew', 'Cancel subscription']],
    ['on the last grace day', 'grace', false, '2026-12-03T06:00:00Z', ['Upgrade', 'Downgrade', 'Renew', 'Cancel subscription']],
    ['past the grace days', 'grace', false, '2026-12-04T06:00:00Z', ['Renew']],
    ['cancelled and past the end date', 'active', true, '2026-12-01T06:00:00Z', ['Renew']],
  ] as const)('UI-T-022: %s offers only what the date still allows', async (_, status, cancelAtEnd, now, expected) => {
    vi.setSystemTime(now)
    serve({ ...subscription, status, cancelAtEnd })
    await openPanel()
    expect(actionButtons()).toEqual(expected)
  })

  it.each([
    ['active', 'Subscription renewed.'],
    ['grace', 'Subscription renewed. The new end date has passed, so it is in its grace period.'],
    ['expired', 'Subscription renewed, but the new period is already over: it is still expired.'],
  ] as const)('UI-T-022: a renewal that leaves it %s says so', async (status, message) => {
    serve({ ...subscription, status: 'expired' }, () => ({ ...subscription, status, version: 5 }))
    await openPanel()
    await userEvent.click(screen.getByRole('button', { name: 'Renew' }))
    const dialog = screen.getByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Paid')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Renew subscription' }))
    expect(await screen.findByText(message)).toBeInTheDocument()
  })

  it('UI-T-022: a retry after a lost response sends the same body and key, although a newer version was loaded', async () => {
    const renewed: Subscription = { ...subscription, endDate: '2026-12-31', version: 5 }
    let lost = true
    const served = serve(subscription, () => {
      if (!lost) return renewed
      // The server applied it, but no answer arrives, also not for the two automatic retries.
      served.state.current = renewed
      return HttpResponse.error()
    })
    await openPanel()
    await userEvent.click(screen.getByRole('button', { name: 'Renew' }))
    const dialog = screen.getByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Paid')
    const confirm = within(dialog).getByRole('button', { name: 'Renew subscription' })
    await userEvent.click(confirm)
    await within(dialog).findByRole('alert', {}, { timeout: 10_000 })
    await waitFor(() => expect(value('End date')).toHaveTextContent('31 Dec 2026'))
    lost = false
    await userEvent.click(confirm)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(served.requests).toHaveLength(4)
    for (const request of served.requests) expect(request).toEqual(served.requests[0])
    expect(served.requests[0].body.version).toBe(4)
  }, 20_000)

  it('UI-T-022: after a version conflict "Reload" takes the latest record and a new key', async () => {
    const served = serve(subscription, () => {
      if (served.requests.length > 1) return { ...subscription, version: 6 }
      served.state.current = { ...subscription, version: 5 }
      return problem(409, 'conflict-version', 'Changed')
    })
    await openPanel()
    await userEvent.click(screen.getByRole('button', { name: 'Renew' }))
    const dialog = screen.getByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Paid')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Renew subscription' }))
    await userEvent.click(await within(dialog).findByRole('button', { name: 'Reload' }))
    await waitFor(() => expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument())
    expect(within(dialog).getByLabelText('Reason')).toHaveFocus()
    await userEvent.click(within(dialog).getByRole('button', { name: 'Renew subscription' }))
    await waitFor(() => expect(served.requests).toHaveLength(2))
    expect(served.requests.map((request) => request.body.version)).toEqual([4, 5])
    expect(served.requests[1].key).not.toBe(served.requests[0].key)
  })

  it('UI-T-022: a refusal stays in the dialog, and closing it returns the focus', async () => {
    serve(subscription, () => problem(422, 'invalid-subscription-action', 'Not possible', { detail: 'This action is not possible for the subscription as it is now.' }))
    await openPanel()
    const pause = screen.getByRole('button', { name: 'Pause' })
    await userEvent.click(pause)
    const dialog = screen.getByRole('dialog', { name: 'Pause the subscription' })
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Holiday')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Pause subscription' }))
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('This action is not possible for the subscription as it is now.')
    await userEvent.keyboard('{Escape}')
    await waitFor(() => expect(pause).toHaveFocus())
  })

  it('UI-T-022: a start date in the past that is already over is shown on its field', async () => {
    serve(null, () => problem(400, 'validation', 'Invalid', { errors: { startDate: ['A subscription starting then would already be over.'] } }))
    await openPanel()
    await userEvent.click(screen.getByRole('button', { name: 'Assign plan' }))
    await choose('Plan', 'Starter')
    const dialog = screen.getByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Start date'), '2020-01-01')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Backdated')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Assign plan' }))
    expect(await within(dialog).findByText('A subscription starting then would already be over.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Start date')).toHaveAttribute('aria-invalid', 'true')
  })

  it('UI-T-022: job rows are shown as made by the system', async () => {
    const { state } = serve({ ...subscription, status: 'grace' })
    state.events = [{ ...assignedEvent, action: 'grace', fromStatus: 'active', toStatus: 'grace', reason: 'The period ended', actorName: null }]
    await openPanel()
    const row = (await screen.findByText('Grace period started')).closest('tr') as HTMLElement
    expect(within(row).getByText('System')).toBeInTheDocument()
  })

  it('UI-T-022: a denied or failed load can be retried', async () => {
    serve(subscription)
    server.use(http.get(`${base}/subscription`, () => problem(403, 'forbidden', 'You may not do this.')))
    renderApp(`/platform/companies/${company.id}`)
    await userEvent.click(await screen.findByRole('tab', { name: 'Subscription' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('The subscription could not be loaded. You may not do this.')
    serve(subscription)
    await userEvent.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByRole('button', { name: 'Upgrade' })).toBeInTheDocument()
  })

  it('UI-T-022: a deleted company can be read but offers no action', async () => {
    server.use(http.get(base, () => HttpResponse.json({ ...company, deleted: true })))
    serve(subscription)
    await openPanel()
    expect(actionButtons()).toEqual([])
  })

  it('UI-T-022: reactivating a company whose subscription ended says to renew or assign first', async () => {
    server.use(
      http.get(base, () => HttpResponse.json({ ...company, status: 'suspended' })),
      http.post(`${base}/status`, () => problem(422, 'invalid-status-transition', 'Not possible', { detail: 'The subscription has ended; renew or assign first.' })),
    )
    renderApp(`/platform/companies/${company.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Reactivate' }))
    const dialog = screen.getByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Paid by phone')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Reactivate company' }))
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The subscription has ended; renew or assign first.')
  })
})

describe('UI-T-022: CHG-035 rules', () => {
  it('UI-T-022: a start date after today is refused on the start date field', async () => {
    const { requests } = serve(null)
    await openPanel()
    await userEvent.click(screen.getByRole('button', { name: 'Assign plan' }))
    const dialog = screen.getByRole('dialog', { name: 'Assign a plan' })
    await choose('Plan', 'Starter')
    await userEvent.type(within(dialog).getByLabelText('Start date'), '2026-11-16')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Next week')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Assign plan' }))
    expect(await within(dialog).findByText('The start date cannot be in the future.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Start date')).toHaveAttribute('aria-invalid', 'true')
    expect(requests).toHaveLength(1)
  })

  it('UI-T-022: reactivating a company with a paused subscription makes it active', async () => {
    let current: Schemas['Company'] = { ...company, status: 'suspended' }
    serve({ ...subscription, status: 'paused', pausedOn: '2026-11-10' })
    server.use(
      http.get(base, () => HttpResponse.json(current)),
      http.post(`${base}/status`, () => {
        current = { ...current, status: reactivatedStatus('paused', 'trial'), version: current.version + 1 }
        return HttpResponse.json(current)
      }),
    )
    renderApp(`/platform/companies/${company.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Reactivate' }))
    const dialog = screen.getByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Cleared')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Reactivate company' }))
    expect(await screen.findByText('Active')).toBeInTheDocument()
    expect(screen.queryByText('Suspended')).not.toBeInTheDocument()
  })
})

describe('UI-T-022: payment history row', () => {
  it('UI-T-022: a payment is named in the history', async () => {
    serve(subscription)
    server.use(http.get(`${base}/subscription/events`, () => HttpResponse.json(page([{ ...assignedEvent, action: 'payment' }]))))
    await openPanel()
    const history = await screen.findByRole('table', { name: 'Subscription history' })
    expect(within(history).getByText('Payment received')).toBeInTheDocument()
  })
})
