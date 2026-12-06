import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { rateChanges, taxDefaults } from '@/test/masters-fixtures'
import { serveMasters } from '@/test/masters-server'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const at12 = () => ({ ...taxDefaults(), configured: true, cgstRate: 6, sgstRate: 6, igstRate: 12, version: 3 })

async function pickRate(name: string) {
  await userEvent.click(await screen.findByRole('combobox', { name: 'Default rate' }))
  await userEvent.click(await screen.findByRole('option', { name }))
}

const save = () => userEvent.click(screen.getByRole('button', { name: 'Save tax defaults' }))

async function openAt12() {
  const api = serveMasters()
  api.state.defaults = at12()
  renderApp('/settings/tax')
  await waitFor(() => expect(screen.getByRole('combobox', { name: 'Default rate' })).toHaveTextContent('GST 12%'))
  return api
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-041: TaxDefaultDialog', () => {
  it('UI-T-041: 12% to 18% is confirmed with old and new rate and the notice, sends the rate and version, and shows productsUpdated', async () => {
    const api = await openAt12()
    const sent: unknown[] = []
    server.use(
      http.put('*/v1/company/tax-defaults', async ({ request }) => {
        sent.push(await request.json())
        return HttpResponse.json({ ...at12(), cgstRate: 9, sgstRate: 9, igstRate: 18, version: 4, productsUpdated: 3 })
      }),
    )
    await pickRate('GST 18%')
    await save()
    const dialog = await screen.findByRole('alertdialog', { name: 'Change the default tax rate?' })
    expect(dialog).toHaveTextContent('Old rate: 12% (CGST 6 + SGST 6)')
    expect(dialog).toHaveTextContent('New rate: 18% (CGST 9 + SGST 9)')
    expect(dialog).toHaveTextContent('Products on the default rate follow it; products with their own rate keep it.')
    expect(sent).toHaveLength(0)

    // Esc keeps the choice and saves nothing; the focus returns to the button.
    await userEvent.keyboard('{Escape}')
    await waitFor(() => expect(screen.getByRole('button', { name: 'Save tax defaults' })).toHaveFocus())
    expect(sent).toHaveLength(0)

    await save()
    await userEvent.click(await screen.findByRole('button', { name: 'Change rate' }))
    expect(await screen.findByText(/Products that followed it:/)).toHaveTextContent('Products that followed it: 3.')
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(sent).toEqual([{ cgstRate: 9, sgstRate: 9, igstRate: 18, pricesIncludeTax: false, version: 3 }])
    expect(api.writes()).toHaveLength(0)
  })

  it('UI-T-041: a change of only the price setting is saved without the dialog', async () => {
    const api = await openAt12()
    await userEvent.click(screen.getByRole('switch', { name: 'Prices include tax' }))
    await save()
    await waitFor(() => expect(api.writes()).toHaveLength(1))
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(screen.queryByText(/Products that followed it/)).not.toBeInTheDocument()
  })

  it('UI-T-041: a version conflict closes the dialog and offers the latest record', async () => {
    await openAt12()
    server.use(http.put('*/v1/company/tax-defaults', () => problem(409, 'conflict-version', 'Changed.')))
    await pickRate('GST 18%')
    await save()
    await userEvent.click(await screen.findByRole('button', { name: 'Change rate' }))
    expect(await screen.findByText(/Changed by someone else, reload/)).toBeInTheDocument()
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
  })
})

describe('UI-T-073: RateHistory', () => {
  it('UI-T-073: two changes are listed newest first with who and when', async () => {
    const api = serveMasters()
    api.state.changes = rateChanges()
    renderApp('/settings/tax')
    await userEvent.click(await screen.findByRole('tab', { name: 'Rate history' }))
    const table = await screen.findByRole('table', { name: 'Tax rate changes' })
    const [, newest, oldest] = within(table).getAllByRole('row')
    expect(newest).toHaveTextContent(/4 Dec 2026.*Platform Owner \(login as\).*12% \(CGST 6 \+ SGST 6\).*18% \(CGST 9 \+ SGST 9\).*Company default.*3/)
    expect(oldest).toHaveTextContent(/1 Dec 2026.*Asha Verma.*Not set.*12% \(CGST 6 \+ SGST 6\)/)
    const asked = api.calls.find((entry) => entry.call === 'GET /v1/tax/rate-changes')
    expect(asked?.query.get('page')).toBe('1')
    expect(Date.now() - Date.parse(asked?.query.get('from') ?? '')).toBeLessThan(366 * 86_400_000)
  })

  it('UI-T-073: without changes an empty state is shown, to staff with tax:view too', async () => {
    serveMasters({ roleKind: 'staff', grants: [{ module: 'tax', actions: ['view'] }] })
    renderApp('/settings/tax?tab=history')
    expect(await screen.findByText('No rate changes in the last 12 months.')).toBeInTheDocument()
  })

  it('UI-T-073: a failed read offers Retry', async () => {
    serveMasters()
    server.use(http.get('*/v1/tax/rate-changes', () => problem(403, 'forbidden', 'You do not have access.'), { once: true }))
    renderApp('/settings/tax?tab=history')
    await userEvent.click(await screen.findByRole('button', { name: 'Retry' }))
    expect(await screen.findByText('No rate changes in the last 12 months.')).toBeInTheDocument()
  })
})
