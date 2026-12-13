// UI-048: the approval inbox of the Company Admin: pending first; approve (confirmed, one key per decision) or reject with a note.
import { zodResolver } from '@hookform/resolvers/zod'
import { useRef, useState } from 'react'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import type { AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { ConfirmButton } from '@/shared/confirm-button'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { PendingOrders } from '@/features/purchasing/PendingOrders'
import { wastageReasonLabel } from '@/features/stock/values'
import { formatDateTime, formatMoney, formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { Textarea } from '@/shared/ui/textarea'
import { TextLink } from '@/shared/ui/text-link'
import { useApprovalsQuery, useApproveMutation, useRejectMutation, type ApprovalRequest, type ApprovalStatus } from './api'

const STATUSES: [ApprovalStatus, string][] = [
  ['pending', 'Pending'],
  ['approved', 'Approved'],
  ['rejected', 'Rejected'],
  ['failed', 'Failed'],
  ['all', 'All'],
]

const DECIDED = 'This request has already been decided by someone else. The list has been reloaded.'
const FAILED = 'Not enough stock now; the request failed.'

const change = ({ adjustment }: ApprovalRequest) =>
  `${adjustment.direction === 'add' ? 'Add' : 'Reduce'} ${formatQuantity(adjustment.quantity)} ${adjustment.unitCode ?? ''}`.trim()

const noteSchema = z.object({ note: z.string().trim().min(3, 'Enter a note of at least 3 characters.').max(500, 'Use up to 500 characters.') })

function RejectDialog({
  request,
  onClose,
  onDecided,
  onCloseAutoFocus,
}: {
  request: ApprovalRequest
  onClose: () => void
  /** Another decision came first. */
  onDecided: () => void
  onCloseAutoFocus: (event: Event) => void
}) {
  const reject = useRejectMutation()
  const form = useForm<{ note: string }>({ resolver: zodResolver(noteSchema), mode: 'onTouched', defaultValues: { note: '' } })
  const { errors } = form.formState
  const failure = reject.error ? problemOf(reject.error) : undefined

  const onSubmit = form.handleSubmit(({ note }) =>
    reject.mutate(
      { approvalId: request.id, version: request.version, note: note.trim() },
      {
        onSuccess: () => {
          toast.success('Request rejected.')
          onClose()
        },
        onError: (cause) => {
          const problem = problemOf(cause)
          if (problem.code === 'approval-already-decided') onDecided()
          else if (problem.fieldErrors.note) form.setError('note', { type: 'server', message: problem.fieldErrors.note.join(' ') })
        },
      },
    ),
  )

  return (
    <Dialog open onOpenChange={(open) => !open && !reject.isPending && onClose()}>
      <DialogContent onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Reject this request?</DialogTitle>
          <DialogDescription>
            {request.adjustment.itemName}: {change(request)}. The stock does not change; the requester sees your note.
          </DialogDescription>
        </DialogHeader>
        <form noValidate aria-label="Reject request" onSubmit={(event) => void onSubmit(event)} aria-busy={reject.isPending} className="grid gap-4">
          {failure && failure.code !== 'approval-already-decided' && !failure.fieldErrors.note && <FormError>{writeMessage(failure)}</FormError>}
          <FormField label="Note" required error={errors.note?.message}>
            {(control) => <Textarea {...control} {...form.register('note')} rows={3} maxLength={500} disabled={reject.isPending} />}
          </FormField>
          <DialogFooter>
            <Button type="button" variant="outline" disabled={reject.isPending} onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" variant="destructive" disabled={reject.isPending}>
              {reject.isPending ? 'Rejecting…' : 'Reject request'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export default function ApprovalsPage() {
  const [status, setStatus] = useState<ApprovalStatus>('pending')
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useApprovalsQuery({ ...toPageParams(pagination), status })
  const approve = useApproveMutation()
  const submitApproval = useCreateSubmit(approve.mutate)
  const [rejecting, setRejecting] = useState<ApprovalRequest>()
  const [message, setMessage] = useState<string>()
  const results = useRef<HTMLElement>(null)
  const total = list.data?.totalCount ?? 0

  const decided = () => {
    setMessage(DECIDED)
    void list.refetch()
  }

  const onApprove = (request: ApprovalRequest) => {
    setMessage(undefined)
    submitApproval(
      { approvalId: request.id, version: request.version },
      () => toast.success(`Approved: ${request.adjustment.itemName}, ${change(request).toLowerCase()}.`),
      (problem: AppProblem) => {
        if (problem.code === 'approval-already-decided') decided()
        else if (problem.code === 'insufficient-stock') setMessage(FAILED)
        else setMessage(writeMessage(problem))
      },
    )
  }

  const columns: Columns<ApprovalRequest> = [
    { id: 'item', header: 'Item', cell: ({ row }) => <TextLink to={`/stock/${row.original.adjustment.stockItemId}`}>{row.original.adjustment.itemName}</TextLink> },
    { id: 'change', header: 'Change', cell: ({ row }) => change(row.original) },
    { id: 'value', header: 'Value', cell: ({ row }) => formatMoney(row.original.amount) },
    {
      id: 'reason',
      header: 'Reason',
      // A wastage waits for approval too; its reason is the kind of wastage, the note being optional (UI-052).
      cell: ({ row: { original: { adjustment } } }) =>
        [adjustment.wastageReason && wastageReasonLabel(adjustment.wastageReason), adjustment.reason].filter(Boolean).join(': '),
    },
    { id: 'who', header: 'Requested by', cell: ({ row }) => row.original.requestedByName ?? '' },
    { id: 'when', header: 'When', cell: ({ row }) => formatDateTime(row.original.requestedAt) },
    {
      id: 'status',
      header: 'Status',
      cell: ({ row: { original } }) => (
        <div className="grid gap-1">
          <span>
            <Badge variant={original.status === 'pending' ? 'outline' : original.status === 'approved' ? 'secondary' : 'destructive'}>
              {STATUSES.find(([code]) => code === original.status)?.[1]}
            </Badge>
          </span>
          {original.adjustment.failureReason && <span className="text-sm text-muted-foreground">{original.adjustment.failureReason}</span>}
          {original.note && <span className="text-sm text-muted-foreground">Note: {original.note}</span>}
        </div>
      ),
    },
    {
      id: 'actions',
      header: () => <span className="sr-only">Actions</span>,
      cell: ({ row: { original } }) =>
        original.status === 'pending' && (
          <div className="flex flex-wrap gap-2">
            <ConfirmButton
              label="Approve"
              accessibleLabel={`Approve ${original.adjustment.itemName}`}
              title="Approve this request?"
              description={`${original.adjustment.itemName}: ${change(original)}, value ${formatMoney(original.amount)}. The stock changes now if enough is on hand.`}
              confirmLabel="Approve"
              disabled={approve.isPending}
              focusAfterClose={results}
              onConfirm={() => onApprove(original)}
            />
            <Button type="button" variant="outline" aria-label={`Reject ${original.adjustment.itemName}`} disabled={approve.isPending} onClick={() => setRejecting(original)}>
              Reject
            </Button>
          </div>
        ),
    },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading approvals" />
    if (!list.data) return <ErrorWithRetry message={`The approvals could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (total === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">{status === 'pending' ? 'Nothing waits for your approval.' : 'No requests with this status.'}</p>
    return <DataTable label="Approval requests" columns={columns} rows={list.data.items} totalCount={total} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Approvals" crumbs={[{ label: 'Home', to: '/' }, { label: 'Approvals' }]} />
      <Tabs defaultValue="stock" activationMode="manual" className="gap-4">
        <TabsList aria-label="Approval type">
          <TabsTrigger value="stock">Stock</TabsTrigger>
          <TabsTrigger value="orders">Purchase orders</TabsTrigger>
        </TabsList>
        <TabsContent value="orders">
          <PendingOrders />
        </TabsContent>
        <TabsContent value="stock">
          <div className="mb-4">
            <FilterSelect
              label="Status"
              value={status}
              onChange={(value) => {
                setStatus(value as ApprovalStatus)
                setPagination(FIRST_PAGE)
                setMessage(undefined)
              }}
              options={STATUSES}
            />
          </div>
          {message && <FormError className="mb-4">{message}</FormError>}
          <section ref={results} tabIndex={-1} aria-label="Approval results" className="rounded-lg focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none">
            {content()}
          </section>
        </TabsContent>
      </Tabs>
      {rejecting && (
        <RejectDialog
          request={rejecting}
          onClose={() => setRejecting(undefined)}
          onDecided={() => {
            setRejecting(undefined)
            decided()
          }}
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            results.current?.focus()
          }}
        />
      )}
    </>
  )
}
