import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { supplierId } from '@/test/masters-fixtures'
import { serveMasters } from '@/test/masters-server'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const BANYAN = `/masters/suppliers/${supplierId(1)}`
const state = () => screen.getByRole('combobox', { name: 'State' })

async function choose(combobox: string, option: string | RegExp) {
  await waitFor(() => expect(screen.getByRole('combobox', { name: combobox })).toBeEnabled())
  await userEvent.click(screen.getByRole('combobox', { name: combobox }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}

const create = () => userEvent.click(screen.getByRole('button', { name: 'Create supplier' }))

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-040: SupplierForm, an invalid GSTIN', () => {
  it('UI-T-040: is a field error on blur, and nothing is sent', async () => {
    const api = serveMasters()
    renderApp('/masters/suppliers/new')
    await userEvent.type(await screen.findByLabelText('Name'), 'Cedar Traders')
    await userEvent.type(screen.getByLabelText('GSTIN'), '24AAAAA0000A1Z5')
    await userEvent.tab()
    expect(await screen.findByText('The check character of the GSTIN is wrong. Check the number.')).toBeInTheDocument()
    expect(screen.getByLabelText('GSTIN')).toHaveAttribute('aria-invalid', 'true')
    await choose('State', 'Gujarat')
    await create()
    await waitFor(() => expect(screen.getByLabelText('GSTIN')).toHaveFocus())
    expect(api.writes()).toHaveLength(0)
  })
})

describe('UI-T-070: SupplierForm', () => {
  it('UI-T-070: a valid GSTIN sets Gujarat and locks the state; clearing it makes the state editable', async () => {
    serveMasters()
    renderApp('/masters/suppliers/new')
    const gstin = await screen.findByLabelText('GSTIN')
    await userEvent.type(gstin, '24aaaaa0000a1z8')
    expect(gstin).toHaveValue('24AAAAA0000A1Z8')
    await waitFor(() => expect(state()).toHaveTextContent('Gujarat'))
    expect(state()).toBeDisabled()
    expect(screen.getByText('Taken from the GSTIN.')).toBeInTheDocument()
    await userEvent.clear(gstin)
    await waitFor(() => expect(state()).toBeEnabled())
    await choose('State', 'Maharashtra')
    expect(state()).toHaveTextContent('Maharashtra')
  })

  it('UI-T-070: a taken GSTIN or name is shown on its field', async () => {
    const api = serveMasters()
    renderApp('/masters/suppliers/new')
    await userEvent.type(await screen.findByLabelText('Name'), 'Cedar Traders')
    await userEvent.type(screen.getByLabelText('GSTIN'), '24BBBBB1111B1ZT')
    await create()
    expect(await screen.findByText('Another supplier already has this GSTIN.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByLabelText('GSTIN')).toHaveFocus())
    server.use(http.post('*/v1/suppliers', () => problem(409, 'supplier-name-taken', 'The name is taken.'), { once: true }))
    await create()
    expect(await screen.findByText('Another supplier already has this name.')).toBeInTheDocument()
    expect(api.writes()[0]?.body).toMatchObject({ gstin: '24BBBBB1111B1ZT', stateCode: '24', paymentTermsDays: 0, active: true })
  })

  it('UI-T-070: without a GSTIN the state is required; a saved supplier returns to the list without a discard prompt', async () => {
    const api = serveMasters()
    const { router } = renderApp('/masters/suppliers/new')
    await userEvent.type(await screen.findByLabelText('Name'), 'Cedar Traders')
    await userEvent.clear(screen.getByLabelText('Payment terms (days)'))
    await userEvent.type(screen.getByLabelText('Payment terms (days)'), '999')
    await userEvent.type(screen.getByLabelText('Pincode'), '12')
    await create()
    expect(await screen.findByText('Choose the state.')).toBeInTheDocument()
    expect(screen.getByText('Enter a number of days from 0 to 365.')).toBeInTheDocument()
    expect(screen.getByText('Enter a 6-digit pincode.')).toBeInTheDocument()
    expect(api.writes()).toHaveLength(0)
    await userEvent.clear(screen.getByLabelText('Payment terms (days)'))
    await userEvent.type(screen.getByLabelText('Payment terms (days)'), '45')
    await userEvent.clear(screen.getByLabelText('Pincode'))
    await choose('State', 'Maharashtra')
    await create()
    await waitFor(() => expect(router.state.location.pathname).toBe('/masters/suppliers'))
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(await screen.findByRole('link', { name: 'Cedar Traders' })).toBeInTheDocument()
    expect(api.writes()[0]?.body).toMatchObject({ name: 'Cedar Traders', gstin: null, stateCode: '27', paymentTermsDays: 45, contactPerson: null })
    expect(api.writes()[0]?.key).toBeTruthy()
  })

  it('UI-T-070: an edit sends the version; unsaved changes ask before leaving; a conflict offers the latest record', async () => {
    const api = serveMasters()
    const { router } = renderApp(BANYAN)
    const contact = await screen.findByLabelText('Contact person')
    expect(state()).toBeDisabled()
    await userEvent.clear(contact)
    await userEvent.type(contact, 'Arun Das')
    await userEvent.click(screen.getByRole('link', { name: 'Cancel' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Keep editing' }))
    expect(router.state.location.pathname).toBe(BANYAN)
    Object.assign(api.state.suppliers[0] ?? {}, { phone: '+91 79 4999 0000', version: 5 })
    await userEvent.click(screen.getByRole('button', { name: 'Save supplier' }))
    expect(await screen.findByText(/Changed by someone else, reload/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Reload' }))
    await waitFor(() => expect(screen.getByLabelText('Phone')).toHaveValue('+91 79 4999 0000'))
    await userEvent.click(screen.getByRole('switch', { name: 'Active' }))
    await userEvent.click(screen.getByRole('button', { name: 'Save supplier' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/masters/suppliers'))
    expect(api.writes().at(-1)?.body).toMatchObject({ version: 5, active: false })
  })
})

describe('UI-T-070: Suppliers list and permissions', () => {
  it('UI-T-070: lists suppliers, filters by status and search on the server, and shows the empty state', async () => {
    const api = serveMasters()
    renderApp('/masters/suppliers')
    const table = await screen.findByRole('table', { name: 'Suppliers' })
    expect(within(table).getByText('Inactive')).toBeInTheDocument()
    expect(within(table).getByText('30 days')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^Delete/ })).not.toBeInTheDocument()
    await choose('Status', 'Inactive')
    await waitFor(() => expect(screen.queryByRole('link', { name: 'Banyan Packaging Works' })).not.toBeInTheDocument())
    expect(api.calls.some((entry) => entry.query.get('active') === 'false')).toBe(true)
    await userEvent.type(screen.getByLabelText('Search'), 'zzz')
    expect(await screen.findByText('No suppliers match these filters.')).toBeInTheDocument()
  })

  it('UI-T-070: with suppliers:view only the form is read-only and adding is refused', async () => {
    serveMasters({ roleKind: 'staff', grants: [{ module: 'suppliers', actions: ['view'] }] })
    const { router } = renderApp(BANYAN)
    expect(await screen.findByLabelText('Name')).toBeDisabled()
    expect(screen.getByRole('switch', { name: 'Active' })).toBeDisabled()
    expect(screen.queryByRole('button', { name: 'Save supplier' })).not.toBeInTheDocument()
    await router.navigate('/masters/suppliers/new')
    expect(await screen.findByText("You don't have access to this page.")).toBeInTheDocument()
  })

  it('UI-T-070: an unknown supplier is an error with Retry', async () => {
    serveMasters()
    renderApp(`/masters/suppliers/${supplierId(99)}`)
    expect(await screen.findByText(/The supplier could not be loaded/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument()
  })
})
