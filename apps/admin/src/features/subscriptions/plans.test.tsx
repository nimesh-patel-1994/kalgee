import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import type { components } from '@/api/schema'
import { resetSession } from '@/api/session'
import { modules, page, superAdminPermissions } from '@/test/access-fixtures'
import { superAdminMe } from '@/test/company-fixtures'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { growthPlan, starterPlan } from '@/test/subscription-fixtures'

type Schemas = components['schemas']
const base = '*/v1/platform/plans'

beforeEach(() => {
  resetSession()
  setViewport(1280)
  server.use(
    http.get('*/v1/me', () => HttpResponse.json(superAdminMe)),
    http.get('*/v1/me/permissions', () => HttpResponse.json(superAdminPermissions)),
    http.get('*/v1/modules', () => HttpResponse.json(page(modules))),
    http.get(base, () => HttpResponse.json(page([starterPlan]))),
  )
})

function serveCreate(answer: () => Response = () => HttpResponse.json(starterPlan, { status: 201 })) {
  const requests: { body: Schemas['PlanWrite']; key: string | null }[] = []
  server.use(
    http.post(base, async ({ request }) => {
      requests.push({ body: (await request.json()) as Schemas['PlanWrite'], key: request.headers.get('Idempotency-Key') })
      return answer()
    }),
  )
  return requests
}

const cycle = (name: 'Weekly' | 'Monthly' | 'Yearly') => within(screen.getByRole('group', { name }))

async function fill(name: 'Weekly' | 'Monthly' | 'Yearly', label: string, text: string) {
  const field = cycle(name).getByLabelText(label)
  await userEvent.clear(field)
  if (text) await userEvent.type(field, text)
}

async function openNewPlan() {
  const rendered = renderApp('/platform/plans/new')
  await screen.findByRole('group', { name: 'Monthly' })
  return rendered
}

const create = () => userEvent.click(screen.getByRole('button', { name: 'Create plan' }))

describe('UI-T-021: plan form', () => {
  it('UI-T-021: three cycles with price, trial days and limits send a valid payload; empty limits mean unlimited (AC REQ-008 #1)', async () => {
    const requests = serveCreate()
    const { router } = await openNewPlan()
    await userEvent.type(screen.getByLabelText('Plan name'), '  Growth ')
    await userEvent.click(screen.getByRole('combobox', { name: 'Plan type' }))
    await userEvent.click(await screen.findByRole('option', { name: 'Inventory Panel and eCommerce Website' }))
    await userEvent.click(screen.getByRole('checkbox', { name: 'Offer the weekly cycle' }))
    await userEvent.click(screen.getByRole('checkbox', { name: 'Offer the yearly cycle' }))

    await fill('Weekly', 'Price (INR)', '299.50')
    await fill('Monthly', 'Price (INR)', '999')
    await fill('Monthly', 'Trial days', '14')
    await fill('Monthly', 'Grace days', '3')
    await fill('Monthly', 'Staff limit', '5')
    await fill('Monthly', 'Product limit', '500')
    await fill('Monthly', 'Orders per month limit', '1000')
    await fill('Monthly', 'API requests per minute', '120')
    await userEvent.click(cycle('Monthly').getByRole('checkbox', { name: 'eCommerce website' }))
    await userEvent.click(cycle('Monthly').getByRole('checkbox', { name: 'Products' }))
    await userEvent.click(cycle('Monthly').getByRole('checkbox', { name: 'Dashboard' }))
    await fill('Yearly', 'Price (INR)', '9999')
    expect(cycle('Yearly').getByLabelText('Staff limit')).toHaveAttribute('placeholder', 'Unlimited')
    await create()

    await waitFor(() => expect(router.state.location.pathname).toBe('/platform/plans'))
    expect(requests).toHaveLength(1)
    expect(requests[0].key).toBeTruthy()
    const unlimited = { maxStaff: null, maxProducts: null, maxOrdersPerMonth: null, apiRequestsPerMinute: null, ecommerce: false, modules: [] }
    expect(requests[0].body).toEqual({
      name: 'Growth',
      planType: 'inventory_ecommerce',
      cycles: [
        { cycle: 'weekly', price: 299.5, trialDays: 0, graceDays: 0, ...unlimited },
        { cycle: 'monthly', price: 999, trialDays: 14, graceDays: 3, maxStaff: 5, maxProducts: 500, maxOrdersPerMonth: 1000, apiRequestsPerMinute: 120, ecommerce: true, modules: ['products', 'dashboard'] },
        { cycle: 'yearly', price: 9999, trialDays: 0, graceDays: 0, ...unlimited },
      ],
    })
  })

  it('UI-T-021: a missing price is a field error and nothing is sent (AC REQ-008 #1)', async () => {
    const requests = serveCreate()
    await openNewPlan()
    await userEvent.type(screen.getByLabelText('Plan name'), 'Starter')
    await create()
    expect(await screen.findByText('Enter a price.')).toBeInTheDocument()
    expect(cycle('Monthly').getByLabelText('Price (INR)')).toHaveAttribute('aria-invalid', 'true')
    expect(cycle('Monthly').getByLabelText('Price (INR)')).toHaveFocus()
    expect(requests).toHaveLength(0)
  })

  it('UI-T-021: refuses wrong numbers and a plan without any cycle', async () => {
    const requests = serveCreate()
    await openNewPlan()
    await fill('Monthly', 'Price (INR)', '9.999')
    await fill('Monthly', 'Trial days', '400')
    await fill('Monthly', 'Grace days', '91')
    await fill('Monthly', 'Staff limit', '-1')
    await fill('Monthly', 'API requests per minute', '10')
    await create()
    expect(await screen.findByText('Enter an amount of 0 or more, with at most two decimal places.')).toBeInTheDocument()
    expect(screen.getByText('Enter the plan name.')).toBeInTheDocument()
    expect(screen.getByText('Enter a whole number from 0 to 366.')).toBeInTheDocument()
    expect(screen.getByText('Enter a whole number from 0 to 90.')).toBeInTheDocument()
    expect(screen.getByText('Enter a whole number, or leave empty for unlimited.')).toBeInTheDocument()
    expect(screen.getByText('Enter a number from 60 to 100000, or leave empty for unlimited.')).toBeInTheDocument()

    await userEvent.click(screen.getByRole('checkbox', { name: 'Offer the monthly cycle' }))
    await create()
    expect(await screen.findByText('Offer at least one billing cycle.')).toBeInTheDocument()
    expect(requests).toHaveLength(0)
  })

  it('UI-T-021: eCommerce is disabled for the Inventory type and never sent as on', async () => {
    const requests = serveCreate()
    await openNewPlan()
    await userEvent.type(screen.getByLabelText('Plan name'), 'Starter')
    await fill('Monthly', 'Price (INR)', '0')
    const ecommerce = cycle('Monthly').getByRole('checkbox', { name: 'eCommerce website' })
    expect(ecommerce).toBeDisabled()
    expect(cycle('Monthly').getByText('Not available for the Inventory Panel type.')).toBeInTheDocument()

    await userEvent.click(screen.getByRole('combobox', { name: 'Plan type' }))
    await userEvent.click(await screen.findByRole('option', { name: 'Inventory Panel and eCommerce Website' }))
    await userEvent.click(ecommerce)
    await userEvent.click(screen.getByRole('combobox', { name: 'Plan type' }))
    await userEvent.click(await screen.findByRole('option', { name: 'Inventory Panel' }))
    expect(ecommerce).not.toBeChecked()
    await create()
    await waitFor(() => expect(requests).toHaveLength(1))
    expect(requests[0].body.cycles[0].ecommerce).toBe(false)
  })

  it('UI-T-021: a taken name and a refused module are shown on their fields', async () => {
    serveCreate(() => problem(409, 'plan-name-taken', 'Taken'))
    await openNewPlan()
    await userEvent.type(screen.getByLabelText('Plan name'), 'Starter')
    await fill('Monthly', 'Price (INR)', '1')
    await create()
    expect(await screen.findByText('Another plan already has this name.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByLabelText('Plan name')).toHaveFocus())

    serveCreate(() => problem(400, 'validation', 'Invalid', { errors: { 'cycles[0].modules': ['Choose module codes from the module list.'] } }))
    await create()
    expect(await screen.findByText('Choose module codes from the module list.')).toBeInTheDocument()
    const first = within(cycle('Monthly').getByRole('group', { name: 'Modules' })).getAllByRole('checkbox')[0]
    await waitFor(() => expect(first).toHaveFocus())
  })

  it('UI-T-021: an edit sends the version and offers "Reload" after a conflict', async () => {
    const bodies: Schemas['PlanUpdate'][] = []
    server.use(
      http.get(`${base}/:planId`, () => HttpResponse.json(growthPlan)),
      http.put(`${base}/:planId`, async ({ request }) => {
        bodies.push((await request.json()) as Schemas['PlanUpdate'])
        return problem(409, 'conflict-version', 'Changed')
      }),
    )
    renderApp(`/platform/plans/${growthPlan.id}`)
    await screen.findByRole('group', { name: 'Yearly' })
    expect(cycle('Monthly').getByLabelText('Price (INR)')).toHaveValue('2499')
    expect(cycle('Monthly').getByLabelText('Product limit')).toHaveValue('')
    expect(screen.getByRole('checkbox', { name: 'Offer the weekly cycle' })).not.toBeChecked()
    await userEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    expect(await screen.findByRole('button', { name: 'Reload' })).toBeInTheDocument()
    expect(bodies[0]).toMatchObject({ name: 'Growth', version: 1 })
    expect(bodies[0].cycles.map((entry) => entry.cycle)).toEqual(['monthly', 'yearly'])
  })
})

describe('UI-020: plan list', () => {
  it('shows each cycle with price, days and limits, and sends the type filter and "Show archived"', async () => {
    const queries: Record<string, string>[] = []
    server.use(
      http.get(base, ({ request }) => {
        const query = Object.fromEntries(new URL(request.url).searchParams)
        queries.push(query)
        return HttpResponse.json(page(query.planType ? [] : [starterPlan, { ...growthPlan, archived: true }]))
      }),
    )
    renderApp('/platform/plans')
    const row = (await screen.findByRole('link', { name: 'Starter' })).closest('tr') as HTMLElement
    expect(within(row).getByText('Monthly: ₹999.00')).toBeInTheDocument()
    for (const text of ['Trial days: 14', 'Grace days: 3']) expect(within(row).getByText(text)).toBeInTheDocument()
    for (const text of ['Staff: 5', 'Products: 500', 'Orders per month: Unlimited']) expect(within(row).getByText(text)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Archive Growth' })).not.toBeInTheDocument()
    expect(screen.getByText('Archived')).toBeInTheDocument()

    await userEvent.click(screen.getByRole('checkbox', { name: 'Show archived' }))
    await waitFor(() => expect(queries.at(-1)).toEqual({ page: '1', pageSize: '25', includeArchived: 'true' }))
    await userEvent.click(screen.getByRole('combobox', { name: 'Plan type' }))
    await userEvent.click(await screen.findByRole('option', { name: 'Inventory Panel' }))
    expect(await screen.findByText('No plan matches this filter.')).toBeInTheDocument()
    expect(queries.at(-1)).toMatchObject({ planType: 'inventory' })
  })

  it('archives only after the confirmation, with the version', async () => {
    const bodies: unknown[] = []
    server.use(
      http.post(`${base}/:planId/archive`, async ({ request }) => {
        bodies.push(await request.json())
        return HttpResponse.json({ ...starterPlan, archived: true })
      }),
    )
    renderApp('/platform/plans')
    await userEvent.click(await screen.findByRole('button', { name: 'Archive Starter' }))
    expect(bodies).toHaveLength(0)
    await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Archive plan' }))
    expect(await screen.findByText('Starter was archived.')).toBeInTheDocument()
    expect(bodies).toEqual([{ version: 2 }])
    await waitFor(() => expect(screen.getByRole('region', { name: 'Plan results' })).toHaveFocus())
  })

  it('says that a plan changed by someone else was not archived', async () => {
    server.use(http.post(`${base}/:planId/archive`, () => problem(409, 'conflict-version', 'Changed')))
    renderApp('/platform/plans')
    await userEvent.click(await screen.findByRole('button', { name: 'Archive Starter' }))
    await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Archive plan' }))
    expect(await screen.findByText('Starter was not archived: someone else changed it. Check the latest version and archive again.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('region', { name: 'Plan results' })).toHaveFocus())
  })

  it('offers to create the first plan, and can retry a failed load', async () => {
    server.use(http.get(base, () => problem(403, 'forbidden', 'You may not do this.')))
    renderApp('/platform/plans')
    expect(await screen.findByRole('alert')).toHaveTextContent('The plan list could not be loaded. You may not do this.')
    server.use(http.get(base, () => HttpResponse.json(page([]))))
    await userEvent.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByText('No plans yet. Create the first plan.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'New plan' })).toHaveAttribute('href', '/platform/plans/new')
  })

  it.each(['/platform/plans', '/platform/plans/new'])('%s is denied to a Company Admin', async (path) => {
    server.use(http.get('*/v1/me', () => HttpResponse.json({ ...superAdminMe, roleKind: 'company_admin' })))
    renderApp(path)
    expect(await screen.findByRole('heading', { name: /permission|access|forbidden/i })).toBeInTheDocument()
  })
})
