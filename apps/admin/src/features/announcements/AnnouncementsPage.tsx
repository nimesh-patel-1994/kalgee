// UI-027: the Super Admin's announcement list, form and "End now".
import { useRef, useState } from 'react'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { ConfirmButton } from '@/shared/confirm-button'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDateTime } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { AnnouncementDialog } from './AnnouncementDialog'
import { useAnnouncementsQuery, useUpdateAnnouncementMutation, type Announcement } from './api'
import { KINDS, stateOf } from './labels'

export default function AnnouncementsPage() {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  /** The open form: a new announcement (`null`) or the id of the edited one. */
  const [editing, setEditing] = useState<string | null>()
  const opener = useRef<HTMLButtonElement>(null)
  const list = useAnnouncementsQuery(toPageParams(pagination))
  const update = useUpdateAnnouncementMutation()
  // Read from the list, so a retry after a version conflict has the latest version.
  const edited = list.data?.items.find((item) => item.id === editing)

  const open = (id: string | null, button: HTMLButtonElement) => {
    opener.current = button
    setEditing(id)
  }
  const end = ({ id, ...item }: Announcement) =>
    update.mutate(
      { id, body: { ...item, endsAt: new Date().toISOString() } },
      {
        onSuccess: () => toast.success(`${item.title} has ended.`),
        onError: (error) => toast.error(`The announcement could not be ended. ${writeMessage(problemOf(error))}`),
      },
    )

  const columns: Columns<Announcement> = [
    { id: 'title', header: 'Title', cell: ({ row }) => <div className="min-w-32 whitespace-normal">{row.original.title}</div> },
    { id: 'kind', header: 'Type', cell: ({ row }) => KINDS[row.original.kind] },
    { id: 'state', header: 'State', cell: ({ row }) => <Badge variant="outline">{stateOf(row.original)}</Badge> },
    { id: 'startsAt', header: 'Starts', cell: ({ row }) => formatDateTime(row.original.startsAt) },
    { id: 'endsAt', header: 'Ends', cell: ({ row }) => (row.original.endsAt ? formatDateTime(row.original.endsAt) : 'No end') },
    {
      id: 'actions',
      header: 'Actions',
      cell: ({ row: { original: item } }) => (
        <span className="flex gap-2">
          <Button type="button" variant="outline" aria-label={`Edit ${item.title}`} onClick={(event) => open(item.id, event.currentTarget)}>
            Edit
          </Button>
          {stateOf(item) === 'Running' && (
            <ConfirmButton
              label="End now"
              accessibleLabel={`End now: ${item.title}`}
              title={`End "${item.title}" now?`}
              description="It disappears from every company's screens."
              confirmLabel="End announcement"
              disabled={update.isPending}
              onConfirm={() => end(item)}
            />
          )}
        </span>
      ),
    },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading announcements" />
    if (!list.data) {
      return <ErrorWithRetry message={`The announcements could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (list.data.totalCount === 0) {
      return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No announcements yet.</p>
    }
    return (
      <DataTable
        label="Announcement list"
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
      <PageHeader title="Announcements" crumbs={[{ label: 'Home', to: '/' }, { label: 'Announcements' }]}>
        <Button type="button" onClick={(event) => open(null, event.currentTarget)}>
          New announcement
        </Button>
      </PageHeader>
      {content()}
      {(editing === null || edited) && (
        <AnnouncementDialog
          announcement={edited}
          onClose={() => setEditing(undefined)}
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            if (opener.current?.isConnected) opener.current.focus()
          }}
        />
      )}
    </>
  )
}
