import { cleanup, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { taxDefaults } from '@/test/masters-fixtures'
import { serveMasters } from '@/test/masters-server'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { workedExample } from './tax-values'

const staffView = { roleKind: 'staff' as const, grants: [{ module: 'tax', actions: ['view' as const] }] }
const saved = { ...taxDefaults(), configured: true, cgstRate: 6, sgstRate: 6, igstRate: 12, pricesIncludeTax: true, version: 1 }

async function pickRate(name: string) {
  await userEvent.click(await screen.findByRole('combobox', { name: 'Default rate' }))
  await userEvent.click(await screen.findByRole('option', { name }))
}

function expectSplit(cgst: string, sgst: string, igst: string) {
  expect(screen.getByLabelText('CGST (%)')).toHaveValue(cgst)
  expect(screen.getByLabelText('SGST (%)')).toHaveValue(sgst)
  expect(screen.getByLabelText('IGST (%)')).toHaveValue(igst)
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-071: TaxSettings', () => {
  it('UI-T-071: 12% fills 6 / 6 / 12, is saved, and the same values show after reopening', async () => {
    const api = serveMasters()
    const { router } = renderApp('/settings/tax')
    expect(await screen.findByText('Tax defaults not set.')).toBeInTheDocument()
    expect(screen.getByText('India GST')).toBeInTheDocument()
    expect(screen.getByText(/currency INR/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Save tax defaults' }))
    expect(await screen.findByText('Choose the default rate.')).toBeInTheDocument()
    expect(api.writes()).toHaveLength(0)
    await pickRate('GST 12%')
    expectSplit('6', '6', '12')
    expect(screen.getByText('Price 100 plus tax → taxable 100.00 + CGST 6.00 + SGST 6.00 = 112.00 to pay')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('switch', { name: 'Prices include tax' }))
    expect(screen.getByText('Price 112 incl. tax → taxable 100.00 + CGST 6.00 + SGST 6.00')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Save tax defaults' }))
    await waitFor(() => expect(screen.queryByText('Tax defaults not set.')).not.toBeInTheDocument())
    expect(api.writes()[0]?.body).toEqual({ cgstRate: 6, sgstRate: 6, igstRate: 12, pricesIncludeTax: true, version: 0 })

    // Saved: leaving asks nothing, and reopening (a new query cache, so the server is read again) shows the same values.
    await router.navigate('/')
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    cleanup()
    renderApp('/settings/tax')
    await waitFor(() => expect(screen.getByRole('combobox', { name: 'Default rate' })).toHaveTextContent('GST 12%'))
    expectSplit('6', '6', '12')
    expect(screen.getByRole('switch', { name: 'Prices include tax' })).toBeChecked()
  })

  it('UI-T-071: staff with tax:view see a read-only form', async () => {
    serveMasters(staffView)
    // The contract admits only the Company Admin to this read today; the page shows the form whenever it is answered.
    server.use(http.get('*/v1/company/tax-defaults', () => HttpResponse.json(saved)))
    renderApp('/settings/tax')
    await waitFor(() => expect(screen.getByRole('combobox', { name: 'Default rate' })).toHaveTextContent('GST 12%'))
    expect(screen.getByRole('combobox', { name: 'Default rate' })).toBeDisabled()
    expect(screen.getByRole('switch', { name: 'Prices include tax' })).toBeDisabled()
    expectSplit('6', '6', '12')
    expect(screen.queryByRole('button', { name: 'Save tax defaults' })).not.toBeInTheDocument()
  })

  it('UI-T-071: a refused read (the contract admits the Company Admin only) keeps the HSN lookup and says why', async () => {
    serveMasters(staffView)
    renderApp('/settings/tax')
    expect(await screen.findByText("The company's default tax is shown to the Company Admin only.")).toBeInTheDocument()
    expect(screen.queryByRole('form', { name: 'Default tax' })).not.toBeInTheDocument()
    expect(await screen.findByRole('table', { name: 'HSN codes' })).toBeInTheDocument()
  })

  it('UI-T-071: without tax:view the page is refused', async () => {
    serveMasters({ roleKind: 'staff', grants: [] })
    renderApp('/settings/tax')
    expect(await screen.findByText("You don't have access to this page.")).toBeInTheDocument()
  })

  it('UI-T-071: a rate outside the tax master is a field error; a version conflict reloads', async () => {
    const api = serveMasters()
    server.use(http.put('*/v1/company/tax-defaults', () => problem(422, 'rate-not-in-tax-master', 'Not a rate.'), { once: true }))
    renderApp('/settings/tax')
    await pickRate('GST 18%')
    await userEvent.click(screen.getByRole('button', { name: 'Save tax defaults' }))
    expect(await screen.findByText('This rate is not part of the tax system. Choose another one.')).toBeInTheDocument()
    api.state.defaults = { ...saved }
    await userEvent.click(screen.getByRole('button', { name: 'Save tax defaults' }))
    expect(await screen.findByText(/Changed by someone else, reload/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Reload' }))
    await waitFor(() => expect(screen.getByRole('combobox', { name: 'Default rate' })).toHaveTextContent('GST 12%'))
  })

  it('UI-T-071: unsaved changes ask before leaving', async () => {
    serveMasters()
    const { router } = renderApp('/settings/tax')
    await pickRate('GST 5%')
    void router.navigate('/')
    expect(await screen.findByRole('alertdialog')).toHaveTextContent('Discard unsaved changes?')
  })

  it('UI-T-071: the HSN lookup searches by code or words on the server and pages', async () => {
    const api = serveMasters()
    renderApp('/settings/tax')
    const table = await screen.findByRole('table', { name: 'HSN codes' })
    expect(within(table).getByText('0801')).toBeInTheDocument()
    expect(screen.getByText('Page 1 of 2 (27 in total)')).toBeInTheDocument()
    await userEvent.type(screen.getByLabelText('Search HSN codes'), 'turmeric')
    await waitFor(() => expect(screen.getByText('Page 1 of 1 (1 in total)')).toBeInTheDocument())
    expect(api.calls.some((entry) => entry.query.get('q') === 'turmeric')).toBe(true)
    await userEvent.clear(screen.getByLabelText('Search HSN codes'))
    await userEvent.type(screen.getByLabelText('Search HSN codes'), '99')
    expect(await screen.findByText('No HSN codes match the search.')).toBeInTheDocument()
  })

  it.each([
    [0.25, true, 'Price 100.25 incl. tax → taxable 100.00 + CGST 0.13 + SGST 0.12'],
    [3, false, 'Price 100 plus tax → taxable 100.00 + CGST 1.50 + SGST 1.50 = 103.00 to pay'],
  ])('UI-T-071: the worked example of %s%% adds up to the paisa', (rate, inclusive, text) => {
    expect(workedExample(rate, inclusive)).toBe(text)
  })
})
