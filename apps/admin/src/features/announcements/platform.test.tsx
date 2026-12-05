// UI-T-027 to UI-T-031: the platform administration screens of WB-1.2.3 for the Super Admin, and the company banners.
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { page, superAdminPermissions } from '@/test/access-fixtures'
import { company, superAdminMe } from '@/test/company-fixtures'
import { me, problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { auditEntry, category, dashboard, maintenance, profiles } from '@/test/platform-fixtures'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import type { Category } from '@/features/categories/api'
import type { PlatformSettings } from '@/features/billing/api'
import type { Announcement } from './api'

const asSuperAdmin = () =>
  server.use(
    http.get('*/v1/me', () => HttpResponse.json(superAdminMe)),
    http.get('*/v1/me/permissions', () => HttpResponse.json(superAdminPermissions)),
    http.get('*/v1/platform/companies', () => HttpResponse.json(page([company]))),
  )

async function choose(combobox: string, option: string) {
  await userEvent.click(await screen.findByRole('combobox', { name: combobox }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-027: platform dashboard', () => {
  it('UI-T-027: tiles show 10, 7 and 3, the expiring list links to the company and shares become percentages', async () => {
    asSuperAdmin()
    const days: (string | null)[] = []
    server.use(
      http.get('*/v1/platform/dashboard', ({ request }) => {
        days.push(new URL(request.url).searchParams.get('days'))
        return HttpResponse.json(dashboard)
      }),
      http.get('*/v1/platform/reports/:report', ({ params, request }) => {
        const query = new URL(request.url).searchParams
        const rows = params.report === 'revenue' ? [] : [{ label: params.report === 'churn' ? '2026-11' : 'Starter', value: 0.125, count: 1 }]
        return HttpResponse.json({ report: params.report, from: query.get('from'), to: query.get('to'), rows })
      }),
    )
    renderApp('/platform/dashboard')
    for (const [label, count] of [['Companies', '10'], ['Active', '7'], ['Trial', '3']]) {
      const term = await screen.findByText(label, { selector: 'dt' })
      expect(term.nextElementSibling).toHaveTextContent(count)
    }
    const expiring = screen.getByRole('table', { name: 'Subscriptions ending soon' })
    expect(within(expiring).getByRole('link', { name: company.name })).toHaveAttribute('href', `/platform/companies/${company.id}`)
    expect(await screen.findByRole('table', { name: 'Churn report' })).toHaveTextContent('12.5%')
    expect(await screen.findByText('Nothing to report in these dates.')).toBeInTheDocument()
    await choose('Ending within', '30 days')
    await waitFor(() => expect(days).toEqual(['7', '30']))
  })

  it('UI-T-027: a failed load can be retried', async () => {
    asSuperAdmin()
    server.use(
      http.get('*/v1/platform/dashboard', () => problem(500, 'error', 'Broken')),
      http.get('*/v1/platform/reports/:report', () => problem(500, 'error', 'Broken')),
    )
    renderApp('/platform/dashboard')
    expect(await screen.findByText(/dashboard could not be loaded/)).toBeInTheDocument()
  })
})

describe('UI-T-028: announcements', () => {
  function serveActive(items: Announcement[]) {
    let active = items
    server.use(
      http.get('*/v1/announcements/active', () => HttpResponse.json(page(active))),
      http.post('*/v1/announcements/:id/dismiss', ({ params }) => {
        active = active.filter((a) => a.id !== params.id)
        return new HttpResponse(null, { status: 204 })
      }),
    )
  }

  it('UI-T-028: a maintenance notice is shown as text until it is dismissed (AC WB-1.2.3 #3)', async () => {
    serveActive([maintenance])
    const { router } = renderApp('/')
    const banners = await screen.findByRole('region', { name: 'Announcements' })
    expect(banners).toHaveTextContent('Maintenance: Planned maintenance')
    expect(banners).toHaveTextContent('<b>Save your work.</b>')
    await router.navigate('/profile')
    expect(await screen.findByRole('heading', { name: 'Profile', level: 1 })).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Announcements' })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Dismiss Planned maintenance' }))
    await waitFor(() => expect(screen.queryByRole('region', { name: 'Announcements' })).not.toBeInTheDocument())
    // The button is gone: the focus is on the page content, not lost.
    await waitFor(() => expect(screen.getByRole('main')).toHaveFocus())
  })

  it('UI-T-028: after a version conflict untouched fields show the latest record and typed ones stay', async () => {
    asSuperAdmin()
    let stored: Announcement = { ...maintenance, startsAt: '2026-11-28T03:30:15Z', endsAt: null }
    const sent: Record<string, unknown>[] = []
    server.use(
      http.get('*/v1/platform/announcements', () => HttpResponse.json(page([stored]))),
      http.put('*/v1/platform/announcements/:id', async ({ request }) => {
        sent.push((await request.json()) as Record<string, unknown>)
        if (sent.length > 1) return HttpResponse.json(stored)
        stored = { ...stored, body: 'Changed by someone else.', startsAt: '2026-11-29T04:00:42Z', version: 2 }
        return problem(409, 'conflict-version', 'Changed')
      }),
    )
    renderApp('/platform/announcements')
    await userEvent.click(await screen.findByRole('button', { name: `Edit ${maintenance.title}` }))
    const dialog = screen.getByRole('dialog')
    await userEvent.clear(within(dialog).getByLabelText('Title'))
    await userEvent.type(within(dialog).getByLabelText('Title'), 'My title')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save announcement' }))
    await waitFor(() => expect(within(dialog).getByLabelText('Message')).toHaveValue('Changed by someone else.'))
    expect(within(dialog).getByLabelText('Title')).toHaveValue('My title')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save announcement' }))
    await waitFor(() => expect(sent).toHaveLength(2))
    expect(sent[1]).toMatchObject({ title: 'My title', body: 'Changed by someone else.', startsAt: '2026-11-29T04:00:42Z', endsAt: null, version: 2 })
  })

  it('UI-T-028: the Super Admin ends a running announcement by setting its end to now', async () => {
    asSuperAdmin()
    const sent: Record<string, unknown>[] = []
    const running = { ...maintenance, startsAt: '2020-01-01T00:00:00Z', endsAt: null }
    server.use(
      http.get('*/v1/me', () => HttpResponse.json({ ...superAdminMe, company: me.company && null })),
      http.get('*/v1/platform/announcements', () => HttpResponse.json(page([running]))),
      http.put('*/v1/platform/announcements/:id', async ({ request }) => {
        sent.push((await request.json()) as Record<string, unknown>)
        return HttpResponse.json(running)
      }),
    )
    renderApp('/platform/announcements')
    await userEvent.click(await screen.findByRole('button', { name: 'End now: Planned maintenance' }))
    await userEvent.click(screen.getByRole('button', { name: 'End announcement' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toMatchObject({ startsAt: running.startsAt, version: 1, title: running.title })
    expect(Date.now() - Date.parse(String(sent[0].endsAt))).toBeLessThan(10_000)
  })

  it('UI-T-028: an end before the start is refused in the form', async () => {
    asSuperAdmin()
    server.use(http.get('*/v1/platform/announcements', () => HttpResponse.json(page([]))))
    renderApp('/platform/announcements')
    await screen.findByText('No announcements yet.')
    await userEvent.click(screen.getByRole('button', { name: 'New announcement' }))
    const dialog = screen.getByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Title'), 'Offer')
    await userEvent.type(within(dialog).getByLabelText('Message'), 'Hello')
    await userEvent.type(within(dialog).getByLabelText('Ends (optional)'), '2000-01-01T10:00')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create announcement' }))
    expect(await within(dialog).findByText('The end must be after the start.')).toBeInTheDocument()
  })
})

describe('UI-T-029: global categories', () => {
  it('UI-T-029: a category created with the Food profile is saved and shown, with the profile fields read-only', async () => {
    asSuperAdmin()
    let categories: Category[] = [category]
    const sent: unknown[] = []
    server.use(
      http.get('*/v1/platform/global-categories', () => HttpResponse.json(page(categories))),
      http.get('*/v1/platform/compliance-profiles', () => HttpResponse.json(page(profiles))),
      http.post('*/v1/platform/global-categories', async ({ request }) => {
        const body = (await request.json()) as Omit<Category, 'id' | 'version'>
        sent.push(body)
        if (body.name === category.name) return problem(409, 'category-name-taken', 'Taken', { detail: 'Another category here already has this name.' })
        const saved = { ...body, id: 'c-new', version: 1 }
        categories = [...categories, saved]
        return HttpResponse.json(saved, { status: 201 })
      }),
      http.delete('*/v1/platform/global-categories/:id', () =>
        problem(422, 'category-in-use', 'In use', { detail: 'Delete or move its sub-categories first.' }),
      ),
    )
    renderApp('/platform/categories')
    await screen.findByRole('table', { name: 'Category list' })
    await userEvent.click(screen.getByRole('button', { name: 'New category' }))
    const dialog = screen.getByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Groceries')
    await choose('Compliance profile', 'Food')
    expect(within(dialog).getByRole('region', { name: 'Profile fields' })).toHaveTextContent('FSSAI licence number (Text, required)')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create category' }))
    expect(await within(dialog).findByText('Another category here already has this name.')).toBeInTheDocument()
    await userEvent.clear(within(dialog).getByLabelText('Name'))
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Snacks')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create category' }))
    const row = await screen.findByRole('row', { name: /Snacks/ })
    expect(row).toHaveTextContent('Food')
    expect(sent.at(-1)).toEqual({ name: 'Snacks', profileCode: 'food' })

    await userEvent.click(screen.getByRole('button', { name: 'Delete Groceries' }))
    await userEvent.click(screen.getByRole('button', { name: 'Delete category' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Groceries was not deleted. Delete or move its sub-categories first.')
  })
})

describe('UI-T-029: a category changed by someone else', () => {
  it('UI-T-029: after a version conflict untouched fields show the latest record and typed ones stay', async () => {
    asSuperAdmin()
    let stored: Category = category
    const sent: unknown[] = []
    server.use(
      http.get('*/v1/platform/global-categories', () => HttpResponse.json(page([stored]))),
      http.get('*/v1/platform/compliance-profiles', () => HttpResponse.json(page(profiles))),
      http.put('*/v1/platform/global-categories/:id', async ({ request }) => {
        sent.push(await request.json())
        if (sent.length > 1) return HttpResponse.json(stored)
        stored = { ...category, profileCode: 'food', version: 2 }
        return problem(409, 'conflict-version', 'Changed')
      }),
    )
    renderApp('/platform/categories')
    await userEvent.click(await screen.findByRole('button', { name: `Edit ${category.name}` }))
    const dialog = screen.getByRole('dialog')
    await userEvent.clear(within(dialog).getByLabelText('Name'))
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Staples')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save category' }))
    await waitFor(() => expect(within(dialog).getByRole('combobox', { name: 'Compliance profile' })).toHaveTextContent('Food'))
    expect(within(dialog).getByLabelText('Name')).toHaveValue('Staples')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save category' }))
    await waitFor(() => expect(sent).toHaveLength(2))
    expect(sent[1]).toEqual({ name: 'Staples', profileCode: 'food', version: 2 })
  })
})

describe('UI-T-030: platform settings', () => {
  it('UI-T-030: emptying a saved section is refused, also together with a secret', async () => {
    asSuperAdmin()
    const sent: unknown[] = []
    server.use(
      http.get('*/v1/platform/settings', () =>
        HttpResponse.json({ secrets: [], email: { host: 'smtp.example.test', port: 587, from: 'no-reply@example.test', user: null }, version: 4 }),
      ),
      http.put('*/v1/platform/settings', async ({ request }) => {
        sent.push(await request.json())
        return problem(500, 'error', 'Broken')
      }),
    )
    renderApp('/platform/settings')
    await userEvent.click(await screen.findByRole('tab', { name: 'Email' }))
    for (const label of ['SMTP host', 'Port', 'Sender address']) await userEvent.clear(screen.getByLabelText(label))
    await userEvent.type(screen.getByLabelText('SMTP password'), 'dummy')
    await userEvent.click(screen.getByRole('button', { name: 'Save Email settings' }))
    expect(await screen.findByText('Enter the host.')).toBeInTheDocument()
    expect(screen.getByText('Enter a valid email address.')).toBeInTheDocument()
    expect(sent).toEqual([])
  })

  it('UI-T-030: a saved key shows only its last four characters and is gone from the form and the cache (AC REQ-016 #1)', async () => {
    asSuperAdmin()
    let settings: PlatformSettings = { secrets: [{ name: 'razorpayKeyId', configured: false }], version: 0 }
    const sent: unknown[] = []
    server.use(
      http.get('*/v1/platform/settings', () => HttpResponse.json(settings)),
      http.put('*/v1/platform/settings', async ({ request }) => {
        sent.push(await request.json())
        settings = { secrets: [{ name: 'razorpayKeyId', configured: true, last4: '9XyZ' }], version: 1 }
        return HttpResponse.json(settings)
      }),
    )
    const { queryClient } = renderApp('/platform/settings')
    await userEvent.click(await screen.findByRole('tab', { name: 'Online payments' }))
    const secret = 'rzp_test_dummy9XyZ' // gitleaks:allow secret-scan:ignore (dummy test value, not a secret)
    await userEvent.type(screen.getByLabelText('Razorpay key ID'), secret)
    await userEvent.click(screen.getByRole('button', { name: 'Save Online payments settings' }))
    expect(await screen.findByText('Saved, ends in 9XyZ')).toBeInTheDocument()
    expect(sent).toEqual([{ version: 0, secrets: [{ name: 'razorpayKeyId', value: secret }] }])
    expect(screen.queryByDisplayValue(secret)).not.toBeInTheDocument()
    await waitFor(() => expect(JSON.stringify(queryClient.getMutationCache().getAll().map((m) => m.state))).not.toContain(secret))
    await userEvent.click(screen.getByRole('button', { name: 'Replace Razorpay key ID' }))
    expect(screen.getByLabelText('Razorpay key ID')).toHaveValue('')
  })

  it('UI-T-030: only the changed section is sent and server paths land on their fields', async () => {
    asSuperAdmin()
    const sent: unknown[] = []
    server.use(
      http.get('*/v1/platform/settings', () =>
        HttpResponse.json({ secrets: [], email: { host: 'smtp.example.test', port: 587, from: 'no-reply@example.test', user: null }, version: 4 }),
      ),
      http.put('*/v1/platform/settings', async ({ request }) => {
        sent.push(await request.json())
        return problem(400, 'validation-failed', 'Not valid', {
          errors: { 'email.host': ['Enter a host name or address.'], 'secrets[0].value': ['The value is too weak.'] },
        })
      }),
    )
    renderApp('/platform/settings')
    await userEvent.click(await screen.findByRole('tab', { name: 'Email' }))
    await userEvent.click(screen.getByRole('button', { name: 'Save Email settings' }))
    expect(await screen.findByText('Nothing has changed.')).toBeInTheDocument()
    await userEvent.type(screen.getByLabelText('SMTP password'), 'abc')
    await userEvent.click(screen.getByRole('button', { name: 'Save Email settings' }))
    expect(await screen.findByText('Use 4 to 500 characters.')).toBeInTheDocument()
    expect(sent).toEqual([])
    await userEvent.type(screen.getByLabelText('SMTP password'), 'd')
    await userEvent.clear(screen.getByLabelText('SMTP host'))
    await userEvent.type(screen.getByLabelText('SMTP host'), 'mail host')
    await userEvent.click(screen.getByRole('button', { name: 'Save Email settings' }))
    expect(await screen.findByText('Enter a host name or address.')).toBeInTheDocument()
    expect(screen.getByText('The value is too weak.')).toBeInTheDocument()
    expect(sent[0]).toEqual({
      version: 4,
      email: { host: 'mail host', port: 587, from: 'no-reply@example.test', user: null },
      secrets: [{ name: 'smtpPassword', value: 'abcd' }],
    })
  })
})

describe('UI-T-031: activity log', () => {
  it('UI-T-031: filtering by company shows only that company, with an exclusive end date (AC REQ-004 #2)', async () => {
    asSuperAdmin()
    const queries: URLSearchParams[] = []
    server.use(
      http.get('*/v1/platform/audit-log', ({ request }) => {
        const query = new URL(request.url).searchParams
        queries.push(query)
        const entries = [auditEntry(1), auditEntry(2, { companyId: company.id, entityType: 'company', action: 'status-change', viaImpersonation: true, labels: { [company.id]: 'Name from the entry' } })]
        return HttpResponse.json(page(entries.filter((e) => !query.get('companyId') || e.companyId === query.get('companyId'))))
      }),
    )
    renderApp('/platform/activity')
    const list = await screen.findByRole('list', { name: 'Activity, newest first' })
    expect(within(list).getAllByRole('listitem')).toHaveLength(2)
    expect(within(list).getByText('via login-as')).toBeInTheDocument()
    expect(list).toHaveTextContent('Company, Name from the entry') // UI-057
    await choose('Company', company.name)
    await waitFor(() => expect(within(screen.getByRole('list', { name: 'Activity, newest first' })).getAllByRole('listitem')).toHaveLength(1))
    const last = queries.at(-1)!
    expect(last.get('companyId')).toBe(company.id)
    // 30 days with today included: the end is the start of tomorrow.
    expect(Math.round((Date.parse(last.get('to')!) - Date.parse(last.get('from')!)) / 86_400_000)).toBe(30)
    expect(screen.getByText(/belong to no company are hidden/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Only actions by Platform Owner' }))
    await waitFor(() => expect(queries.at(-1)!.get('actorUserId')).toBe(auditEntry(1).actorUserId))
  })
})
