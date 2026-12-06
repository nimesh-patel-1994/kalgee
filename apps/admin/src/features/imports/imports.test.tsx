import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession } from '@/api/session'
import type { components } from '@/api/schema'
import { page, staffPermissions } from '@/test/access-fixtures'
import { problem } from '@/test/handlers'
import { importsServer, jobId } from '@/test/imports-fixtures'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

type Schemas = components['schemas']

function serve(actions: Schemas['Action'][] = ['view', 'create', 'edit']) {
  const imports = importsServer()
  const calls: { call: string; query: URLSearchParams; key: string | null; body?: unknown }[] = []
  const grants = ['units', 'suppliers', 'products'].map((module) => ({ module, actions }))
  server.use(
    http.get('*/v1/me/permissions', () => HttpResponse.json({ ...staffPermissions(grants), roleKind: 'company_admin' })),
    http.get('*/v1/units', () => HttpResponse.json(page([]))),
    http.get('*/v1/suppliers', () => HttpResponse.json(page([]))),
    http.get('*/v1/products', () => HttpResponse.json(page([]))),
    http.get('*/v1/categories', () => HttpResponse.json(page([]))),
    http.all(/\/v1\/(imports|import-jobs|exports)\//, async ({ request }) => {
      const url = new URL(request.url)
      const path = url.pathname.split('/v1/')[1] ?? ''
      const json = request.headers.get('Content-Type')?.includes('application/json')
      const body = json ? await request.json() : undefined
      calls.push({ call: `${request.method} /v1/${path}`, query: url.searchParams, key: request.headers.get('Idempotency-Key'), body })
      const answer = imports.handle(request.method, path, url.searchParams, body, { can: (module, action) => grants.some((g) => g.module === module && g.actions.includes(action)) })
      if (!answer) return new HttpResponse(null, { status: 404 })
      if (answer.file) {
        return new HttpResponse(answer.file.content, { headers: { 'Content-Type': answer.file.type, 'Content-Disposition': `attachment; filename=${answer.file.name}` } })
      }
      return HttpResponse.json(answer.body as Record<string, unknown>, { status: answer.status, headers: { 'Content-Type': answer.status >= 400 ? 'application/problem+json' : 'application/json' } })
    }),
  )
  const count = (call: string) => calls.filter((entry) => entry.call === call).length
  return { ...imports, calls, count }
}

/** Records the names of the files handed to the browser. */
function watchDownloads() {
  const names: string[] = []
  URL.createObjectURL = vi.fn(() => 'blob:test')
  URL.revokeObjectURL = vi.fn()
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
    names.push(this.download)
  })
  return names
}

const jobPath = `/imports/${jobId(1)}`
const jobCall = `GET /v1/import-jobs/${jobId(1)}`
const rowsTable = () => screen.findByRole('table', { name: 'Rows of the file' })
const rowOf = (table: HTMLElement, code: string) => within(table).getByRole('cell', { name: code }).closest('tr') as HTMLElement
const csv = (name = 'units.csv') => new File(['code,name\r\n'], name, { type: 'text/csv' })

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
})

describe('UI-T-042: ImportWizard', () => {
  it('UI-T-042: the preview marks the invalid row with its error; a double confirm sends one request with one key', async () => {
    const api = serve()
    api.upload('units')
    renderApp(jobPath)
    const table = await rowsTable()
    expect(screen.getByText('3 rows: 2 valid, 1 invalid')).toBeInTheDocument()
    expect(rowOf(table, 'crate')).toHaveTextContent('Invalid')
    expect(rowOf(table, 'crate')).toHaveTextContent('convertsTo: No unit has this code.')
    expect(rowOf(table, 'sack')).toHaveTextContent('Valid, new')
    expect(rowOf(table, 'tin')).toHaveTextContent('Valid, new')
    // Cell text is text, never markup (UI-REV-020).
    expect(within(table).getByText('<img src=x onerror=alert(1)>')).toBeInTheDocument()
    expect(table.querySelector('img')).toBeNull()

    await userEvent.click(screen.getByRole('button', { name: 'Confirm import' }))
    const dialog = await screen.findByRole('alertdialog')
    expect(dialog).toHaveTextContent('Import 2 valid rows; 1 invalid row is skipped.')
    await userEvent.dblClick(within(dialog).getByRole('button', { name: 'Import' }))
    expect(await screen.findByText('Import completed.', {}, { timeout: 8_000 })).toBeInTheDocument()
    const confirms = api.calls.filter((entry) => entry.call.endsWith('/confirm'))
    expect(confirms).toHaveLength(1)
    expect(confirms[0]?.key).toMatch(/^[0-9a-f-]{36}$/)
    expect(screen.getByRole('button', { name: 'Confirm import' })).toBeDisabled()
    expect(screen.getByText(/2 created, 0 updated/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back to units' })).toHaveAttribute('href', '/masters/units')
  })

  it('UI-T-042: a retry after a server fault reuses the key; a version conflict closes the dialog and reloads', async () => {
    const api = serve()
    api.upload('units')
    const keys: (string | null)[] = []
    server.use(
      http.post('*/v1/import-jobs/:id/confirm', ({ request }) => {
        keys.push(request.headers.get('Idempotency-Key'))
        return keys.length < 2 ? problem(500, 'unexpected', 'Fault') : problem(409, 'conflict-version', 'Changed.')
      }),
    )
    renderApp(jobPath)
    await rowsTable()
    await userEvent.click(screen.getByRole('button', { name: 'Confirm import' }))
    const dialog = await screen.findByRole('alertdialog')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Import' }))
    expect(await within(dialog).findByRole('alert')).toBeInTheDocument()
    const reads = api.count(jobCall)
    await userEvent.click(within(dialog).getByRole('button', { name: 'Import' }))
    expect(await screen.findByText('This import changed since you opened it. The latest state is shown.')).toBeInTheDocument()
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(keys).toHaveLength(2)
    expect(keys[1]).toBe(keys[0])
    await waitFor(() => expect(api.count(jobCall)).toBeGreaterThan(reads))
  })

  it('UI-T-042: the wizard needs <entity>:create, and the list shows Import only with it', async () => {
    serve(['view'])
    const { router } = renderApp('/imports/new?entity=units')
    expect(await screen.findByText("You don't have access to this page.")).toBeInTheDocument()
    await router.navigate('/masters/units')
    expect(await screen.findByText('No units yet.')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Import' })).not.toBeInTheDocument()
  })

  it('UI-T-042: an unknown entity is no page; an unknown job says so', async () => {
    serve()
    const { router } = renderApp('/imports/new?entity=orders')
    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument()
    await router.navigate(jobPath)
    expect(await screen.findByText('This import was not found. Imports are removed after 30 days.')).toBeInTheDocument()
  })
})

describe('UI-T-077: ProductImport', () => {
  const rowOfSku = (table: HTMLElement, sku: string) => within(table).getByRole('cell', { name: sku }).closest('tr') as HTMLElement

  it('UI-T-077: a row without HSN is invalid with the error on the HSN cell; a 3-digit HSN too; only filled compliance columns show (AC WB-1.4.1 #4)', async () => {
    const api = serve()
    api.upload('products')
    renderApp(jobPath)
    const table = await rowsTable()
    expect(screen.getByText('3 rows: 1 valid, 2 invalid')).toBeInTheDocument()
    const missing = rowOfSku(table, 'TS-100')
    expect(missing).toHaveTextContent('Invalid')
    expect(missing).toHaveTextContent('hsnCode: The HSN code is required.')
    // The error also stands in the cell it belongs to.
    const hsnCell = missing.querySelectorAll('td')[Array.from(table.querySelectorAll('th')).findIndex((header) => header.textContent === 'hsnCode')]
    expect(hsnCell).toHaveTextContent('The HSN code is required.')
    expect(rowOfSku(table, 'CH-50')).toHaveTextContent('The HSN code must have 4 to 8 digits.')
    expect(rowOfSku(table, 'MM-300')).toHaveTextContent('Valid, new')
    // Ingredients is filled by one row, Net quantity by none.
    expect(within(table).getByRole('columnheader', { name: 'ingredients' })).toBeInTheDocument()
    expect(within(table).queryByRole('columnheader', { name: 'netQuantity' })).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Confirm import' }))
    expect(await screen.findByRole('alertdialog')).toHaveTextContent('Import 1 valid row; 2 invalid rows are skipped.')
  })

  it('UI-T-077: the product list opens the wizard for products; Import needs products:create', async () => {
    serve()
    const { router } = renderApp('/products')
    await userEvent.click(await screen.findByRole('link', { name: 'Import' }))
    expect(await screen.findByRole('heading', { name: 'Import products' })).toBeInTheDocument()
    expect(router.state.location.search).toBe('?entity=products')
  })
})

describe('UI-T-072: ImportWizard flow', () => {
  it('UI-T-072: from the list to the template and the upload; refusals are explained', async () => {
    const api = serve()
    const downloads = watchDownloads()
    const { router } = renderApp('/masters/units')
    await userEvent.click(await screen.findByRole('link', { name: 'Import' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Download CSV template' }))
    await waitFor(() => expect(downloads).toEqual(['units-template.csv']))
    expect(api.calls.at(-1)?.query.get('format')).toBe('csv')

    const field = screen.getByLabelText('File')
    // Past the `accept` filter of the field.
    await userEvent.setup({ applyAccept: false }).upload(field, csv('units.pdf'))
    expect(await screen.findByText('Choose an .xlsx or .csv file.')).toBeInTheDocument()
    await userEvent.upload(field, new File([new Uint8Array(5 * 1024 * 1024 + 1)], 'big.csv'))
    expect(await screen.findByText('The file is larger than 5 MB.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Upload and check' }))
    expect(api.count('POST /v1/imports/units')).toBe(0)

    const refusals: [number, string, Record<string, unknown>, string][] = [
      [422, 'template-mismatch', { missingColumns: ['decimals'], unknownColumns: ['colour'] }, "The file's columns do not match the template. Missing: decimals. Unknown: colour."],
      [413, 'payload-too-large', { maxBytes: 5242880 }, 'The file is larger than 5 MB.'],
      [415, 'unsupported-media-type', {}, 'Use an Excel (.xlsx) or UTF-8 CSV file.'],
      [422, 'import-too-many-rows', { maxRows: 5000 }, 'The file has more than 5,000 rows. Split it and upload the parts.'],
    ]
    await userEvent.upload(field, csv())
    for (const [status, code, extra, text] of refusals) {
      server.use(http.post('*/v1/imports/units', () => problem(status, code, 'Refused.', extra), { once: true }))
      await userEvent.click(screen.getByRole('button', { name: 'Upload and check' }))
      expect(await screen.findByText(text)).toBeInTheDocument()
    }

    await userEvent.click(screen.getByRole('button', { name: 'Upload and check' }))
    await waitFor(() => expect(router.state.location.pathname).toBe(jobPath))
    expect(await rowsTable()).toBeInTheDocument()
    const upload = api.calls.find((entry) => entry.call === 'POST /v1/imports/units')
    expect(upload?.key).toBeTruthy()
  })

  it('UI-T-072: validating is asked every 2 s until the preview, then no more', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const api = serve()
    api.upload('units')
    api.state.polls = 2
    renderApp(jobPath)
    expect(await screen.findByText('Checking the rows')).toBeInTheDocument()
    await act(() => vi.advanceTimersByTimeAsync(4_500))
    expect(await rowsTable()).toBeInTheDocument()
    expect(api.count(jobCall)).toBe(3)
    await act(() => vi.advanceTimersByTimeAsync(10_000))
    expect(api.count(jobCall)).toBe(3)
  })

  it('UI-T-072: leaving the page stops the polling', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const api = serve()
    api.upload('units')
    api.state.polls = 1000
    const { router } = renderApp(jobPath)
    await screen.findByText('Checking the rows')
    await act(() => vi.advanceTimersByTimeAsync(4_500))
    expect(api.count(jobCall)).toBeGreaterThan(1)
    await act(() => router.navigate('/masters/units'))
    const before = api.calls.length
    await act(() => vi.advanceTimersByTimeAsync(10_000))
    expect(api.calls.length).toBe(before)
  })

  it('UI-T-072: an invalid row is fixed and becomes valid; re-validate reloads the job', async () => {
    const api = serve()
    api.upload('units')
    renderApp(jobPath)
    await rowsTable()
    // Esc closes the dialog and returns the focus to its row.
    await userEvent.click(screen.getByRole('button', { name: 'Fix row 3' }))
    await screen.findByRole('dialog')
    await userEvent.keyboard('{Escape}')
    await waitFor(() => expect(screen.getByRole('button', { name: 'Fix row 3' })).toHaveFocus())
    await userEvent.click(screen.getByRole('button', { name: 'Fix row 3' }))
    const dialog = await screen.findByRole('dialog', { name: 'Fix row 3' })
    const target = within(dialog).getByRole('textbox', { name: 'convertsTo' })
    expect(target).toHaveAttribute('aria-invalid', 'true')
    expect(within(dialog).getByText('No unit has this code.')).toBeInTheDocument()
    await userEvent.type(target, 's')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save row' }))
    expect(await within(dialog).findByText('The row is still invalid. Check the messages.')).toBeInTheDocument()
    await userEvent.clear(target)
    await userEvent.type(target, 'pcs')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save row' }))
    expect(await screen.findByText('3 rows: 3 valid, 0 invalid')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    const fixes = api.calls.filter((entry) => entry.call.startsWith('PATCH'))
    expect(fixes.map((entry) => (entry.body as Schemas['ImportRowFix']).version)).toEqual([1, 2])
    expect((fixes[1]?.body as Schemas['ImportRowFix']).values).toEqual({ code: 'crate', name: 'Crate', decimals: '0', convertsTo: 'pcs', factor: '12' })
    await waitFor(async () => expect(rowOf(await rowsTable(), 'crate')).toHaveTextContent('Valid, new'))

    const reads = api.count(jobCall)
    await userEvent.click(screen.getByRole('button', { name: 'Re-validate' }))
    // The focus is not lost with the preview: it is on the region that reports the state.
    await waitFor(() => expect(document.activeElement).toHaveAttribute('tabindex', '-1'))
    await waitFor(() => expect(api.count(jobCall)).toBeGreaterThan(reads), { timeout: 8_000 })
    expect(await screen.findByText('3 rows: 3 valid, 0 invalid')).toBeInTheDocument()
    expect(api.count(`POST /v1/import-jobs/${jobId(1)}/revalidate`)).toBe(1)
  })

  it('UI-T-072: the invalid filter, and a job that moved on reloads', async () => {
    const api = serve()
    api.upload('units')
    renderApp(jobPath)
    await rowsTable()
    await userEvent.click(screen.getByRole('combobox', { name: 'Show' }))
    await userEvent.click(await screen.findByRole('option', { name: 'Invalid rows' }))
    await waitFor(() => expect(screen.getByText('Page 1 of 1 (1 in total)')).toBeInTheDocument())
    expect(api.calls.some((entry) => entry.query.get('status') === 'invalid')).toBe(true)
    server.use(http.post('*/v1/import-jobs/:id/revalidate', () => problem(409, 'import-not-editable', 'Not editable.')))
    const reads = api.count(jobCall)
    await userEvent.click(screen.getByRole('button', { name: 'Re-validate' }))
    expect(await screen.findByText('This import can no longer be changed. The latest state is shown.')).toBeInTheDocument()
    await waitFor(() => expect(api.count(jobCall)).toBeGreaterThan(reads))
  })

  it('UI-T-072: no confirmation while a re-validation is on its way', async () => {
    const api = serve()
    api.upload('units')
    Object.assign(api.state.job!, { status: 'previewed', validRows: 3, invalidRows: 0 })
    server.use(http.post('*/v1/import-jobs/:id/revalidate', () => new Promise<never>(() => {})))
    renderApp(jobPath)
    await rowsTable()
    expect(screen.getByRole('button', { name: 'Confirm import' })).toBeEnabled()
    await userEvent.click(screen.getByRole('button', { name: 'Re-validate' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Confirm import' })).toBeDisabled())
  })

  it('UI-T-072: a confirmation that went back to preview says why', async () => {
    const api = serve()
    api.upload('units')
    Object.assign(api.state.job!, { status: 'previewed', errorCode: 'rows-changed', validRows: 0, invalidRows: 3 })
    renderApp(jobPath)
    expect(await screen.findByText(/The data changed since the preview, so nothing was imported/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Confirm import' })).toBeDisabled()
    expect(screen.getByText('There is no valid row to import. Fix a row first.')).toBeInTheDocument()
  })

  it('UI-T-072: a failed job says so and offers a new upload', async () => {
    const api = serve()
    api.upload('units')
    Object.assign(api.state.job!, { status: 'failed', errorCode: 'validation-error' })
    renderApp(jobPath)
    expect(await screen.findByText(/This file could not be processed/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Upload a file again' })).toHaveAttribute('href', '/imports/new?entity=units')
    expect(screen.queryByText(/validation-error/)).not.toBeInTheDocument()
  })

  it('UI-T-072: a job refused for permission says so', async () => {
    const api = serve()
    api.upload('units')
    Object.assign(api.state.job!, { status: 'failed', errorCode: 'forbidden' })
    renderApp(jobPath)
    expect(await screen.findByText('You no longer have permission to run this import. Nothing was imported.')).toBeInTheDocument()
  })
})

describe('UI-T-043: ExportButton', () => {
  it('UI-T-043: hidden without suppliers:export', async () => {
    serve(['view', 'create'])
    renderApp('/masters/suppliers')
    expect(await screen.findByRole('link', { name: 'Import' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Export' })).not.toBeInTheDocument()
  })

  it('UI-T-043: downloads the file under the server name, with the search of the list', async () => {
    const api = serve(['view', 'export'])
    const downloads = watchDownloads()
    renderApp('/masters/suppliers')
    await userEvent.type(await screen.findByLabelText('Search'), 'banyan')
    expect(await screen.findByText('No suppliers match these filters.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Export' }))
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Excel (.xlsx)' }))
    await waitFor(() => expect(downloads).toEqual(['suppliers-20261206.xlsx']))
    const asked = api.calls.find((entry) => entry.call === 'GET /v1/exports/suppliers')
    expect(asked?.query.get('format')).toBe('xlsx')
    expect(asked?.query.get('q')).toBe('banyan')
  })

  it('UI-T-043: export-too-large is shown as a message', async () => {
    serve(['view', 'export'])
    const downloads = watchDownloads()
    server.use(http.get('*/v1/exports/suppliers', () => problem(422, 'export-too-large', 'Too large.')))
    renderApp('/masters/suppliers')
    await userEvent.click(await screen.findByRole('button', { name: 'Export' }))
    await userEvent.click(await screen.findByRole('menuitem', { name: 'CSV' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Too many records to export (more than 50,000). Narrow the search and export again.')
    expect(downloads).toEqual([])
  })
})
