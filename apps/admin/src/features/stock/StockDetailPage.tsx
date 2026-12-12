// UI-049, UI-052, UI-053: one item's stock: summary, holdings in FEFO order (the server's order), the ledger, and the actions
// Opening stock, Minimum stock, Record wastage and Adjust.
import { useId, useRef, useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { formatDay, formatMoney, formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { Label } from '@/shared/ui/label'
import { Switch } from '@/shared/ui/switch'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/shared/ui/table'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { AdjustmentDialog } from './AdjustmentDialog'
import { useStockItemQuery, type StockHolding, type StockItemDetail } from './api'
import { StockLedger } from './StockLedger'
import { ThresholdsDialog } from './ThresholdsDialog'
import { ITEM_TYPES } from './values'
import { WastageDialog } from './WastageDialog'

function expiryText(holding: StockHolding) {
  if (!holding.expiryDate) return '–'
  const days = holding.daysToExpiry
  const left = days == null ? '' : days < 0 ? ` (expired ${-days} days ago)` : days === 0 ? ' (expires today)' : ` (${days} days left)`
  return `${formatDay(holding.expiryDate)}${left}`
}

function Holdings({ item, showEmpty, onShowEmpty }: { item: StockItemDetail; showEmpty: boolean; onShowEmpty: (value: boolean) => void }) {
  const switchId = useId()
  const batches = item.holdingKind === 'batch'
  const unitCode = item.unitCode ?? ''
  return (
    <div className="space-y-3">
      <div className="flex items-center gap-3">
        <Switch id={switchId} checked={showEmpty} onCheckedChange={onShowEmpty} />
        <Label htmlFor={switchId}>Show empty</Label>
      </div>
      {item.holdings.length === 0 ? (
        <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No {batches ? 'batches' : 'lots'} with stock.</p>
      ) : (
        <Table aria-label={batches ? 'Batches, first to expire first' : 'Lots, first to expire first'} focusable>
          <TableHeader>
            <TableRow>
              <TableHead className="sticky left-0 z-10 bg-muted">{batches ? 'Batch' : 'Lot'}</TableHead>
              <TableHead>Quantity ({unitCode})</TableHead>
              <TableHead>Unit cost</TableHead>
              {batches && <TableHead>Selling price</TableHead>}
              {batches && <TableHead>MRP</TableHead>}
              {batches && <TableHead>Manufactured</TableHead>}
              <TableHead>Expiry</TableHead>
              {!batches && <TableHead>Supplier</TableHead>}
            </TableRow>
          </TableHeader>
          <TableBody>
            {item.holdings.map((holding) => (
              <TableRow key={holding.id}>
                <TableCell className="sticky left-0 z-10 bg-background font-medium">{holding.number}</TableCell>
                <TableCell>{formatQuantity(holding.quantity)}</TableCell>
                <TableCell>{formatMoney(holding.unitCost)}</TableCell>
                {batches && <TableCell>{holding.sellingPrice != null ? formatMoney(holding.sellingPrice) : '–'}</TableCell>}
                {batches && <TableCell>{holding.mrp != null ? formatMoney(holding.mrp) : '–'}</TableCell>}
                {batches && <TableCell>{holding.manufacturedOn ? formatDay(holding.manufacturedOn) : '–'}</TableCell>}
                <TableCell>{expiryText(holding)}</TableCell>
                {!batches && <TableCell>{holding.supplierName ?? '–'}</TableCell>}
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}
    </div>
  )
}

export default function StockDetailPage() {
  const { stockItemId } = useParams()
  const [params, setParams] = useSearchParams()
  const tab = params.get('tab') === 'ledger' ? 'ledger' : 'holdings'
  const [showEmpty, setShowEmpty] = useState(false)
  const item = useStockItemQuery(stockItemId, showEmpty)
  const canCreate = usePermission('stock', 'create')
  const canEdit = usePermission('stock', 'edit')
  const [dialog, setDialog] = useState<'adjust' | 'wastage' | 'thresholds'>()
  const opener = useRef<HTMLButtonElement>(null)
  const open = (next: typeof dialog, button: HTMLButtonElement) => {
    opener.current = button
    setDialog(next)
  }
  const close = () => setDialog(undefined)
  const onCloseAutoFocus = (event: Event) => {
    event.preventDefault()
    opener.current?.focus()
  }
  const data = item.data
  const title = data?.name ?? 'Stock'
  const typeName = ITEM_TYPES.find(([type]) => type === data?.itemType)?.[1]

  function content() {
    if (item.isPending) return <LoadingRows label="Loading stock" />
    if (!data) return <ErrorWithRetry message={`The stock could not be loaded. ${writeMessage(problemOf(item.error))}`} onRetry={() => void item.refetch()} />
    return (
      <div className="space-y-6">
        <dl className="grid gap-4 rounded-lg border p-4 sm:grid-cols-2 lg:grid-cols-4">
          <div>
            <dt className="text-sm text-muted-foreground">On hand</dt>
            <dd className="flex flex-wrap items-center gap-2 text-lg font-semibold">
              {formatQuantity(data.onHandQty ?? 0)} {data.unitCode}
              {data.belowMinimum && <Badge variant="destructive">Below minimum</Badge>}
            </dd>
          </div>
          <div>
            <dt className="text-sm text-muted-foreground">Minimum</dt>
            <dd>
              {formatQuantity(data.minStockQty ?? 0)} {data.unitCode}
            </dd>
          </div>
          <div>
            <dt className="text-sm text-muted-foreground">Type</dt>
            <dd>{typeName}</dd>
          </div>
          <div>
            <dt className="text-sm text-muted-foreground">Code</dt>
            <dd>{data.code ?? '–'}</dd>
          </div>
        </dl>
        <Tabs value={tab} onValueChange={(next) => setParams(next === 'ledger' ? { tab: next } : {}, { replace: true })} activationMode="manual" className="gap-4">
          <TabsList aria-label="Stock views">
            <TabsTrigger value="holdings">{data.holdingKind === 'batch' ? 'Batches' : 'Lots'}</TabsTrigger>
            <TabsTrigger value="ledger">Ledger</TabsTrigger>
          </TabsList>
          <TabsContent value="holdings">
            <Holdings item={data} showEmpty={showEmpty} onShowEmpty={setShowEmpty} />
          </TabsContent>
          <TabsContent value="ledger">
            <StockLedger stockItemId={data.id} unitCode={data.unitCode ?? ''} />
          </TabsContent>
        </Tabs>
      </div>
    )
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Stock on hand', to: data ? `/stock?type=${data.itemType}` : '/stock' }, { label: title }]}>
        {data && (canCreate || canEdit) && (
          <div className="flex flex-wrap gap-2">
            {canCreate && (
              <Button asChild variant="outline">
                <Link to={`/stock/opening?stockItemId=${data.id}`}>Opening stock</Link>
              </Button>
            )}
            {canEdit && (
              <>
                <Button variant="outline" onClick={(event) => open('thresholds', event.currentTarget)}>
                  Minimum stock
                </Button>
                <Button variant="outline" onClick={(event) => open('wastage', event.currentTarget)}>
                  Record wastage
                </Button>
                <Button onClick={(event) => open('adjust', event.currentTarget)}>Adjust</Button>
              </>
            )}
          </div>
        )}
      </PageHeader>
      {content()}
      {dialog === 'adjust' && data && <AdjustmentDialog item={data} onClose={close} onCloseAutoFocus={onCloseAutoFocus} />}
      {dialog === 'wastage' && data && <WastageDialog item={data} onClose={close} onCloseAutoFocus={onCloseAutoFocus} />}
      {dialog === 'thresholds' && data && (
        <ThresholdsDialog item={data} onClose={close} onCloseAutoFocus={onCloseAutoFocus} onReload={async () => (await item.refetch()).data} />
      )}
    </>
  )
}
