import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { components } from '@/api/schema'
import { resetSession } from '@/api/session'
import { companySettings } from '@/test/company-setup-fixtures'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { customerId, productId } from '@/test/sales-fixtures'
import { salesGrants, serveSales } from '@/test/sales-server'
import { server } from '@/test/server'

type Schemas = components['schemas']

const click = (name: string | RegExp) => userEvent.click(screen.getByRole('button', { name }))
const tab = (name: string) => userEvent.click(screen.getByRole('tab', { name }))

/** `userEvent` swaps in its own clipboard on each call, so the copy buttons are pressed with a plain event. */
async function copied(button: string) {
  const writeText = vi.fn(() => Promise.resolve())
  Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true })
  fireEvent.click(screen.getByRole('button', { name: button }))
  await screen.findAllByText(/copied\./)
  return writeText
}

async function openInvoice(grants?: Schemas['ModulePermission'][]) {
  const api = serveSales(grants && { grants })
  const invoice = api.seed({ billType: 'credit', customerId: customerId(1), lines: [{ productId: productId(1), quantity: 1 }] })
  const app = renderApp(`/sales/invoices/${invoice.id}`)
  await screen.findByRole('region', { name: 'Buyer' })
  return { api, invoice, ...app }
}

async function openShare() {
  const context = await openInvoice()
  await click('Share')
  await screen.findByRole('dialog', { name: `Share invoice ${context.invoice.number}` })
  return context
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})
afterEach(() => vi.restoreAllMocks())

describe('UI-T-103: print and PDF', () => {
  function browser() {
    const downloads: string[] = []
    const blobs: Blob[] = []
    URL.createObjectURL = vi.fn((blob: Blob) => `blob:test/${blobs.push(blob)}`)
    URL.revokeObjectURL = vi.fn()
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      downloads.push(this.download)
    })
    const open = vi.spyOn(window, 'open').mockReturnValue(null)
    return { downloads, blobs, open }
  }
  const menu = async (item: string) => {
    await click('Print / PDF')
    await userEvent.click(await screen.findByRole('menuitem', { name: item }))
  }

  it('UI-T-103: downloads A4 and thermal; Print uses the company template, opens a tab and revokes the URL', async () => {
    const { api, invoice } = await openInvoice(salesGrants(['view']))
    const { downloads, blobs, open } = browser()
    const fileName = `${invoice.number.replaceAll('/', '-')}.pdf`
    const formats = () => api.posts(`GET /v1/sales-invoices/${invoice.id}/pdf`).map((call) => call.query.get('format'))

    await menu('Download A4')
    await waitFor(() => expect(downloads).toEqual([fileName]))
    await menu('Download thermal (80 mm)')
    await waitFor(() => expect(downloads).toHaveLength(2))
    expect(open).not.toHaveBeenCalled()
    expect(formats()).toEqual(['a4', 'thermal'])

    const later = vi.spyOn(window, 'setTimeout')
    await menu('Print')
    await waitFor(() => expect(open).toHaveBeenCalledWith(expect.stringContaining('blob:test/'), '_blank', 'noopener'))
    expect(formats()).toEqual(['a4', 'thermal', null])
    expect(blobs.every((blob) => blob.type === 'application/pdf')).toBe(true)
    for (const [run, delay] of later.mock.calls) if (delay === 60_000) (run as () => void)()
    expect(URL.revokeObjectURL).toHaveBeenCalledWith(open.mock.calls[0]![0])
  })

  it('UI-T-103: a failed PDF says so and nothing is downloaded', async () => {
    await openInvoice()
    const { downloads } = browser()
    server.use(http.get('*/v1/sales-invoices/:id/pdf', () => problem(404, 'not-found', 'Not found')))
    await menu('Download A4')
    expect(await screen.findByText(/The PDF could not be made/)).toBeInTheDocument()
    expect(downloads).toEqual([])
  })

  it('UI-T-103: the settings save the terms, a valid UPI ID and the bank switch', async () => {
    const sent: unknown[] = []
    let settings: Schemas['CompanySettings'] = { ...companySettings }
    server.use(
      http.get('*/v1/company/settings', () => HttpResponse.json(settings)),
      http.patch('*/v1/company/settings', async ({ request }) => {
        const body = (await request.json()) as Schemas['CompanySettingsUpdate']
        sent.push(body)
        settings = { ...settings, ...(body as Partial<Schemas['CompanySettings']>), version: settings.version + 1 }
        return HttpResponse.json(settings)
      }),
    )
    renderApp('/settings/company?tab=invoices')
    const upi = await screen.findByLabelText('UPI ID for payment QR')
    await userEvent.type(screen.getByLabelText('Invoice terms'), 'Goods once sold are not taken back.')
    await userEvent.type(upi, 'sunrise')
    const bank = screen.getByRole('switch', { name: 'Print bank details on invoices' })
    expect(bank).toBeChecked()
    await userEvent.click(bank)
    await click('Save invoice settings')
    expect(await screen.findByText('Enter a UPI ID such as name@bank.')).toBeInTheDocument()
    expect(upi).toHaveAttribute('aria-invalid', 'true')
    expect(sent).toEqual([])

    await userEvent.type(upi, '@examplebank')
    await click('Save invoice settings')
    await waitFor(() => expect(sent).toEqual([{ invoiceTerms: 'Goods once sold are not taken back.', upiId: 'sunrise@examplebank', printBankOnInvoice: false, version: 3 }]))
    await userEvent.clear(upi)
    await click('Save invoice settings')
    await waitFor(() => expect(sent[1]).toEqual({ upiId: null, version: 4 }))
  })
})

describe('UI-T-104: share dialog', () => {
  const cached = (app: Awaited<ReturnType<typeof openInvoice>>) =>
    JSON.stringify([app.queryClient.getQueryCache().getAll().map((q) => q.state.data), app.queryClient.getMutationCache().getAll().map((m) => m.state)])
  const rows = () => within(screen.getByRole('dialog')).queryAllByRole('listitem')

  it('UI-T-104: a 30 day link is shown once, copied and revoked; the token is in no cache and is gone on reopening', async () => {
    const context = await openShare()
    expect(await screen.findByText('No links yet.')).toBeInTheDocument()
    await click('Create link')
    const url = (await screen.findByLabelText<HTMLInputElement>('Share link')).value
    expect(url).toContain('/v1/shared/invoices/')
    const post = context.api.posts(`POST /v1/sales-invoices/${context.invoice.id}/share-links`)[0]!
    expect(post.body).toEqual({ channel: 'link', expiresInDays: 30 })
    expect(post.key).toBeTruthy()
    expect(await copied('Copy link')).toHaveBeenCalledWith(url)

    await waitFor(() => expect(rows()).toHaveLength(1))
    const token = url.split('/').pop()!
    await waitFor(() => expect(cached(context)).not.toContain(token))
    expect(rows()[0]).not.toHaveTextContent(token)
    expect(context.router.state.location.pathname).not.toContain(token)
    expect(JSON.stringify([{ ...localStorage }, { ...sessionStorage }])).not.toContain(token)

    await click(/^Revoke the Link link/)
    await userEvent.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Revoke link' }))
    expect(await within(rows()[0]!).findByText('Revoked')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^Revoke the/ })).not.toBeInTheDocument()

    await click('Close')
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(screen.getByRole('button', { name: 'Share' })).toHaveFocus()
    await click('Share')
    expect(await screen.findByRole('button', { name: 'Create link' })).toBeInTheDocument()
    expect(screen.queryByDisplayValue(url)).not.toBeInTheDocument()
  })

  it('UI-T-104: WhatsApp gets the buyer mobile and opens wa.me with noopener; SMS on a desktop offers the message', async () => {
    const { api, invoice } = await openShare()
    const open = vi.spyOn(window, 'open').mockReturnValue(null)
    await tab('WhatsApp')
    const mobile = screen.getByLabelText('Mobile number')
    expect(mobile).toHaveValue('9822200001')
    await userEvent.type(mobile, '1')
    await click('Prepare message')
    expect(await screen.findByText('Enter a 10 digit mobile number.')).toBeInTheDocument()
    await userEvent.type(mobile, '{Backspace}')
    await click('Prepare message')
    await userEvent.click(await screen.findByRole('button', { name: 'Open WhatsApp' }))
    expect(open).toHaveBeenCalledWith(expect.stringContaining('https://wa.me/919822200001?text='), '_blank', 'noopener')
    expect(api.posts(`POST /v1/sales-invoices/${invoice.id}/share-links`)[0]!.body).toEqual({ channel: 'whatsapp', mobile: '9822200001', expiresInDays: 30 })

    await tab('SMS')
    await click('Prepare message')
    expect(await screen.findByText('Open this on a phone or copy the message.')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Open SMS' })).not.toBeInTheDocument()
    const message = screen.getByLabelText<HTMLTextAreaElement>('Message').value
    expect(await copied('Copy message')).toHaveBeenCalledWith(message)
  })

  it('UI-T-104: SMS on a phone links to the sms: address', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue('Mozilla/5.0 (Linux; Android 15)')
    await openShare()
    await tab('SMS')
    await click('Prepare message')
    const link = await screen.findByRole('link', { name: 'Open SMS' })
    expect(link.getAttribute('href')).toMatch(/^sms:\+919822200001\?body=/)
    expect(link).toHaveAttribute('rel', 'noopener')
  })

  it('UI-T-104: email is sent to the buyer; a mail failure and the daily limit are said', async () => {
    const { api, invoice } = await openShare()
    await tab('Email')
    const to = screen.getByLabelText('To')
    expect(to).toHaveValue('accounts@lakshmi.example.test')
    await click('Send email')
    expect(await screen.findByText('Email sent.')).toBeInTheDocument()
    const post = api.posts(`POST /v1/sales-invoices/${invoice.id}/email`)[0]!
    expect(post.body).toEqual({ to: 'accounts@lakshmi.example.test', expiresInDays: 30 })
    expect(post.key).toBeTruthy()
    await waitFor(() => expect(rows()).toHaveLength(1))

    await userEvent.clear(to)
    await userEvent.type(to, 'nobody')
    await click('Send email')
    expect(await screen.findByText('Enter a valid email address.')).toBeInTheDocument()

    await userEvent.type(to, '@example.test')
    const link = { id: invoice.id, channel: 'email' as const, createdAt: new Date().toISOString(), expiresAt: new Date().toISOString(), openCount: 0 }
    server.use(http.post('*/v1/sales-invoices/:id/email', () => HttpResponse.json({ shareLink: link, sent: false }, { status: 202 })))
    await click('Send email')
    expect(await screen.findByText('The email could not be sent; copy the link instead.')).toBeInTheDocument()

    server.use(http.post('*/v1/sales-invoices/:id/email', () => problem(429, 'email-limit-reached', 'Too many')))
    await click('Send email')
    expect(await screen.findByText(/Daily email limit reached/)).toBeInTheDocument()

    server.use(http.post('*/v1/sales-invoices/:id/email', () => problem(429, 'rate-limited', 'Too many requests')))
    await click('Send email')
    expect(await screen.findByText(/Too many requests|Too many attempts|Try again/)).toBeInTheDocument()
    expect(screen.queryByText(/Daily email limit reached/)).not.toBeInTheDocument()
  })

  it('UI-T-104: after a mail failure a button goes to the Link tab, where a link can be made', async () => {
    const { invoice } = await openShare()
    const link = { id: invoice.id, channel: 'email' as const, createdAt: new Date().toISOString(), expiresAt: new Date().toISOString(), openCount: 0 }
    server.use(http.post('*/v1/sales-invoices/:id/email', () => HttpResponse.json({ shareLink: link, sent: false }, { status: 202 })))
    await tab('Email')
    await click('Send email')
    await userEvent.click(await screen.findByRole('button', { name: 'Get a link to copy' }))
    const linkTab = screen.getByRole('tab', { name: 'Link' })
    expect(linkTab).toHaveAttribute('aria-selected', 'true')
    expect(linkTab).toHaveFocus()
    await click('Create link')
    expect(await screen.findByLabelText('Share link')).toBeInTheDocument()
  })

  it('UI-T-104: a refused link and a failed list are said', async () => {
    const api = serveSales()
    const invoice = api.seed({ billType: 'cash', lines: [{ productId: productId(1), quantity: 1 }] })
    server.use(
      http.get('*/v1/sales-invoices/:id/share-links', () => problem(403, 'permission-denied', 'No')),
      http.post('*/v1/sales-invoices/:id/share-links', () => problem(403, 'permission-denied', 'No')),
    )
    renderApp(`/sales/invoices/${invoice.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Share' }))
    expect(await screen.findByRole('button', { name: 'Retry' })).toBeInTheDocument()
    await click('Create link')
    await waitFor(() => expect(screen.getAllByRole('alert').length).toBeGreaterThan(1))
    expect(screen.queryByLabelText('Share link')).not.toBeInTheDocument()
  })

  it('UI-T-104: staff with view only can print but not share', async () => {
    await openInvoice(salesGrants(['view']))
    expect(screen.getByRole('button', { name: 'Print / PDF' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Share' })).not.toBeInTheDocument()
  })
})
