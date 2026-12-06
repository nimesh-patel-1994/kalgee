// The WB-1.3.3 part of the mock API (imports and exports): in memory, on the data and the server rules of
// `src/test/imports-fixtures.ts`, typed by the contract.
import type { Route } from '@playwright/test'
import { importsServer, jobId, rowId, type ImportCaller } from '../src/test/imports-fixtures.ts'

export interface ImportSource {
  /** The rows of the file the journey uploads for this master; the request body of an upload is not readable here. */
  rows: (entity: string) => Record<string, string | null>[]
  /** A confirmed import has finished: its rows join the master list. */
  imported: (entity: string, rows: Record<string, string | null>[]) => void
  exported: (entity: string) => string
}

/** `source`: real files and master lists instead of the fixed rows of the fixtures (J-7). */
export function importsMock(source?: ImportSource) {
  const server = importsServer()
  let uploads = 0
  let applied = 0

  /** True when the request was one of these operations. */
  async function handle(route: Route, caller: ImportCaller) {
    const request = route.request()
    const url = new URL(request.url())
    const method = request.method()
    const json = request.headers()['content-type']?.includes('application/json')
    const answer = server.handle(method, url.pathname.replace('/v1/', ''), url.searchParams, json ? request.postDataJSON() : undefined, caller)
    if (!answer) return false
    if (source) follow(method, url.pathname, answer)
    if (answer.file) {
      await route.fulfill({
        status: 200,
        contentType: answer.file.type,
        headers: { 'Content-Disposition': `attachment; filename=${answer.file.name}` },
        body: answer.file.content,
      })
    } else {
      await route.fulfill({ status: answer.status, contentType: answer.status >= 400 ? 'application/problem+json' : 'application/json', body: JSON.stringify(answer.body) })
    }
    return true
  }

  /** Puts the journey's own data into the answer of the fixed server. */
  function follow(method: string, path: string, answer: NonNullable<ReturnType<typeof server.handle>>) {
    const [, , area, entity] = path.split('/')
    const { job } = server.state
    if (area === 'exports' && answer.file) answer.file.content = source!.exported(entity ?? '')
    else if (area === 'imports' && method === 'POST' && answer.status === 201 && job) {
      const rows = source!.rows(job.entity)
      server.state.rows = rows.map((values, index) => ({ id: rowId(index + 1), rowNumber: index + 2, status: 'pending', action: null, values, errors: [], version: 1 }))
      Object.assign(job, { id: jobId(++uploads), totalRows: rows.length, columns: Object.keys(rows[0] ?? {}).map((key) => ({ key, header: key, required: false })) })
      answer.body = job
    } else if (job?.status === 'completed' && applied < uploads) {
      applied = uploads
      source!.imported(job.entity, server.state.rows.filter((row) => row.status === 'imported').map((row) => row.values))
    }
  }

  return { handle }
}
