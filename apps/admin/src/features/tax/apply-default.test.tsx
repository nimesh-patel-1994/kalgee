import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { productId } from '@/test/products-fixtures'
import { allGrants, serveProducts } from '@/test/products-server'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const open = async () => {
  await userEvent.click(await screen.findByRole('button', { name: 'Apply default to products…' }))
  return screen.findByRole('dialog', { name: 'Apply the default to products' })
}
const pick = (dialog: HTMLElement, name: RegExp) => userEvent.click(within(dialog).getByRole('checkbox', { name }))

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-078: ApplyDefaultDialog', () => {
  it('UI-T-078: two chosen products go in one request with one key; the count is confirmed first and the result shown', async () => {
    const api = serveProducts()
    renderApp('/settings/tax')
    const dialog = await open()
    // The products on the default say so; the others show their own rates.
    const masala = await within(dialog).findByRole('checkbox', { name: /Masala Mix 200 g/ })
    expect(masala.closest('li')).toHaveTextContent('On default')
    expect(within(dialog).getByRole('checkbox', { name: /^Festive hamper/ }).closest('li')).not.toHaveTextContent('On default')
    expect(within(dialog).getByRole('checkbox', { name: /^Festive hamper/ }).closest('li')).toHaveTextContent('18% (CGST 9 + SGST 9)')
    expect(within(dialog).getByRole('button', { name: 'Continue' })).toBeDisabled()
    await pick(dialog, /^Festive hamper/)
    await pick(dialog, /Floor cleaner/)
    expect(within(dialog).getByText('2 products selected')).toBeInTheDocument()
    await userEvent.click(within(dialog).getByRole('button', { name: 'Continue' }))
    expect(within(dialog).getByText('Apply the default to 2 products?')).toBeInTheDocument()
    expect(api.writes()).toHaveLength(0)
    await userEvent.click(within(dialog).getByRole('button', { name: 'Apply to 2 products' }))
    expect(await screen.findByText('2 products updated')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(api.writes()).toHaveLength(1)
    expect(api.writes()[0]?.call).toBe('POST /v1/company/tax-defaults/apply-to-products')
    expect((api.writes()[0]?.body as { productIds: string[] }).productIds.toSorted()).toEqual([productId(2), productId(3)].toSorted())
    expect(api.writes()[0]?.key).toBeTruthy()
    // Back on the page the focus returned to the button that opened the dialog.
    expect(screen.getByRole('button', { name: 'Apply default to products…' })).toHaveFocus()
  })

  it('UI-T-078: the search narrows the list and keeps the choice', async () => {
    const api = serveProducts()
    renderApp('/settings/tax')
    const dialog = await open()
    await pick(dialog, /Floor cleaner/)
    await userEvent.type(within(dialog).getByLabelText('Search products'), 'Masala')
    await waitFor(() => expect(within(dialog).queryByRole('checkbox', { name: /Floor cleaner/ })).not.toBeInTheDocument())
    expect(api.calls.at(-1)?.query.get('q')).toBe('Masala')
    expect(within(dialog).getByText('1 product selected')).toBeInTheDocument()
  })

  it('UI-T-078: tax-defaults-not-set from the server shows the notice and disables the action', async () => {
    serveProducts()
    server.use(http.post('*/v1/company/tax-defaults/apply-to-products', () => problem(422, 'tax-defaults-not-set', 'Tax defaults are not set.'), { once: true }))
    renderApp('/settings/tax')
    const dialog = await open()
    await pick(dialog, /Floor cleaner/)
    await userEvent.click(within(dialog).getByRole('button', { name: 'Continue' }))
    await userEvent.click(within(dialog).getByRole('button', { name: 'Apply to 1 product' }))
    expect(await within(dialog).findByText('Tax defaults not set.')).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Continue' })).toBeDisabled()
    await userEvent.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(screen.getByRole('button', { name: 'Apply default to products…' })).toBeDisabled()
    expect(screen.getAllByText('Tax defaults not set.').length).toBeGreaterThan(0)
  })

  it('UI-T-078: without a saved default the action is disabled from the start', async () => {
    serveProducts({ configured: false })
    renderApp('/settings/tax')
    expect(await screen.findByRole('button', { name: 'Apply default to products…' })).toBeDisabled()
  })

  it('UI-T-078: a user who is not the Company Admin does not see the action', async () => {
    serveProducts({ roleKind: 'staff', grants: allGrants(['view']) })
    renderApp('/settings/tax')
    await screen.findByRole('heading', { name: 'Tax settings' })
    await screen.findByText(/Only the Company Admin can change the default tax|shown to the Company Admin only/)
    expect(screen.queryByRole('button', { name: 'Apply default to products…' })).not.toBeInTheDocument()
  })
})
