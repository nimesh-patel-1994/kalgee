import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import type { components } from '@/api/schema'
import { page, staffPermissions } from '@/test/access-fixtures'
import { convert, unitId, units } from '@/test/company-setup-fixtures'
import { me, problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

type Schemas = components['schemas']

function serve(actions: Schemas['ModulePermission']['actions'] = ['view', 'create', 'edit', 'delete']) {
  const state = { units: units(), calls: [] as { call: string; body?: unknown; key?: string | null }[] }
  const log = (request: Request, body?: unknown) =>
    state.calls.push({ call: `${request.method} ${new URL(request.url).pathname}`, body, key: request.headers.get('Idempotency-Key') })
  server.use(
    http.get('*/v1/me/permissions', () => HttpResponse.json({ ...staffPermissions([{ module: 'units', actions }]), roleKind: 'company_admin' })),
    http.get('*/v1/units', () => HttpResponse.json(page(state.units))),
    http.get('*/v1/units/convert', ({ request }) => {
      const query = new URL(request.url).searchParams
      const result = convert(state.units, Number(query.get('quantity')), query.get('fromUnitId') ?? '', query.get('toUnitId') ?? '')
      return result ? HttpResponse.json(result) : problem(422, 'no-conversion', 'No conversion')
    }),
    http.post('*/v1/units', async ({ request }) => {
      const body = (await request.json()) as Schemas['UnitWrite']
      log(request, body)
      const unit = { ...body, id: unitId(9), conversion: null, version: 1 }
      state.units.push(unit)
      return HttpResponse.json(unit, { status: 201 })
    }),
    http.post('*/v1/unit-conversions', async ({ request }) => {
      const body = (await request.json()) as Schemas['UnitConversionWrite']
      log(request, body)
      const from = state.units.find((u) => u.id === body.fromUnitId) as Schemas['Unit']
      const to = state.units.find((u) => u.id === body.toUnitId) as Schemas['Unit']
      from.conversion = { id: unitId(30), toUnitId: to.id, toUnitCode: to.code, factor: body.factor }
      return HttpResponse.json({ id: unitId(30), fromUnitId: from.id, fromUnitCode: from.code, toUnitId: to.id, toUnitCode: to.code, factor: body.factor }, { status: 201 })
    }),
    http.delete('*/v1/unit-conversions/:id', ({ request, params }) => {
      log(request)
      const owner = state.units.find((u) => u.conversion?.id === params.id)
      if (owner) owner.conversion = null
      return new HttpResponse(null, { status: 204 })
    }),
  )
  return state
}

async function choose(combobox: string, option: string | RegExp) {
  await userEvent.click(screen.getByRole('combobox', { name: combobox }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}

async function check(quantity: string, from: RegExp, to: RegExp) {
  const input = await screen.findByLabelText('Quantity')
  await userEvent.clear(input)
  await userEvent.type(input, quantity)
  await choose('From unit', from)
  await choose('To unit', to)
  await userEvent.click(screen.getByRole('button', { name: 'Convert' }))
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
  server.use(http.get('*/v1/me', () => HttpResponse.json(me)))
})

describe('UI-T-039: Units', () => {
  it('UI-T-039: 1 box = 12 pcs, and 2 box check to 24 pcs', async () => {
    serve()
    renderApp('/masters/units')
    const table = await screen.findByRole('table', { name: 'Units' })
    expect(within(table).getByText('1 box = 12 pcs')).toBeInTheDocument()
    expect(within(table).getByText('1 g = 0.001 kg')).toBeInTheDocument()
    await check('2', /\(box\)/, /\(pcs\)/)
    expect(await screen.findByText('2 box = 24 pcs')).toBeInTheDocument()
    await check('2', /\(box\)/, /\(kg\)/)
    expect(await screen.findByText('No conversion between these units')).toBeInTheDocument()
  })

  it('UI-T-039: a unit in use is not deleted; the message says so and the row stays', async () => {
    serve()
    server.use(http.delete('*/v1/units/:id', () => problem(422, 'unit-in-use', 'The unit is in use.')))
    renderApp('/masters/units')
    await userEvent.click(await screen.findByRole('button', { name: 'Delete pcs' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Delete unit' }))
    expect(await screen.findByText(/Pieces was not deleted\. It is in use/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Delete pcs' })).toBeInTheDocument()
  })

  it('UI-T-039: a new unit with a conversion offers only base units and creates both', async () => {
    const state = serve()
    renderApp('/masters/units')
    const open = await screen.findByRole('button', { name: 'New unit' })
    await waitFor(() => expect(open).toBeEnabled())
    await userEvent.click(open)
    await userEvent.type(screen.getByLabelText('Code'), 'crate')
    await userEvent.type(screen.getByLabelText('Name'), 'Crate')
    expect(screen.queryByLabelText('Factor')).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('combobox', { name: 'Converts to' }))
    expect(screen.queryByRole('option', { name: /\(box\)/ })).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('option', { name: /\(pcs\)/ }))
    await userEvent.click(screen.getByRole('button', { name: 'Create unit' }))
    expect(await screen.findByText('Enter a number above 0, up to 1000000, with at most 6 decimals.')).toBeInTheDocument()
    await userEvent.type(screen.getByLabelText('Factor'), '24')
    await userEvent.click(screen.getByRole('button', { name: 'Create unit' }))
    expect(await screen.findByText('1 crate = 24 pcs')).toBeInTheDocument()
    expect(state.calls.map((c) => [c.call, c.body])).toEqual([
      ['POST /v1/units', { code: 'crate', name: 'Crate', decimals: 0 }],
      ['POST /v1/unit-conversions', { fromUnitId: unitId(9), toUnitId: unitId(4), factor: 24 }],
    ])
    expect(state.calls.every((c) => c.key)).toBe(true)
  })

  it('UI-T-039: a changed factor replaces the conversion; a taken code is a field error', async () => {
    const state = serve()
    server.use(http.post('*/v1/units', () => problem(409, 'unit-code-taken', 'Taken')))
    renderApp('/masters/units')
    const edit = await screen.findByRole('button', { name: 'Edit box' })
    await waitFor(() => expect(edit).toBeEnabled())
    await userEvent.click(edit)
    const factor = screen.getByLabelText('Factor')
    await userEvent.clear(factor)
    await userEvent.type(factor, '10')
    await userEvent.click(screen.getByRole('button', { name: 'Save unit' }))
    expect(await screen.findByText('1 box = 10 pcs')).toBeInTheDocument()
    expect(state.calls.map((c) => c.call)).toEqual([`DELETE /v1/unit-conversions/${units()[0].conversion?.id}`, 'POST /v1/unit-conversions'])

    await userEvent.click(screen.getByRole('button', { name: 'New unit' }))
    await userEvent.type(screen.getByLabelText('Code'), 'KG')
    await userEvent.type(screen.getByLabelText('Name'), 'Kilo')
    await userEvent.click(screen.getByRole('button', { name: 'Create unit' }))
    expect(await screen.findByText('Another unit already uses this code.')).toBeInTheDocument()
  })

  it('UI-T-039: with delete but not create a conversion can be removed, not changed', async () => {
    const state = serve(['view', 'edit', 'delete'])
    renderApp('/masters/units')
    const edit = await screen.findByRole('button', { name: 'Edit box' })
    await waitFor(() => expect(edit).toBeEnabled())
    await userEvent.click(edit)
    expect(screen.getByLabelText('Factor')).toBeDisabled()
    await userEvent.click(screen.getByRole('combobox', { name: 'Converts to' }))
    expect(screen.queryByRole('option', { name: /\(kg\)/ })).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('option', { name: 'No conversion' }))
    await userEvent.click(screen.getByRole('button', { name: 'Save unit' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(state.calls.map((c) => c.call)).toEqual([`DELETE /v1/unit-conversions/${units()[0].conversion?.id}`])
  })

  it('UI-T-039: with create but not delete a conversion cannot be changed', async () => {
    serve(['view', 'create', 'edit'])
    renderApp('/masters/units')
    const edit = await screen.findByRole('button', { name: 'Edit box' })
    await waitFor(() => expect(edit).toBeEnabled())
    await userEvent.click(edit)
    expect(screen.getByRole('combobox', { name: 'Converts to' })).toBeDisabled()
    expect(screen.getByLabelText('Factor')).toBeDisabled()
  })

  it('UI-T-039: a replacement that fails says the previous conversion is gone; a retry keeps the Idempotency-Key', async () => {
    const state = serve()
    const keys: (string | null)[] = []
    server.use(http.post('*/v1/unit-conversions', ({ request }) => (keys.push(request.headers.get('Idempotency-Key')), problem(500, 'unexpected', 'Boom'))))
    renderApp('/masters/units')
    const edit = await screen.findByRole('button', { name: 'Edit box' })
    await waitFor(() => expect(edit).toBeEnabled())
    await userEvent.click(edit)
    const factor = screen.getByLabelText('Factor')
    await userEvent.clear(factor)
    await userEvent.type(factor, '10')
    const save = screen.getByRole('button', { name: 'Save unit' })
    await userEvent.click(save)
    expect(await screen.findByText(/its previous conversion was removed, but the new one was not saved/)).toBeInTheDocument()
    await waitFor(() => expect(save).toBeEnabled())
    await userEvent.click(save)
    await waitFor(() => expect(keys).toHaveLength(2))
    expect(await screen.findByText(/its previous conversion was removed/)).toBeInTheDocument()
    expect(keys[0]).toBeTruthy()
    expect(keys[1]).toBe(keys[0])
    await waitFor(() => expect(save).toBeEnabled())
    await userEvent.clear(factor)
    await userEvent.type(factor, '8')
    await userEvent.click(save)
    await waitFor(() => expect(keys).toHaveLength(3))
    expect(keys[2]).not.toBe(keys[0])
    expect(state.calls.filter((c) => c.call.startsWith('DELETE'))).toHaveLength(1)
  })

  it('UI-T-039: view only shows no write control; without view the 403 page', async () => {
    serve(['view'])
    const first = renderApp('/masters/units')
    await screen.findByRole('table', { name: 'Units' })
    expect(screen.queryByRole('button', { name: 'New unit' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^(Edit|Delete) / })).not.toBeInTheDocument()
    server.use(http.get('*/v1/me/permissions', () => HttpResponse.json(staffPermissions([]))))
    await first.queryClient.resetQueries()
    expect(await screen.findByRole('heading', { name: 'No access' })).toBeInTheDocument()
  })

  it('UI-T-039: an empty list invites the first unit', async () => {
    const state = serve()
    state.units.length = 0
    renderApp('/masters/units')
    expect(await screen.findByText('No units yet.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Add the first unit' })).toBeInTheDocument()
  })
})
