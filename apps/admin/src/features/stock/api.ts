// UI-046, UI-047, UI-049: stock on hand, holdings, ledger, FEFO preview, opening stock and adjustments (TS-017).
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { usePermission } from '@/features/access/permissions'
import { useSuppliersQuery } from '@/features/masters/api'
import { MAX_PAGE_SIZE } from '@/shared/paging'

type Schemas = components['schemas']
export type StockItemType = Schemas['StockItemType']
export type StockItemSummary = Schemas['StockItemSummary']
export type StockItemDetail = Schemas['StockItemDetail']
export type StockHolding = Schemas['StockHolding']
export type StockMovement = Schemas['StockMovement']
export type StockAdjustment = Schemas['StockAdjustment']
export type MovementSource = Schemas['MovementSource']
export type AdjustmentStatus = Schemas['AdjustmentStatus']
export type WastageReason = Schemas['WastageReason']
export type WastageEntry = Schemas['WastageEntry']
export type ExpiryEntry = Schemas['ExpiryEntry']
export type ValuationItem = Schemas['StockValuation']['items'][number]

export interface WastageListParams {
  page: number
  pageSize: number
  from: string
  to: string
  itemType?: StockItemType
  reason?: WastageReason
}

export interface ExpiryParams {
  page: number
  pageSize: number
  withinDays: number
  itemType?: StockItemType
}

export interface ValuationParams {
  page: number
  pageSize: number
  itemType?: StockItemType
}

export interface StockListParams {
  itemType: StockItemType
  page: number
  pageSize: number
  q?: string
}

export interface MovementParams {
  page: number
  pageSize: number
  from: string
  to: string
  source?: MovementSource
}

export interface AdjustmentListParams {
  page: number
  pageSize: number
  status?: AdjustmentStatus
}

export const stockKeys = {
  all: ['stock'] as const,
  list: (params: StockListParams) => ['stock', 'list', params] as const,
  one: (stockItemId: string, includeEmpty: boolean) => ['stock', 'one', stockItemId, includeEmpty] as const,
  movements: (stockItemId: string, params: MovementParams) => ['stock', 'movements', stockItemId, params] as const,
  preview: (stockItemId: string, quantity: number, holdingId: string | undefined) => ['stock', 'preview', stockItemId, quantity, holdingId] as const,
  adjustments: (params: AdjustmentListParams) => ['stock', 'adjustments', params] as const,
  wastage: (params: WastageListParams) => ['stock', 'wastage', params] as const,
  expiry: (params: ExpiryParams) => ['stock', 'expiry', params] as const,
  valuation: (params: ValuationParams) => ['stock', 'valuation', params] as const,
}

const LIST_FIELDS = 'name,code,unitCode,onHandQty,minStockQty,belowMinimum,nearestExpiry'

export function useStockItemsQuery(params: StockListParams) {
  return useQuery({
    queryKey: stockKeys.list(params),
    queryFn: () => unwrap(apiClient.GET('/v1/stock/items', { params: { query: { ...params, fields: LIST_FIELDS } } })),
    placeholderData: keepPreviousData,
  })
}

export function useStockItemQuery(stockItemId: string | undefined, includeEmpty = false) {
  return useQuery({
    queryKey: stockKeys.one(stockItemId ?? '', includeEmpty),
    queryFn: stockItemId
      ? () => unwrap(apiClient.GET('/v1/stock/items/{stockItemId}', { params: { path: { stockItemId }, query: { includeEmpty } } }))
      : skipToken,
    placeholderData: keepPreviousData,
  })
}

export function useStockMovementsQuery(stockItemId: string, params: MovementParams, enabled: boolean) {
  return useQuery({
    enabled,
    queryKey: stockKeys.movements(stockItemId, params),
    queryFn: () => unwrap(apiClient.GET('/v1/stock/items/{stockItemId}/movements', { params: { path: { stockItemId }, query: params } })),
    placeholderData: keepPreviousData,
  })
}

/** The FEFO lines for a quantity (read-only, no lock; the posting decides). `quantity` undefined: nothing to preview yet. */
export function useAllocationPreviewQuery(stockItemId: string, quantity: number | undefined, holdingId?: string) {
  return useQuery({
    queryKey: stockKeys.preview(stockItemId, quantity ?? 0, holdingId),
    queryFn:
      quantity !== undefined
        ? () =>
            unwrap(
              apiClient.GET('/v1/stock/items/{stockItemId}/allocation-preview', {
                params: { path: { stockItemId }, query: { quantity, ...(holdingId && { holdingId }) } },
              }),
            )
        : skipToken,
    staleTime: 0,
  })
}

/** Adjustments and wastage entries together: a wastage waiting for approval is followed here too (UI-047). */
export function useStockAdjustmentsQuery(params: AdjustmentListParams) {
  return useQuery({
    queryKey: stockKeys.adjustments(params),
    queryFn: () => unwrap(apiClient.GET('/v1/stock/adjustments', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useWastageQuery(params: WastageListParams, enabled: boolean) {
  return useQuery({
    enabled,
    queryKey: stockKeys.wastage(params),
    queryFn: () => unwrap(apiClient.GET('/v1/stock/wastage', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useBatchExpiryQuery(params: ExpiryParams) {
  return useQuery({
    queryKey: stockKeys.expiry(params),
    queryFn: () => unwrap(apiClient.GET('/v1/stock/expiry', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useValuationQuery(params: ValuationParams) {
  return useQuery({
    queryKey: stockKeys.valuation(params),
    queryFn: () => unwrap(apiClient.GET('/v1/stock/valuation', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

function useStockMutation<Variables, Result>(mutationFn: (variables: Variables) => Promise<Result>) {
  const queryClient = useQueryClient()
  // A posting, whatever its outcome, re-reads the stock, the ledger and the approval inbox.
  return useMutation({
    mutationFn,
    // The stock masters show the quantity on hand too (UI-050 to UI-052).
    onSettled: () => Promise.all([stockKeys.all, ['approvals'], ['stock-masters']].map((queryKey) => queryClient.invalidateQueries({ queryKey }))),
  })
}

export const useOpeningStockMutation = () =>
  useStockMutation(({ body, idempotencyKey }: { body: Schemas['OpeningStockRequest']; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/stock/opening', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

/** 201 applied, 202 waiting for approval: the answer's `status` tells which. */
export const useCreateAdjustmentMutation = () =>
  useStockMutation(({ body, idempotencyKey }: { body: Schemas['StockAdjustmentRequest']; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/stock/adjustments', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export const useStockReceiptMutation = () =>
  useStockMutation(({ body, idempotencyKey }: { body: Schemas['StockReceiptRequest']; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/stock/receipts', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

/** 201 posted, 202 waiting for approval: the answer's `status` tells which. */
export const useRecordWastageMutation = () =>
  useStockMutation(({ body, idempotencyKey }: { body: Schemas['WastageRequest']; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/stock/wastage', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export function useThresholdsMutation(stockItemId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: Schemas['StockThresholdsUpdate']) =>
      unwrap(apiClient.PUT('/v1/stock/items/{stockItemId}/thresholds', { params: { path: { stockItemId } }, body })),
    // The answer is the item as stored: the summary and its badge show it at once.
    onSuccess: (item) => queryClient.setQueriesData<StockItemDetail>({ queryKey: ['stock', 'one', stockItemId] }, (old) => old && { ...old, ...item }),
    onSettled: () => queryClient.invalidateQueries({ queryKey: stockKeys.all }),
  })
}

/** The active suppliers to choose a lot's supplier from; undefined while loading or without `suppliers:view`. */
export function useSupplierChoices(kind: 'batch' | 'lot') {
  const canView = usePermission('suppliers', 'view')
  // shortcut(UI-046): the first 100 active suppliers are offered; upgrade to a searchable picker when a company has more.
  const wanted = kind === 'lot' && canView
  const suppliers = useSuppliersQuery({ page: 1, pageSize: MAX_PAGE_SIZE, active: true }, wanted)
  return wanted ? suppliers.data?.items : undefined
}
