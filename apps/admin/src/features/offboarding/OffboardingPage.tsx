// UI-031: offboarding requests: status, deletion date, export download and cancel.
import { useState } from 'react'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { ConfirmButton } from '@/shared/confirm-button'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDate, formatDay } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { TextLink } from '@/shared/ui/text-link'
import { isOpen, useCancelOffboardingMutation, useDownloadExportMutation, useOffboardingListQuery, type OffboardingRequest } from './api'

const STATUSES: Record<OffboardingRequest['status'], string> = {
  requested: 'Requested',
  exporting: 'Exporting',
  exported: 'Export ready',
  'export-failed': 'Export failed',
  deleted: 'Data deleted',
  cancelled: 'Cancelled',
}

export default function OffboardingPage() {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useOffboardingListQuery(toPageParams(pagination))
  const cancel = useCancelOffboardingMutation()
  const { mutate: download } = useDownloadExportMutation()

  const columns: Columns<OffboardingRequest> = [
    {
      id: 'company',
      header: 'Company',
      cell: ({ row }) => (
        <div className="min-w-32 whitespace-normal">
          <TextLink to={`/platform/companies/${row.original.companyId}`}>{row.original.companyName}</TextLink>
        </div>
      ),
    },
    {
      id: 'status',
      header: 'Status',
      cell: ({ row }) => <Badge variant={row.original.status === 'export-failed' ? 'destructive' : 'outline'}>{STATUSES[row.original.status]}</Badge>,
    },
    {
      id: 'retentionUntil',
      header: 'Deletion date',
      cell: ({ row: { original: item } }) => {
        if (item.status === 'cancelled') return 'Not planned'
        return item.deletedAt ? `Deleted on ${formatDate(item.deletedAt)}` : formatDay(item.retentionUntil)
      },
    },
    { id: 'requestedAt', header: 'Requested', cell: ({ row }) => formatDate(row.original.requestedAt) },
    { id: 'reason', header: 'Reason', cell: ({ row }) => <div className="min-w-40 whitespace-normal">{row.original.reason}</div> },
    {
      id: 'actions',
      header: 'Actions',
      cell: ({ row: { original: item } }) => (
        <span className="flex gap-2">
          {item.status === 'exported' && (
            <Button
              type="button"
              variant="outline"
              aria-label={`Download export of ${item.companyName}`}
              onClick={() => download(item.id, { onError: (error) => toast.error(`The export could not be downloaded. ${writeMessage(problemOf(error))}`) })}
            >
              Download
            </Button>
          )}
          {isOpen(item) && (
            <ConfirmButton
              label="Cancel request"
              accessibleLabel={`Cancel request of ${item.companyName}`}
              title={`Cancel the offboarding of ${item.companyName}?`}
              description="The export is removed and nothing is deleted. The company stays suspended until you reactivate it."
              confirmLabel="Cancel offboarding"
              disabled={cancel.isPending}
              onConfirm={() =>
                cancel.mutate(item.id, {
                  onSuccess: () => toast.success(`Offboarding of ${item.companyName} was cancelled.`),
                  onError: (error) => toast.error(`The request could not be cancelled. ${writeMessage(problemOf(error))}`),
                })
              }
            />
          )}
        </span>
      ),
    },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading offboarding requests" />
    if (!list.data) {
      return <ErrorWithRetry message={`The offboarding requests could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (list.data.totalCount === 0) {
      return (
        <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">
          No offboarding requests. Start one from the page of a company.
        </p>
      )
    }
    return (
      <DataTable
        label="Offboarding requests"
        columns={columns}
        rows={list.data.items}
        totalCount={list.data.totalCount}
        pagination={pagination}
        onPaginationChange={setPagination}
      />
    )
  }

  return (
    <>
      <PageHeader title="Offboarding" crumbs={[{ label: 'Home', to: '/' }, { label: 'Offboarding' }]}>
        <Button type="button" variant="outline" disabled={list.isFetching} onClick={() => void list.refetch()}>
          Refresh
        </Button>
      </PageHeader>
      <p className="mb-4 text-sm text-muted-foreground">
        Exports and deletions run every 15 minutes. Start a request from the page of a company in <TextLink to="/platform/companies">Companies</TextLink>.
      </p>
      {content()}
    </>
  )
}
