import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { categoryId } from '@/test/masters-fixtures'
import { serveMasters } from '@/test/masters-server'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { http } from 'msw'

const table = () => screen.findByRole('table', { name: 'Categories' })
const row = async (name: string) => within(await table()).getByRole('row', { name: new RegExp(`^${name}`) })

async function choose(combobox: string, option: string | RegExp) {
  await userEvent.click(screen.getByRole('combobox', { name: combobox }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}

async function openNew() {
  const button = await screen.findByRole('button', { name: 'New category' })
  await waitFor(() => expect(button).toBeEnabled())
  await userEvent.click(button)
  return screen.findByRole('dialog')
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-037: Categories, global rows', () => {
  it('UI-T-037: a global row has the "Global" badge and no edit or delete action; an own row has both', async () => {
    serveMasters()
    renderApp('/masters/categories')
    const food = await row('Food')
    expect(within(food).getByText('Global')).toBeInTheDocument()
    expect(within(food).queryByRole('button')).not.toBeInTheDocument()
    const own = await row('Spice mixes')
    expect(within(own).queryByText('Global')).not.toBeInTheDocument()
    expect(within(own).getByRole('button', { name: 'Edit Spice mixes' })).toBeInTheDocument()
    expect(within(own).getByRole('button', { name: 'Delete Spice mixes' })).toBeInTheDocument()
    expect(within(own).getByText(', sub-category of Food')).toBeInTheDocument()
  })

  it('UI-T-037: the Own and Global filters ask the server; a sub-category whose parent is filtered out names it', async () => {
    const api = serveMasters()
    renderApp('/masters/categories')
    await table()
    await choose('Show', 'Own')
    expect(await screen.findByText('Under Food')).toBeInTheDocument()
    expect(within(await table()).queryByText('Global')).not.toBeInTheDocument()
    expect(api.calls.some((entry) => entry.query.get('scope') === 'own')).toBe(true)
    await choose('Show', 'Global')
    await waitFor(async () => expect(within(await table()).queryByText('Spice mixes')).not.toBeInTheDocument())
    expect(screen.queryByRole('button', { name: /^Edit / })).not.toBeInTheDocument()
  })

  it('UI-T-037: with categories:view only there is no create, edit or delete control; empty and error states', async () => {
    const api = serveMasters({ roleKind: 'staff', grants: [{ module: 'categories', actions: ['view'] }] })
    api.state.categories = []
    renderApp('/masters/categories')
    expect(await screen.findByText('No categories yet.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /category/i })).not.toBeInTheDocument()
    server.use(http.get('*/v1/categories', () => problem(500, 'internal-error', 'Internal error')))
    await choose('Show', 'Own')
    expect(await screen.findByText(/The categories could not be loaded/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument()
  })

  it('UI-T-037: without categories:view the page is refused', async () => {
    serveMasters({ roleKind: 'staff', grants: [] })
    renderApp('/masters/categories')
    expect(await screen.findByText("You don't have access to this page.")).toBeInTheDocument()
  })
})

describe('UI-T-069: CategoryForm', () => {
  it('UI-T-069: under the global Food the profile is inherited and read-only, and the child row appears', async () => {
    const api = serveMasters()
    renderApp('/masters/categories')
    const dialog = await openNew()
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Pickles')
    await choose('Parent category', 'Food (global)')
    const profile = await within(dialog).findByLabelText('Compliance profile')
    expect(profile).toHaveAttribute('readonly')
    expect(profile).toHaveValue('Food')
    expect(within(dialog).queryByRole('combobox', { name: 'Compliance profile' })).not.toBeInTheDocument()
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create category' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(within(await row('Pickles')).getByText(', sub-category of Food')).toBeInTheDocument()
    expect(api.writes()[0]?.body).toEqual({ name: 'Pickles', parentId: categoryId(1), profileCode: 'food' })
    expect(api.writes()[0]?.key).toBeTruthy()
  })

  it('UI-T-069: a top-level category needs a name and a profile; a taken name is a field error', async () => {
    const api = serveMasters()
    renderApp('/masters/categories')
    const dialog = await openNew()
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create category' }))
    expect(await within(dialog).findByText('Enter a name.')).toBeInTheDocument()
    expect(within(dialog).getByText('Choose a compliance profile.')).toBeInTheDocument()
    expect(api.writes()).toHaveLength(0)
    await userEvent.type(within(dialog).getByLabelText('Name'), 'household')
    await choose('Compliance profile', 'Other')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create category' }))
    const name = within(dialog).getByLabelText('Name')
    expect(await within(dialog).findByText('Another category at this level already has this name.')).toBeInTheDocument()
    expect(name).toHaveAttribute('aria-invalid', 'true')
    await waitFor(() => expect(name).toHaveFocus())
  })

  it('UI-T-069: invalid-parent is a form message; a version conflict offers the latest record', async () => {
    const api = serveMasters()
    server.use(http.put('*/v1/categories/:id', () => problem(422, 'invalid-parent', 'Choose a top-level category as the parent.'), { once: true }))
    renderApp('/masters/categories')
    await userEvent.click(await screen.findByRole('button', { name: 'Edit Spice mixes' }))
    const dialog = await screen.findByRole('dialog')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save category' }))
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Choose a top-level category as the parent.')
    const stored = api.state.categories.find((c) => c.name === 'Spice mixes')
    if (stored) Object.assign(stored, { name: 'Spice blends', version: 2 })
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save category' }))
    expect(await within(dialog).findByText(/Changed by someone else, reload/)).toBeInTheDocument()
    await userEvent.click(within(dialog).getByRole('button', { name: 'Reload' }))
    await waitFor(() => expect(within(dialog).getByLabelText('Name')).toHaveValue('Spice blends'))
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save category' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(api.writes().at(-1)?.body).toMatchObject({ version: 2 })
  })

  it('UI-T-069: a category with sub-categories is not deleted and the message says why', async () => {
    serveMasters()
    renderApp('/masters/categories')
    await userEvent.click(await screen.findByRole('button', { name: 'Delete Festive hampers and seasonal gift assortments' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Delete category' }))
    expect(await screen.findByText(/was not deleted\. It is in use: delete its sub-categories first\./)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Delete Festive hampers and seasonal gift assortments' })).toBeInTheDocument()
  })

  it('UI-T-069: a category with sub-categories stays at the top level', async () => {
    serveMasters()
    renderApp('/masters/categories')
    await userEvent.click(await screen.findByRole('button', { name: 'Edit Festive hampers and seasonal gift assortments' }))
    expect(await screen.findByRole('combobox', { name: 'Parent category' })).toBeDisabled()
  })

  it('UI-T-069: a saved sub-category keeps its own profile until it moves, though the parent profile changed', async () => {
    const api = serveMasters()
    const food = api.state.categories.find((c) => c.name === 'Food')
    if (food) food.profileCode = 'other'
    renderApp('/masters/categories')
    await userEvent.click(await screen.findByRole('button', { name: 'Edit Spice mixes' }))
    let dialog = await screen.findByRole('dialog')
    expect(await within(dialog).findByDisplayValue('Food')).toHaveAttribute('readonly')
    expect(within(dialog).getByText('Kept as saved; the parent category now has another profile.')).toBeInTheDocument()
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save category' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(api.writes().at(-1)?.body).toMatchObject({ parentId: categoryId(1), profileCode: 'food' })

    await userEvent.click(await screen.findByRole('button', { name: 'Edit Spice mixes' }))
    dialog = await screen.findByRole('dialog')
    await choose('Parent category', /^Festive hampers/)
    expect(within(dialog).getByLabelText('Compliance profile')).toHaveValue('Packaged goods')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save category' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(api.writes().at(-1)?.body).toMatchObject({ parentId: categoryId(4), profileCode: 'packaged' })
  })
})
