import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import type { components } from '@/api/schema'
import { staffPermissions } from '@/test/access-fixtures'
import { keyErrors, masterConfiguration, saveFeature } from '@/test/company-setup-fixtures'
import { me, problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

type Schemas = components['schemas']

function serve(change: (config: Schemas['MasterConfiguration']) => void = () => {}) {
  const config = masterConfiguration()
  change(config)
  const sent: { code: string; body: Schemas['MasterConfigurationFeatureUpdate'] }[] = []
  server.use(
    http.get('*/v1/company/master-configuration', () => HttpResponse.json(config)),
    http.put('*/v1/company/master-configuration/:code', async ({ request, params }) => {
      const body = (await request.json()) as Schemas['MasterConfigurationFeatureUpdate']
      sent.push({ code: String(params.code), body })
      const errors = keyErrors(body)
      if (errors) return problem(400, 'validation-failed', 'Not valid', { errors })
      const index = config.features.findIndex((f) => f.code === params.code)
      config.features[index] = saveFeature(config.features[index], body, config.ecommerceInPlan)
      return HttpResponse.json(config.features[index])
    }),
  )
  return sent
}

const row = (name: string) => within(screen.getByRole('switch', { name }).closest('tr') as HTMLElement)

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-035: MasterConfiguration', () => {
  it('UI-T-035: WhatsApp switched on without keys stays inactive and says keys are needed', async () => {
    const sent = serve()
    renderApp('/settings/master-configuration')
    const whatsapp = await screen.findByRole('switch', { name: 'WhatsApp' })
    expect(whatsapp).not.toBeChecked()
    await userEvent.click(whatsapp)
    expect(await row('WhatsApp').findByText('Keys needed')).toBeInTheDocument()
    expect(row('WhatsApp').getByText('Inactive')).toBeInTheDocument()
    expect(whatsapp).toBeChecked()
    expect(sent).toEqual([{ code: 'whatsapp', body: { enabled: true, version: 0 } }])
  })

  it('UI-T-035: with nothing saved, switching WhatsApp on says that details and keys are needed', async () => {
    serve((config) => {
      config.features[0] = { ...config.features[0], settings: {} }
    })
    renderApp('/settings/master-configuration')
    await userEvent.click(await screen.findByRole('switch', { name: 'WhatsApp' }))
    expect(await row('WhatsApp').findByText('Details and keys needed')).toBeInTheDocument()
    expect(await screen.findByText('WhatsApp switched on. It stays inactive: Details and keys needed.')).toBeInTheDocument()
  })

  it('UI-T-035: a staff user with every permission gets the 403 page and no menu entry', async () => {
    let reads = 0
    server.use(
      http.get('*/v1/me', () => HttpResponse.json({ ...me, roleKind: 'staff' })),
      http.get('*/v1/me/permissions', () => HttpResponse.json(staffPermissions([{ module: 'staff', actions: ['view', 'create', 'edit'] }]))),
      http.get('*/v1/company/master-configuration', () => (reads++, HttpResponse.json(masterConfiguration()))),
    )
    renderApp('/settings/master-configuration')
    expect(await screen.findByRole('heading', { name: 'No access' })).toBeInTheDocument()
    await screen.findByRole('link', { name: 'Staff' })
    expect(screen.queryByRole('link', { name: 'Master Configuration' })).not.toBeInTheDocument()
    expect(reads).toBe(0)
  })

  it('UI-T-035: a version conflict on a switch offers Reload', async () => {
    serve()
    server.use(http.put('*/v1/company/master-configuration/:code', () => problem(409, 'conflict-version', 'Changed')))
    renderApp('/settings/master-configuration')
    await userEvent.click(await screen.findByRole('switch', { name: 'Payroll' }))
    expect(await screen.findByText('Payroll was not changed. Changed by someone else, reload.')).toBeInTheDocument()
    expect(screen.getByRole('switch', { name: 'Payroll' })).not.toBeChecked()
    await userEvent.click(screen.getByRole('button', { name: 'Reload' }))
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument())
  })
})

describe('UI-T-068: MasterConfiguration sheet', () => {
  const KEY = 'dummy-key-value-98765'

  it('UI-T-068: saved keys come back as the last four characters only and are not cached', async () => {
    const sent = serve()
    const { queryClient } = renderApp('/settings/master-configuration')
    const configure = await screen.findByRole('button', { name: 'Configure WhatsApp' })
    await userEvent.click(configure)
    let sheet = within(await screen.findByRole('dialog'))
    const input = sheet.getByLabelText('API key')
    expect(input).toHaveAttribute('type', 'password')
    expect(input).toHaveAttribute('autocomplete', 'off')
    await userEvent.type(input, KEY)
    await userEvent.click(sheet.getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(sent[0].body).toEqual({ enabled: false, version: 0, settings: { provider: 'Example Chat', senderId: '100000000001' }, secrets: [{ name: 'apiKey', value: KEY }] })
    await waitFor(() => expect(configure).toHaveFocus())

    await userEvent.click(configure)
    sheet = within(await screen.findByRole('dialog'))
    expect(sheet.getByText('Saved, ends in 8765')).toBeInTheDocument()
    expect(sheet.queryByLabelText('API key')).not.toBeInTheDocument()
    await userEvent.click(sheet.getByRole('button', { name: 'Replace API key' }))
    expect(sheet.getByLabelText('API key')).toHaveValue('')
    await waitFor(() => {
      const cached = [
        queryClient.getQueryCache().getAll().map((query) => query.state.data),
        queryClient.getMutationCache().getAll().map((mutation) => mutation.state),
      ]
      expect(JSON.stringify(cached)).not.toContain(KEY)
    })
  })

  it('UI-T-068: a refused key is marked on its field and emptied', async () => {
    serve()
    server.use(
      http.put('*/v1/company/master-configuration/:code', () =>
        problem(400, 'validation-failed', 'Not valid', { errors: { 'secrets[0].value': ['This key was not accepted.'] } }),
      ),
    )
    renderApp('/settings/master-configuration')
    await userEvent.click(await screen.findByRole('button', { name: 'Configure SMS' }))
    const sheet = within(await screen.findByRole('dialog'))
    await userEvent.type(sheet.getByLabelText('API key'), 'dummy-value-1')
    await userEvent.click(sheet.getByRole('button', { name: 'Save' }))
    expect(await sheet.findByText('This key was not accepted.')).toBeInTheDocument()
    expect(sheet.getByLabelText('API key')).toHaveValue('')
  })

  it('UI-T-068: keys follow the server rules before anything is sent; the hints say them', async () => {
    const sent = serve((config) => (config.ecommerceInPlan = true))
    renderApp('/settings/master-configuration')
    await userEvent.click(await screen.findByRole('button', { name: 'Configure Store Razorpay payments' }))
    const sheet = within(await screen.findByRole('dialog'))
    const id = sheet.getByLabelText('Key ID')
    const secretKey = sheet.getByLabelText('Key secret')
    expect(id).toHaveAccessibleDescription(/Starts with rzp_test_ or rzp_live_, 8 to 500 characters without spaces\./)
    expect(secretKey).toHaveAccessibleDescription(/Use 8 to 500 characters without spaces\./)
    await userEvent.type(id, 'dummy-key-id')
    await userEvent.type(secretKey, 'short12')
    await userEvent.type(sheet.getByLabelText('Webhook secret'), 'with a space')
    await userEvent.click(sheet.getByRole('button', { name: 'Save' }))
    expect(await sheet.findByText('The key id starts with rzp_test_ or rzp_live_.')).toBeInTheDocument()
    expect(sheet.getAllByText('Enter 8 to 500 characters without spaces.')).toHaveLength(2)
    expect(sent).toEqual([])
    for (const [input, value] of [[id, 'rzp_live_dummy1'], [secretKey, 'dummy-12'], [sheet.getByLabelText('Webhook secret'), 'dummy-34']] as const) {
      await userEvent.clear(input)
      await userEvent.type(input, value)
    }
    await userEvent.click(sheet.getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(sent).toHaveLength(1)
  })

  it('UI-T-068: a feature outside the plan cannot be switched on; default tax is managed in Tax settings', async () => {
    const sent = serve((config) => {
      // Switched on earlier, then the plan lost eCommerce.
      config.features[4] = { ...config.features[4], enabled: true, inactiveReason: 'not-in-plan' }
    })
    renderApp('/settings/master-configuration')
    expect(await screen.findByRole('switch', { name: 'Custom domain' })).toBeDisabled()
    const cod = screen.getByRole('switch', { name: 'Cash on delivery' })
    for (const name of ['Cash on delivery', 'Custom domain']) expect(row(name).getByText('Not in your plan')).toBeInTheDocument()
    // Already on: switching off is always allowed; after that it cannot be switched on again.
    expect(cod).toBeEnabled()
    await userEvent.click(cod)
    await waitFor(() => expect(cod).not.toBeChecked())
    await waitFor(() => expect(cod).toBeDisabled())
    expect(sent).toEqual([{ code: 'cod', body: { enabled: false, version: 0 } }])
    expect(screen.getByRole('switch', { name: 'Default company tax' })).toBeDisabled()
    expect(row('Default company tax').getByRole('link', { name: 'Tax settings' })).toHaveAttribute('href', '/settings/tax')
    expect(screen.queryByRole('button', { name: 'Configure Default company tax' })).not.toBeInTheDocument()
  })

  it('UI-T-068: without a secret store the key inputs are disabled and a notice says why', async () => {
    serve((config) => (config.secretStoreConfigured = false))
    renderApp('/settings/master-configuration')
    expect(await screen.findByText("Keys cannot be saved yet: the platform's secret store is not set up.")).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Configure WhatsApp' }))
    const sheet = within(await screen.findByRole('dialog'))
    expect(sheet.getByLabelText('API key')).toBeDisabled()
    expect(sheet.getByText("Keys cannot be saved yet: the platform's secret store is not set up.")).toBeInTheDocument()
    expect(sheet.getByLabelText('Provider')).toBeEnabled()
  })

  it('UI-T-068: the CA pack needs one address that is not a copy', async () => {
    const sent = serve()
    renderApp('/settings/master-configuration')
    await userEvent.click(await screen.findByRole('button', { name: 'Configure Monthly CA pack' }))
    const sheet = within(await screen.findByRole('dialog'))
    await userEvent.click(sheet.getByRole('button', { name: 'Add email' }))
    await userEvent.type(sheet.getByLabelText('Email 1'), 'ca@example.test')
    await userEvent.click(sheet.getByRole('checkbox', { name: /Copy \(CC\) only/ }))
    await userEvent.click(sheet.getByRole('button', { name: 'Save' }))
    expect(await sheet.findByText('At least one address must not be a copy (CC).')).toBeInTheDocument()
    expect(sent).toEqual([])
    await userEvent.click(sheet.getByRole('checkbox', { name: /Copy \(CC\) only/ }))
    await userEvent.click(sheet.getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(sent[0]?.body.settings?.caEmails).toEqual([{ address: 'ca@example.test', cc: false }]))
  })
})
