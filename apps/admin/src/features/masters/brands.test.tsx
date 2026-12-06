import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { serveMasters } from '@/test/masters-server'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const table = () => screen.findByRole('table', { name: 'Brands' })

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-038: Brands', () => {
  it('UI-T-038: a duplicate name is a field error', async () => {
    const api = serveMasters()
    renderApp('/masters/brands')
    await userEvent.click(await screen.findByRole('button', { name: 'New brand' }))
    const dialog = await screen.findByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Name'), 'morning harvest')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create brand' }))
    expect(await within(dialog).findByText('Another brand already has this name.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Name')).toHaveAttribute('aria-invalid', 'true')
    expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument()
    await userEvent.clear(within(dialog).getByLabelText('Name'))
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Evening Harvest')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create brand' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(within(await table()).getByText('Evening Harvest')).toBeInTheDocument()
    const [first, second] = api.writes()
    expect(first?.key).toBeTruthy()
    expect(second?.key).not.toBe(first?.key)
  })

  it('UI-T-038: delete asks first, then the row is removed', async () => {
    const api = serveMasters()
    renderApp('/masters/brands')
    await userEvent.click(await screen.findByRole('button', { name: 'Delete Morning Harvest' }))
    expect(await screen.findByRole('alertdialog')).toHaveTextContent('Delete Morning Harvest?')
    expect(api.writes()).toHaveLength(0)
    await userEvent.click(screen.getByRole('button', { name: 'Delete brand' }))
    await waitFor(async () => expect(within(await table()).queryByText('Morning Harvest')).not.toBeInTheDocument())
  })

  it('UI-T-038: brand-in-use is a message and the row stays', async () => {
    serveMasters()
    server.use(http.delete('*/v1/brands/:id', () => problem(422, 'brand-in-use', 'Products use the brand.')))
    renderApp('/masters/brands')
    await userEvent.click(await screen.findByRole('button', { name: 'Delete Morning Harvest' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Delete brand' }))
    expect(await screen.findByText('Morning Harvest was not deleted. Products use it.')).toBeInTheDocument()
    expect(within(await table()).getByText('Morning Harvest')).toBeInTheDocument()
  })

  it('UI-T-038: search asks the server, with an empty state; a rename sends the version', async () => {
    const api = serveMasters()
    renderApp('/masters/brands')
    await table()
    await userEvent.type(screen.getByLabelText('Search'), 'zzz')
    expect(await screen.findByText('No brands match the search.')).toBeInTheDocument()
    expect(api.calls.some((entry) => entry.query.get('q') === 'zzz')).toBe(true)
    await userEvent.clear(screen.getByLabelText('Search'))
    await userEvent.click(await screen.findByRole('button', { name: 'Edit River Stone Kitchens' }))
    const name = within(await screen.findByRole('dialog')).getByLabelText('Name')
    await userEvent.clear(name)
    await userEvent.type(name, 'River Stone')
    await userEvent.click(screen.getByRole('button', { name: 'Save brand' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(api.writes()[0]?.body).toEqual({ name: 'River Stone', version: 2 })
  })

  it('UI-T-038: Esc on the edit dialog returns the focus to the button of that row', async () => {
    serveMasters()
    renderApp('/masters/brands')
    const edit = await screen.findByRole('button', { name: 'Edit River Stone Kitchens' })
    await userEvent.click(edit)
    await screen.findByRole('dialog')
    await userEvent.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await waitFor(() => expect(screen.getByRole('button', { name: 'Edit River Stone Kitchens' })).toHaveFocus())
  })

  it('UI-T-038: a version conflict offers the latest record', async () => {
    const api = serveMasters()
    renderApp('/masters/brands')
    await userEvent.click(await screen.findByRole('button', { name: 'Edit River Stone Kitchens' }))
    const dialog = await screen.findByRole('dialog')
    Object.assign(api.state.brands[1] ?? {}, { name: 'River Stone Foods', version: 3 })
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save brand' }))
    await userEvent.click(await within(dialog).findByRole('button', { name: 'Reload' }))
    await waitFor(() => expect(within(dialog).getByLabelText('Name')).toHaveValue('River Stone Foods'))
  })

  it('UI-T-038: with brands:view only there is no create, edit or delete control', async () => {
    serveMasters({ roleKind: 'staff', grants: [{ module: 'brands', actions: ['view'] }] })
    renderApp('/masters/brands')
    expect(within(await table()).getByText('Morning Harvest')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /New brand|Edit |Delete / })).not.toBeInTheDocument()
    const menu = screen.getByRole('navigation', { name: 'Main' })
    expect(within(menu).getByRole('link', { name: 'Brands' })).toBeInTheDocument()
    expect(within(menu).queryByRole('link', { name: 'Categories' })).not.toBeInTheDocument()
    expect(within(menu).queryByRole('link', { name: 'Tax' })).not.toBeInTheDocument()
  })
})
