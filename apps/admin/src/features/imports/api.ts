// UI-041, UI-042: import jobs and the files of imports and exports (TS-015). No file is parsed in the browser (SEC-UI-008).
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import { newIdempotencyKey } from '@/api/idempotency'
import { ProblemError } from '@/api/problem'
import type { components } from '@/api/schema'
import { saveFile, serverFileName } from '@/shared/lib/download'
import { todayIn } from '@/shared/lib/format'
import type { FileFormat, ImportEntity } from './entities'

type Schemas = components['schemas']
export type ImportJob = Schemas['ImportJob']
export type ImportRow = Schemas['ImportRow']
export interface RowParams {
  page: number
  pageSize: number
  status?: 'invalid'
}

export const POLL_MS = 2000

/** True while the server works on the job by itself, so the status has to be asked again. */
const isRunning = (job: ImportJob | undefined) => job?.status === 'validating' || job?.status === 'confirming'

export const importKeys = {
  job: (jobId: string) => ['imports', jobId] as const,
  rows: (jobId: string, params: RowParams) => ['imports', jobId, 'rows', params] as const,
}

/** Fetches a file with the bearer token and hands it to the browser as a download. */
async function save(request: Promise<{ data?: unknown; error?: unknown; response: Response }>, fallbackName: string) {
  const content = await unwrap(request)
  const { response } = await request
  saveFile(content as ArrayBuffer, response.headers.get('Content-Type') ?? 'application/octet-stream', serverFileName(response, fallbackName))
}

export function useTemplateDownload(entity: ImportEntity) {
  return useMutation({
    mutationFn: (format: FileFormat) =>
      save(apiClient.GET('/v1/imports/{entity}/template', { params: { path: { entity }, query: { format } }, parseAs: 'arrayBuffer' }), `${entity}-template.${format}`),
  })
}

export function useExportDownload(entity: ImportEntity) {
  return useMutation({
    mutationFn: ({ format, q }: { format: FileFormat; q?: string }) =>
      save(
        apiClient.GET('/v1/exports/{entity}', { params: { path: { entity }, query: { format, ...(q && { q }) } }, parseAs: 'arrayBuffer' }),
        `${entity}-${todayIn(Intl.DateTimeFormat().resolvedOptions().timeZone).replaceAll('-', '')}.${format}`,
      ),
  })
}

export function useUploadImportMutation(entity: ImportEntity) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (file: File) =>
      unwrap(
        apiClient.POST('/v1/imports/{entity}', {
          // A new key per attempt: a retry builds a new multipart boundary, which the API treats as another body.
          params: { path: { entity }, header: { 'Idempotency-Key': newIdempotencyKey() } },
          body: { file: file.name }, // the generated type of a binary field is `string`
          bodySerializer: () => {
            const form = new FormData()
            form.append('file', file)
            return form
          },
        }),
      ),
    onSuccess: (job) => queryClient.setQueryData(importKeys.job(job.id), job),
    retry: false,
  })
}

/** Asked again every 2 s while the server works; stops at a final or waiting status, on a refusal and on leaving. */
export function useImportJobQuery(jobId: string) {
  return useQuery({
    queryKey: importKeys.job(jobId),
    queryFn: () => unwrap(apiClient.GET('/v1/import-jobs/{jobId}', { params: { path: { jobId } } })),
    staleTime: 0,
    refetchInterval: (query) => {
      const error = query.state.error
      if (error instanceof ProblemError && [403, 404].includes(error.problem.status)) return false
      return isRunning(query.state.data) ? POLL_MS : false
    },
  })
}

export function useImportRowsQuery(jobId: string, params: RowParams) {
  return useQuery({
    queryKey: importKeys.rows(jobId, params),
    queryFn: () => unwrap(apiClient.GET('/v1/import-jobs/{jobId}/rows', { params: { path: { jobId }, query: params } })),
    placeholderData: keepPreviousData,
    // The rows change with every validation pass.
    staleTime: 0,
  })
}

/** The job and its rows are read again. */
export function useReloadImport(jobId: string) {
  const queryClient = useQueryClient()
  return () => queryClient.invalidateQueries({ queryKey: importKeys.job(jobId) })
}

export function useFixRowMutation(jobId: string) {
  const reload = useReloadImport(jobId)
  return useMutation({
    mutationFn: ({ rowId, body }: { rowId: string; body: Schemas['ImportRowFix'] }) =>
      unwrap(apiClient.PATCH('/v1/import-jobs/{jobId}/rows/{rowId}', { params: { path: { jobId, rowId } }, body })),
    onSuccess: () => reload(),
  })
}

export function useRevalidateMutation(jobId: string) {
  const queryClient = useQueryClient()
  const reload = useReloadImport(jobId)
  return useMutation({
    mutationFn: () => unwrap(apiClient.POST('/v1/import-jobs/{jobId}/revalidate', { params: { path: { jobId } } })),
    onSuccess: (job) => queryClient.setQueryData(importKeys.job(jobId), job),
    onError: () => reload(),
  })
}

export function useConfirmImportMutation(jobId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ idempotencyKey, version }: { idempotencyKey: string; version: number }) =>
      unwrap(apiClient.POST('/v1/import-jobs/{jobId}/confirm', { params: { path: { jobId }, header: { 'Idempotency-Key': idempotencyKey } }, body: { version } })),
    onSuccess: (job) => queryClient.setQueryData(importKeys.job(jobId), job),
  })
}
