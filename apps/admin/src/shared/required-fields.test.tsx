// UI-T-064 and UI-T-065: required marks and the highlight (UI-062, DES-013). The asterisk itself is CSS: its look and
// the accessible name in a real browser are checked by e2e/theme.spec.ts.
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { page, superAdminPermissions } from '@/test/access-fixtures'
import { company, superAdminMe } from '@/test/company-fixtures'
import { tokenResponse } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'

/** True when the title carries the generated asterisk. */
const marked = (title: string) => screen.getByText(title, { selector: 'label, label *, legend, legend *' }).closest('[data-required-mark]') !== null

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('FormField (UI-T-064)', () => {
  it('UI-T-064: only a required field is marked and announced as required, and its name is the plain title', () => {
    render(
      <>
        <FormField label="Name" required>
          {(control) => <Input {...control} />}
        </FormField>
        <FormField label="Nickname">{(control) => <Input {...control} />}</FormField>
      </>,
    )
    const name = screen.getByRole('textbox', { name: 'Name' })
    expect(name).toHaveAttribute('aria-required', 'true')
    expect(name).not.toHaveAttribute('required')
    expect(marked('Name')).toBe(true)
    expect(screen.getByText('Name').closest('label')?.textContent).toBe('Name')
    expect(screen.getByRole('textbox', { name: 'Nickname' })).not.toHaveAttribute('aria-required')
    expect(marked('Nickname')).toBe(false)
  })

  it('UI-T-064: highlighted only after the field is left or the form is sent, and nothing is sent', async () => {
    let calls = 0
    server.use(http.post('*/v1/auth/login', () => (calls++, HttpResponse.json(tokenResponse()))))
    renderApp('/login', { signedIn: false })
    const identifier = await screen.findByLabelText('Email or mobile number')
    const password = screen.getByLabelText('Password') // secret-scan:ignore (field label, not a secret)
    expect(screen.queryByText('* Required')).not.toBeInTheDocument()
    expect(identifier).toHaveAttribute('aria-invalid', 'false')

    await userEvent.click(identifier)
    expect(identifier).toHaveAttribute('aria-invalid', 'false')
    await userEvent.tab()
    expect(await screen.findByText('Enter your email or mobile number.')).toBeInTheDocument()
    expect(identifier).toHaveAttribute('aria-invalid', 'true')
    expect(password).toHaveAttribute('aria-invalid', 'false')

    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    expect(await screen.findByText('Enter your password.')).toBeInTheDocument()
    expect(password).toHaveAttribute('aria-invalid', 'true')
    await waitFor(() => expect(identifier).toHaveFocus())
    expect(calls).toBe(0)
  })

  it('UI-T-064: a choice list is not highlighted while it is open, only once it is left', async () => {
    server.use(
      http.get('*/v1/me', () => HttpResponse.json(superAdminMe)),
      http.get('*/v1/me/permissions', () => HttpResponse.json(superAdminPermissions)),
      http.get('*/v1/platform/companies', () => HttpResponse.json(page([company]))),
      http.get('*/v1/platform/invoices', () => HttpResponse.json(page([]))),
    )
    renderApp('/platform/billing')
    await userEvent.click(await screen.findByRole('button', { name: 'Issue invoice' }))
    const dialog = await screen.findByRole('dialog')
    const choice = within(dialog).getByRole('combobox', { name: 'Company' })
    expect(choice).toHaveAttribute('aria-required', 'true')
    await userEvent.click(choice)
    await screen.findByRole('listbox')
    await userEvent.keyboard('{Escape}')
    await waitFor(() => expect(choice).toHaveFocus())
    expect(choice).toHaveAttribute('aria-invalid', 'false')
    await userEvent.tab()
    expect(await within(dialog).findByText('Choose a company.')).toBeInTheDocument()
    expect(choice).toHaveAttribute('aria-invalid', 'true')
  })
})

describe('Conditional field (UI-T-065)', () => {
  it('UI-T-065: a section that holds only a secret to save asks for no field; a typed field makes them required', async () => {
    const sent: unknown[] = []
    server.use(
      http.get('*/v1/me', () => HttpResponse.json(superAdminMe)),
      http.get('*/v1/me/permissions', () => HttpResponse.json(superAdminPermissions)),
      http.get('*/v1/platform/settings', () => HttpResponse.json({ secrets: [{ name: 'smtpPassword', configured: false }], version: 0 })),
      http.put('*/v1/platform/settings', async ({ request }) => {
        sent.push(await request.json())
        return HttpResponse.json({ secrets: [], version: 1 })
      }),
    )
    renderApp('/platform/settings')
    await userEvent.click(await screen.findByRole('tab', { name: 'Email' }))
    const host = screen.getByLabelText('SMTP host')
    expect(host).not.toHaveAttribute('aria-required')
    expect(marked('SMTP host')).toBe(false)

    await userEvent.type(screen.getByLabelText('Port'), '25')
    await waitFor(() => expect(host).toHaveAttribute('aria-required', 'true'))
    expect(marked('SMTP host')).toBe(true)
    expect(marked('User name (optional)')).toBe(false)
    await userEvent.click(screen.getByRole('button', { name: 'Save Email settings' }))
    expect(await screen.findByText('Enter the host.')).toBeInTheDocument()
    expect(sent).toEqual([])

    expect(host).toHaveAttribute('aria-invalid', 'true')

    await userEvent.clear(screen.getByLabelText('Port'))
    await waitFor(() => expect(host).not.toHaveAttribute('aria-required'))
    await waitFor(() => expect(host).toHaveAttribute('aria-invalid', 'false'))
    expect(screen.queryByText('Enter the host.')).not.toBeInTheDocument()
    expect(marked('SMTP host')).toBe(false)
  })
})
