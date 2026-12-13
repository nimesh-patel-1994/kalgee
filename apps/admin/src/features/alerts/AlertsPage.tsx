// UI-053: the company's stock alerts by status, with kind and type filters; acknowledging does not resolve (the daily job does).
// Status and kind live in the address, so the dashboard widgets can link to their list.
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { CreatePoButton } from '@/features/purchasing/CreatePoButton'
import type { StockItemType } from '@/features/stock/api'
import { ITEM_TYPES, typeLabel } from '@/features/stock/values'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { formatDateTime } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { TextLink } from '@/shared/ui/text-link'
import { useAcknowledgeAlertMutation, useAlertsQuery, type AlertKind, type AlertStatus, type StockAlert } from './api'
import { ALERT_KINDS, alertText } from './words'

const ALL = 'all'
const STATUSES: [AlertStatus, string][] = [
  ['open', 'Open'],
  ['acknowledged', 'Acknowledged'],
  ['resolved', 'Resolved'],
]

export default function AlertsPage() {
  const [params, setParams] = useSearchParams()
  const status = STATUSES.find(([code]) => code === params.get('status'))?.[0] ?? 'open'
  const kind = ALERT_KINDS.find(([code]) => code === params.get('kind'))?.[0] ?? ALL
  const [itemType, setItemType] = useState(ALL)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useAlertsQuery({
    ...toPageParams(pagination),
    status,
    ...(kind !== ALL && { kind: kind as AlertKind }),
    ...(itemType !== ALL && { itemType: itemType as StockItemType }),
  })
  const acknowledge = useAcknowledgeAlertMutation()
  const canEdit = usePermission('alerts', 'edit')
  const firstPage = () => setPagination((current) => ({ ...current, pageIndex: 0 }))
  const show = (nextStatus: string, nextKind: string) => {
    setParams({ ...(nextStatus !== 'open' && { status: nextStatus }), ...(nextKind !== ALL && { kind: nextKind }) }, { replace: true })
    firstPage()
  }

  const columns: Columns<StockAlert> = [
    { id: 'item', header: 'Item', cell: ({ row }) => <TextLink to={`/stock/${row.original.stockItemId}`}>{row.original.itemName}</TextLink> },
    { id: 'kind', header: 'Alert', cell: ({ row }) => ALERT_KINDS.find(([code]) => code === row.original.kind)?.[1] },
    { id: 'type', header: 'Type', cell: ({ row }) => typeLabel(row.original.itemType) },
    { id: 'details', header: 'Details', cell: ({ row }) => alertText(row.original) },
    { id: 'raised', header: 'Raised', cell: ({ row }) => formatDateTime(row.original.raisedAt) },
    {
      id: 'state',
      header: status === 'resolved' ? 'Resolved on' : 'Acknowledged by',
      cell: ({ row: { original: alert } }) => {
        if (status === 'resolved') return alert.resolvedAt ? formatDateTime(alert.resolvedAt) : ''
        if (alert.acknowledgedAt) return `${alert.acknowledgedByName ?? ''}, ${formatDateTime(alert.acknowledgedAt)}`
        if (!canEdit) return 'Not yet'
        return (
          <Button
            type="button"
            variant="outline"
            aria-label={`Acknowledge ${alert.itemName}: ${alertText(alert)}`}
            disabled={acknowledge.isPending}
            onClick={() => acknowledge.mutate(alert.id, { onSuccess: () => toast.success(`Acknowledged: ${alert.itemName}.`) })}
          >
            Acknowledge
          </Button>
        )
      },
    },
    { id: 'order', header: () => <span className="sr-only">Purchase order</span>, cell: ({ row }) => <CreatePoButton alert={row.original} /> },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading alerts" />
    if (!list.data) return <ErrorWithRetry message={`The alerts could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) {
      return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No {status} alerts.</p>
    }
    return <DataTable label="Alerts, newest first" columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Alerts" crumbs={[{ label: 'Home', to: '/' }, { label: 'Alerts' }]} />
      <Tabs value={status} onValueChange={(next) => show(next, kind)} activationMode="manual" className="gap-4">
        <div className="overflow-x-auto">
          <TabsList aria-label="Alert status">
            {STATUSES.map(([code, label]) => (
              <TabsTrigger key={code} value={code}>
                {label}
              </TabsTrigger>
            ))}
          </TabsList>
        </div>
        <TabsContent value={status} className="space-y-4">
          <div className="flex flex-wrap gap-3">
            <FilterSelect label="Kind" value={kind} onChange={(value) => show(status, value)} options={[[ALL, 'All kinds'], ...ALERT_KINDS]} />
            <FilterSelect
              label="Type"
              value={itemType}
              onChange={(value) => {
                setItemType(value)
                firstPage()
              }}
              options={[[ALL, 'All types'], ...ITEM_TYPES]}
            />
          </div>
          {acknowledge.isError && <FormError>The alert was not acknowledged. {writeMessage(problemOf(acknowledge.error))}</FormError>}
          {content()}
        </TabsContent>
      </Tabs>
    </>
  )
}
