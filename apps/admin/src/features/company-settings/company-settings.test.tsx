import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import type { components } from '@/api/schema'
import { staffPermissions } from '@/test/access-fixtures'
import { companyProfile, companySettings } from '@/test/company-setup-fixtures'
import { me, problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

type Schemas = components['schemas']

const LOGO = '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0501'

function serve() {
  const state = { profile: { ...companyProfile }, settings: { ...companySettings }, sent: [] as Record<string, unknown>[] }
  server.use(
    http.get('*/v1/company/profile', () => HttpResponse.json(state.profile)),
    http.patch('*/v1/company/profile', async ({ request }) => {
      const body = (await request.json()) as Schemas['CompanyProfileUpdate']
      state.sent.push(body)
      state.profile = { ...state.profile, ...(body as Partial<Schemas['CompanyProfile']>), version: state.profile.version + 1 }
      return HttpResponse.json(state.profile)
    }),
    http.get('*/v1/company/settings', () => HttpResponse.json(state.settings)),
    http.patch('*/v1/company/settings', async ({ request }) => {
      const body = (await request.json()) as Schemas['CompanySettingsUpdate']
      state.sent.push(body)
      const { bankAccountNumber, bankName, branch, ifsc, accountHolder, ...rest } = body
      state.settings = {
        ...state.settings,
        ...(rest as Partial<Schemas['CompanySettings']>),
        bank: {
          ...state.settings.bank,
          ...(bankName !== undefined && { bankName }),
          ...(branch !== undefined && { branch }),
          ...(ifsc !== undefined && { ifsc }),
          ...(accountHolder !== undefined && { accountHolder }),
          ...(bankAccountNumber && { accountNumber: { configured: true, last4: bankAccountNumber.slice(-4) } }),
        },
        version: state.settings.version + 1,
      }
      return HttpResponse.json(state.settings)
    }),
    http.post('*/v1/files', () => HttpResponse.json({ id: LOGO, purpose: 'company-logo', contentType: 'image/png', sizeBytes: 3 }, { status: 201 })),
    http.get('*/v1/files/:fileId', () => HttpResponse.arrayBuffer(new Uint8Array([1, 2, 3]).buffer, { headers: { 'Content-Type': 'image/png' } })),
  )
  return state
}

const inputs = (element: HTMLElement) => element.querySelectorAll('input, select, textarea, button')

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-034: SettingsTabs', () => {
  it('UI-T-034: the stock rules show FEFO and no negative stock with nothing to change them', async () => {
    serve()
    renderApp('/settings/company?tab=stock-rules')
    const rules = await screen.findByRole('region', { name: 'Fixed stock rules' })
    expect(within(rules).getByText('First expiry, first out (FEFO)')).toBeInTheDocument()
    expect(within(rules).getByText('No negative stock')).toBeInTheDocument()
    expect(within(rules).getAllByText('Always on')).toHaveLength(2)
    expect(inputs(rules)).toHaveLength(0)
    expect(screen.getByRole('combobox', { name: 'Raw material cost basis' })).toBeInTheDocument()
    expect(screen.getByText('Used from Phase 4.')).toBeInTheDocument()
  })

  it('UI-T-034: a staff user gets the 403 page and no menu entry, and nothing is read', async () => {
    let reads = 0
    server.use(
      http.get('*/v1/me', () => HttpResponse.json({ ...me, roleKind: 'staff' })),
      http.get('*/v1/me/permissions', () => HttpResponse.json(staffPermissions([{ module: 'staff', actions: ['view'] }]))),
      http.get('*/v1/company/profile', () => (reads++, HttpResponse.json(companyProfile))),
    )
    renderApp('/settings/company')
    expect(await screen.findByRole('heading', { name: 'No access' })).toBeInTheDocument()
    await screen.findByRole('link', { name: 'Staff' })
    expect(screen.queryByRole('link', { name: 'Company' })).not.toBeInTheDocument()
    expect(reads).toBe(0)
  })

  it('UI-T-034: a load failure offers Retry', async () => {
    let fail = true
    server.use(http.get('*/v1/company/settings', () => (fail ? problem(500, 'unexpected', 'Boom') : HttpResponse.json(companySettings))))
    renderApp('/settings/company?tab=session')
    const retry = await screen.findByRole('button', { name: 'Retry' })
    fail = false
    await userEvent.click(retry)
    expect(await screen.findByLabelText('Sign out after inactivity (minutes)')).toHaveValue('')
  })
})

describe('UI-T-067: SettingsTabs', () => {
  it('UI-T-067: GSTIN and PAN are read-only text; an uploaded logo is previewed, saved alone and can be removed', async () => {
    const state = serve()
    renderApp('/settings/company')
    const registration = await screen.findByRole('region', { name: 'Registration details' })
    expect(within(registration).getByText(companyProfile.gstin)).toBeInTheDocument()
    expect(within(registration).getByText(companyProfile.pan)).toBeInTheDocument()
    expect(within(registration).getByText('Changed by Kalagee support.')).toBeInTheDocument()
    expect(inputs(registration)).toHaveLength(0)

    await userEvent.upload(screen.getByLabelText('Logo'), new File([new Uint8Array(3)], 'logo.png', { type: 'image/png' }))
    expect(await screen.findByRole('img', { name: 'Logo preview' })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Save profile' }))
    await waitFor(() => expect(state.sent).toEqual([{ logoFileId: LOGO, version: 7 }]))
    await userEvent.click(await screen.findByRole('button', { name: 'Remove logo' }))
    await userEvent.click(screen.getByRole('button', { name: 'Save profile' }))
    await waitFor(() => expect(state.sent[1]).toEqual({ logoFileId: null, version: 8 }))
  })

  it('UI-T-067: a saved account number shows only its end; the replacement is sent once and not kept', async () => {
    const state = serve()
    const { queryClient } = renderApp('/settings/company?tab=bank')
    expect(await screen.findByText('Saved, ends in 4321')).toBeInTheDocument()
    expect(screen.queryByLabelText('Account number')).not.toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Replace Account number' }))
    const input = screen.getByLabelText('Account number')
    expect(input).toHaveValue('')
    expect(input).toHaveAttribute('type', 'password')
    expect(input).toHaveAttribute('autocomplete', 'off')
    await userEvent.type(input, '123456789098765')
    await userEvent.click(screen.getByRole('button', { name: 'Save bank details' }))

    expect(await screen.findByText('Saved, ends in 8765')).toBeInTheDocument()
    expect(screen.queryByLabelText('Account number')).not.toBeInTheDocument()
    expect(state.sent).toEqual([{ bankAccountNumber: '123456789098765', version: 3 }])
    await waitFor(() => {
      const cached = [
        queryClient.getQueryCache().getAll().map((query) => query.state.data),
        queryClient.getMutationCache().getAll().map((mutation) => mutation.state),
      ]
      expect(JSON.stringify(cached)).not.toContain('123456789098765')
    })
    await userEvent.click(screen.getByRole('button', { name: 'Replace Account number' }))
    expect(screen.getByLabelText('Account number')).toHaveValue('')
  })

  it('UI-T-067: a wrong IFSC is a field error and nothing is sent', async () => {
    const state = serve()
    renderApp('/settings/company?tab=bank')
    const ifsc = await screen.findByLabelText('IFSC')
    await userEvent.clear(ifsc)
    await userEvent.type(ifsc, 'ABCD1234567')
    await userEvent.click(screen.getByRole('button', { name: 'Save bank details' }))
    expect(await screen.findByText('Enter an 11-character IFSC, for example ABCD0123456.')).toBeInTheDocument()
    expect(ifsc).toHaveAttribute('aria-invalid', 'true')
    expect(state.sent).toEqual([])
  })

  it('UI-T-067: a refused save empties the account number; a version conflict reloads the latest record', async () => {
    serve()
    server.use(http.patch('*/v1/company/settings', () => problem(409, 'conflict-version', 'Changed')))
    renderApp('/settings/company?tab=bank')
    await userEvent.click(await screen.findByRole('button', { name: 'Replace Account number' }))
    await userEvent.type(screen.getByLabelText('Account number'), '123456789')
    const branch = screen.getByLabelText('Branch')
    await userEvent.clear(branch)
    await userEvent.type(branch, 'Satellite')
    await userEvent.click(screen.getByRole('button', { name: 'Save bank details' }))
    expect(await screen.findByText('Changed by someone else, reload.')).toBeInTheDocument()
    expect(screen.getByLabelText('Account number')).toHaveValue('')
    expect(branch).toHaveValue('Satellite')
    await userEvent.click(screen.getByRole('button', { name: 'Reload' }))
    await waitFor(() => expect(branch).toHaveValue('Navrangpura'))
  })

  it('UI-T-067: edits that normalise to no change go back to the saved values and say so', async () => {
    const state = serve()
    renderApp('/settings/company?tab=bank')
    const branch = await screen.findByLabelText('Branch')
    await userEvent.type(branch, '  ')
    await userEvent.click(screen.getByRole('button', { name: 'Save bank details' }))
    expect(await screen.findByText('Nothing has changed.')).toBeInTheDocument()
    expect(branch).toHaveValue('Navrangpura')
    expect(state.sent).toEqual([])
  })

  it('UI-T-067: unsaved changes ask before the tab changes', async () => {
    serve()
    const { router } = renderApp('/settings/company?tab=invoices')
    const prefix = await screen.findByLabelText('Invoice prefix')
    await userEvent.clear(prefix)
    await userEvent.type(prefix, 'SF')
    await userEvent.click(screen.getByRole('tab', { name: 'Session' }))
    const dialog = await screen.findByRole('alertdialog', { name: 'Discard unsaved changes?' })
    await userEvent.click(within(dialog).getByRole('button', { name: 'Keep editing' }))
    expect(router.state.location.search).toBe('?tab=invoices')
    expect(prefix).toHaveValue('SF')
    await userEvent.click(screen.getByRole('tab', { name: 'Session' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Discard changes' }))
    await waitFor(() => expect(router.state.location.search).toBe('?tab=session'))
  })

  it('UI-T-067: alert days and the approval value save as numbers, longest notice first', async () => {
    const state = serve()
    renderApp('/settings/company?tab=alerts')
    const first = await screen.findByLabelText('Alert 1 (days before)')
    await userEvent.clear(first)
    await userEvent.type(first, '15')
    await userEvent.click(screen.getByRole('button', { name: 'Save alert settings' }))
    expect(await screen.findByText('This number is already in the list.')).toBeInTheDocument()
    await userEvent.clear(first)
    await userEvent.type(first, '3')
    await userEvent.click(screen.getByRole('button', { name: 'Save alert settings' }))
    await waitFor(() => expect(state.sent).toEqual([{ expiryAlertDays: [15, 7, 3], version: 3 }]))
    expect(screen.getByRole('link', { name: 'Your own email notification settings' })).toHaveAttribute('href', '/profile')
  })
})
