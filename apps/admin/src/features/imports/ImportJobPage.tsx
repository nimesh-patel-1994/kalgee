// UI-041: one import job: waiting for the server, the preview with its row errors, confirmation and result.
import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { useParams } from 'react-router'
import type { AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import ForbiddenPage from '@/features/shell/ForbiddenPage'
import { formatNumber } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormError, FormNotice } from '@/shared/ui/form'
import { Spinner } from '@/shared/ui/spinner'
import { TextLink } from '@/shared/ui/text-link'
import { useImportJobQuery, useRevalidateMutation, type ImportJob } from './api'
import { ConfirmImport } from './ConfirmImport'
import { ENTITIES, isImportEntity } from './entities'
import { ImportPreview } from './ImportPreview'
import { jobMessage, ROWS_CHANGED } from './messages'

const rows = (count: number) => `${formatNumber(count)} ${count === 1 ? 'row' : 'rows'}`

function Result({ job, list }: { job: ImportJob; list: { title: string; path: string } }) {
  return (
    <div className="space-y-3">
      <FormNotice>
        <span className="font-medium">Import completed.</span> {formatNumber(job.createdCount)} created, {formatNumber(job.updatedCount)} updated,{' '}
        {formatNumber(job.unchangedCount)} unchanged, {formatNumber(job.invalidRows)} skipped.
      </FormNotice>
      <TextLink to={list.path}>Back to {list.title.toLowerCase()}</TextLink>
    </div>
  )
}

function Job({ job }: { job: ImportJob }) {
  // Products join in WB-1.4.1; until then no such job exists.
  const entity = isImportEntity(job.entity) ? job.entity : 'units'
  const list = ENTITIES[entity]
  const queryClient = useQueryClient()
  const revalidate = useRevalidateMutation(job.id)
  /** Why the last fix, re-validation or confirmation was refused. */
  const [refused, setRefused] = useState<AppProblem>()
  const state = useRef<HTMLDivElement>(null)
  const completed = job.status === 'completed'

  // The master list shows the imported records when the user returns to it.
  useEffect(() => {
    if (completed) void queryClient.invalidateQueries({ queryKey: [list.queryKey] })
  }, [completed, list.queryKey, queryClient])

  return (
    <div className="space-y-4">
      <p className="text-sm break-all text-muted-foreground">File: {job.fileName}</p>
      {refused && <FormError>{jobMessage(refused)}</FormError>}
      {job.status === 'previewed' && job.errorCode === 'rows-changed' && refused?.code !== 'rows-changed' && <FormError>{ROWS_CHANGED}</FormError>}
      <div ref={state} tabIndex={-1} className="space-y-4 outline-none">
        {job.status === 'validating' && <Spinner label="Checking the rows" />}
        {job.status === 'confirming' && <Spinner label="Importing the rows" />}
        {job.status === 'failed' && (
          <div className="space-y-3">
            <FormError>
              {job.errorCode === 'forbidden' ? 'You no longer have permission to run this import.' : 'This file could not be processed.'} Nothing was imported.
            </FormError>
            <TextLink to={`/imports/new?entity=${entity}`}>Upload a file again</TextLink>
          </div>
        )}
        {completed && <Result job={job} list={list} />}
      </div>
      {job.status === 'previewed' && (
        <>
          <p className="font-medium">
            {rows(job.totalRows)}: {formatNumber(job.validRows)} valid, {formatNumber(job.invalidRows)} invalid
          </p>
          <ImportPreview
            job={job}
            revalidating={revalidate.isPending}
            onRevalidate={() => {
              setRefused(undefined)
              // The preview and its button go away while the rows are checked again.
              revalidate.mutate(undefined, { onSuccess: () => state.current?.focus(), onError: (error) => setRefused(problemOf(error)) })
            }}
            onRefused={setRefused}
          />
        </>
      )}
      {/* One place in the tree, so a confirmation keeps its state while the status moves on. */}
      {job.status !== 'validating' && job.status !== 'failed' && (
        <ConfirmImport job={job} rechecking={revalidate.isPending} onStart={() => setRefused(undefined)} onRefused={setRefused} focusAfter={() => state.current?.focus()} />
      )}
    </div>
  )
}

export default function ImportJobPage() {
  const { jobId = '' } = useParams()
  const job = useImportJobQuery(jobId)
  const list = job.data && isImportEntity(job.data.entity) ? ENTITIES[job.data.entity] : undefined
  const failure = job.error ? problemOf(job.error) : undefined

  if (failure?.status === 403) return <ForbiddenPage />

  function content() {
    if (failure?.status === 404) return <FormError>This import was not found. Imports are removed after 30 days.</FormError>
    if (job.data) {
      return (
        <div className="space-y-4">
          {failure && <ErrorWithRetry message={`The status could not be refreshed. ${writeMessage(failure)}`} onRetry={() => void job.refetch()} />}
          <Job key={job.data.id} job={job.data} />
        </div>
      )
    }
    if (failure) return <ErrorWithRetry message={`The import could not be loaded. ${writeMessage(failure)}`} onRetry={() => void job.refetch()} />
    return <LoadingRows label="Loading the import" />
  }

  return (
    <>
      <PageHeader
        title={list ? `Import ${list.title.toLowerCase()}` : 'Import'}
        crumbs={[{ label: 'Home', to: '/' }, ...(list ? [{ label: list.title, to: list.path }] : []), { label: 'Import' }]}
      />
      {content()}
    </>
  )
}
