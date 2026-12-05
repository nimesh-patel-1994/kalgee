import { act, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession } from '@/api/session'
import { page } from '@/test/access-fixtures'
import { invoice } from '@/test/billing-fixtures'
import { superAdminMe } from '@/test/company-fixtures'
import { mySubscription } from '@/test/company-setup-fixtures'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import type { Invoice } from './api'
import { CHECKOUT_SCRIPT } from './razorpay'

const scripts = () => document.querySelectorAll(`script[src="${CHECKOUT_SCRIPT}"]`)
type Options = ConstructorParameters<NonNullable<Window['Razorpay']>>[0]

/** Stands in for checkout.js: remembers the options and leaves the outcome to the test. */
function fakeCheckout() {
  const opened: Options[] = []
  window.Razorpay = class {
    private readonly options: Options
    constructor(options: Options) {
      this.options = options
    }
    open() {
      opened.push(this.options)
    }
  }
  return opened
}

function serve(order?: () => Response) {
  const state = { invoices: [invoice] as Invoice[], keys: [] as (string | null)[], planReads: 0 }
  server.use(
    http.get('*/v1/company/subscription', () => (state.planReads++, HttpResponse.json(mySubscription))),
    http.get('*/v1/company/subscription/invoices', () => HttpResponse.json(page(state.invoices))),
    http.post('*/v1/company/subscription/invoices/:id/razorpay-order', ({ request }) => {
      state.keys.push(request.headers.get('Idempotency-Key'))
      return (
        order?.() ??
        HttpResponse.json({ orderId: 'order_dummy1', keyId: 'rzp_test_dummy', amountPaise: 117882, currency: 'INR', invoiceNumber: invoice.number }, { status: 201 })
      )
    }),
  )
  return state
}

const payNow = () => screen.findByRole('button', { name: `Pay now: ${invoice.number}` })

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

afterEach(() => {
  delete window.Razorpay
  vi.useRealTimers()
})

describe('UI-T-026: pay now', () => {
  it('UI-T-026: the success callback waits for confirmation and the refetched invoice is paid', async () => {
    const state = serve()
    const opened = fakeCheckout()
    renderApp('/settings/subscription')
    await userEvent.click(await payNow())
    await waitFor(() => expect(opened).toHaveLength(1))
    expect(opened[0]).toMatchObject({ key: 'rzp_test_dummy', order_id: 'order_dummy1', amount: 117882, currency: 'INR' })

    act(() => opened[0].handler())
    expect(await screen.findByText(/Waiting for confirmation/)).toBeInTheDocument()
    expect(state.planReads).toBe(1)
    // The webhook arrives: the next read shows it.
    state.invoices = [{ ...invoice, status: 'paid', paidAt: '2026-11-29T06:00:00Z' }]
    expect(await screen.findByText(/Payment received/, {}, { timeout: 8_000 })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Pay now/ })).not.toBeInTheDocument()
    // UI-035: the plan above is read again.
    await waitFor(() => expect(state.planReads).toBe(2))
  }, 15_000)

  it('UI-T-026: after 60 seconds without confirmation it stops waiting and does not offer a second payment', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    serve()
    const opened = fakeCheckout()
    renderApp('/settings/subscription')
    await userEvent.click(await payNow(), { advanceTimers: vi.advanceTimersByTime })
    await waitFor(() => expect(opened).toHaveLength(1))
    act(() => opened[0].handler())
    await screen.findByText(/Waiting for confirmation/)
    await act(() => vi.advanceTimersByTimeAsync(61_000))
    expect(await screen.findByText(/have not received the confirmation/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Pay now/ })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Check again' })).toBeInTheDocument()
  })
})

describe('UI-T-026: pay now across payments and pages', () => {
  const second: Invoice = { ...invoice, id: 'invoice-2', number: 'KLG/2627/00002' }

  it('UI-T-026: a reported payment stays without Pay now after another payment starts, also on coming back', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const state = serve()
    state.invoices = [invoice, second]
    const opened = fakeCheckout()
    const { router } = renderApp('/settings/subscription')
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    await user.click(await payNow())
    await waitFor(() => expect(opened).toHaveLength(1))
    act(() => opened[0].handler())
    await screen.findByText(/Waiting for confirmation/)
    await act(() => vi.advanceTimersByTimeAsync(61_000))
    await user.click(screen.getByRole('button', { name: `Pay now: ${second.number}` }))
    await waitFor(() => expect(opened).toHaveLength(2))
    act(() => opened[1].modal.ondismiss())
    await screen.findByText(/was not completed/)
    expect(screen.queryByRole('button', { name: `Pay now: ${invoice.number}` })).not.toBeInTheDocument()
    await act(() => router.navigate('/profile'))
    await act(() => router.navigate('/settings/subscription'))
    expect(await screen.findByRole('button', { name: `Pay now: ${second.number}` })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: `Pay now: ${invoice.number}` })).not.toBeInTheDocument()
  })

  it('UI-T-026: "Try again" from another list page reads the page that holds the invoice', async () => {
    serve()
    const pages: (string | null)[] = []
    server.use(
      http.get('*/v1/company/subscription/invoices', ({ request }) => {
        const number = new URL(request.url).searchParams.get('page')
        pages.push(number)
        return HttpResponse.json({ ...page(number === '1' ? [invoice] : [second]), page: Number(number), totalCount: 30, hasNextPage: number === '1' })
      }),
    )
    const opened = fakeCheckout()
    renderApp('/settings/subscription')
    await userEvent.click(await payNow())
    await waitFor(() => expect(opened).toHaveLength(1))
    act(() => opened[0].modal.ondismiss())
    await userEvent.click(screen.getByRole('button', { name: /next/i }))
    await screen.findByRole('button', { name: `Pay now: ${second.number}` })
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))
    await waitFor(() => expect(opened).toHaveLength(2))
    pages.length = 0
    act(() => opened[1].handler())
    await screen.findByText(/Waiting for confirmation/)
    await waitFor(() => expect(pages).toContain('1'), { timeout: 8_000 })
  }, 15_000)
})

describe('UI-T-059: pay now refused or closed', () => {
  it('UI-T-059: a closed checkout offers a retry, with a new Idempotency-Key', async () => {
    const state = serve()
    const opened = fakeCheckout()
    renderApp('/settings/subscription')
    await userEvent.click(await payNow())
    await waitFor(() => expect(opened).toHaveLength(1))
    act(() => opened[0].modal.ondismiss())
    expect(await screen.findByText(/was not completed/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))
    await waitFor(() => expect(opened).toHaveLength(2))
    expect(new Set(state.keys).size).toBe(2)
  })

  it('UI-T-059: online payment not configured hides the button', async () => {
    serve(() => problem(422, 'online-payment-not-configured', 'Online payment is not set up yet.'))
    renderApp('/settings/subscription')
    await userEvent.click(await payNow())
    expect(await screen.findByText(/Online payment is not set up yet/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Pay now/ })).not.toBeInTheDocument()
    expect(scripts()).toHaveLength(0)
  })

  it('UI-T-059: a gateway error is explained and the button stays', async () => {
    serve(() => problem(502, 'payment-gateway-error', 'Bad gateway'))
    renderApp('/settings/subscription')
    // SEC-UI-004: nothing of Razorpay is loaded before the click.
    await payNow()
    expect(scripts()).toHaveLength(0)
    await userEvent.click(await payNow())
    expect(await screen.findByRole('alert')).toHaveTextContent('could not be reached')
    expect(await payNow()).toBeInTheDocument()
  })

  it('SEC-UI-004: the script is added on click, and a load failure can be retried', async () => {
    serve()
    renderApp('/settings/subscription')
    await userEvent.click(await payNow())
    await waitFor(() => expect(scripts()).toHaveLength(1))
    act(() => void (scripts()[0] as HTMLScriptElement).onerror?.(new Event('error')))
    expect(await screen.findByRole('alert')).toHaveTextContent('could not be loaded')
    expect(scripts()).toHaveLength(0)
  })

  it('UI-T-059: only the Company Admin opens the page', async () => {
    server.use(http.get('*/v1/me', () => HttpResponse.json(superAdminMe)))
    renderApp('/settings/subscription')
    expect(await screen.findByRole('heading', { name: 'No access' })).toBeInTheDocument()
  })
})
