// UI-065 to UI-067: purchase orders (TS-025) and the reads the order form needs.
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { fetchAllPages } from '@/shared/paging'

type Schemas = components['schemas']
export type PurchaseOrder = Schemas['PurchaseOrder']
export type PurchaseOrderSummary = Schemas['PurchaseOrderSummary']
export type PurchaseOrderWrite = Schemas['PurchaseOrderWrite']
export type PurchaseOrderStatus = Schemas['PurchaseOrderStatus']

export interface OrderListParams {
  page: number
  pageSize: number
  q?: string
  status?: PurchaseOrderStatus
  approval?: PurchaseOrderSummary['approval']
  supplierId?: string
}

const keys = {
  all: ['purchase-orders'] as const,
  list: (params: OrderListParams) => ['purchase-orders', 'list', params] as const,
  one: (id: string) => ['purchase-orders', 'one', id] as const,
}

export function useOrdersQuery(params: OrderListParams, enabled = true) {
  return useQuery({
    enabled,
    queryKey: keys.list(params),
    queryFn: () => unwrap(apiClient.GET('/v1/purchase-orders', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useOrderQuery(purchaseOrderId: string | undefined) {
  return useQuery({
    queryKey: keys.one(purchaseOrderId ?? ''),
    queryFn: purchaseOrderId ? () => unwrap(apiClient.GET('/v1/purchase-orders/{purchaseOrderId}', { params: { path: { purchaseOrderId } } })) : skipToken,
  })
}

/** Every write, whatever its outcome, re-reads the orders (and the pending count in the menu). */
function useOrderMutation<Variables>(mutationFn: (variables: Variables) => Promise<PurchaseOrder>) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn,
    onSuccess: (order) => queryClient.setQueryData(keys.one(order.id), order),
    onSettled: () => queryClient.invalidateQueries({ queryKey: keys.all }),
  })
}

export const useCreateOrderMutation = () =>
  useOrderMutation(({ body, idempotencyKey }: { body: PurchaseOrderWrite; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/purchase-orders', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export const useUpdateOrderMutation = () =>
  useOrderMutation(({ purchaseOrderId, body }: { purchaseOrderId: string; body: Schemas['PurchaseOrderUpdate'] }) =>
    unwrap(apiClient.PUT('/v1/purchase-orders/{purchaseOrderId}', { params: { path: { purchaseOrderId } }, body })),
  )

/** `purchaseOrderId` is part of the keyed body, so each order gets its own key. */
export interface OrderDecision {
  purchaseOrderId: string
  version: number
  note?: string
}

export const useSubmitOrderMutation = () =>
  useOrderMutation(({ body: { purchaseOrderId, version }, idempotencyKey }: { body: OrderDecision; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/purchase-orders/{purchaseOrderId}/submit', { params: { path: { purchaseOrderId }, header: { 'Idempotency-Key': idempotencyKey } }, body: { version } })),
  )

export const useApproveOrderMutation = () =>
  useOrderMutation(({ body: { purchaseOrderId, ...body }, idempotencyKey }: { body: OrderDecision; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/purchase-orders/{purchaseOrderId}/approve', { params: { path: { purchaseOrderId }, header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export const useRejectOrderMutation = () =>
  useOrderMutation(({ purchaseOrderId, ...body }: OrderDecision) =>
    unwrap(apiClient.POST('/v1/purchase-orders/{purchaseOrderId}/reject', { params: { path: { purchaseOrderId } }, body })),
  )

export const useCancelOrderMutation = () =>
  useOrderMutation(({ purchaseOrderId, version }: OrderDecision) =>
    unwrap(apiClient.POST('/v1/purchase-orders/{purchaseOrderId}/cancel', { params: { path: { purchaseOrderId } }, body: { version } })),
  )

export const useOrderFromAlertMutation = () =>
  useOrderMutation(({ body: { alertId, supplierId }, idempotencyKey }: { body: { alertId: string; supplierId?: string }; idempotencyKey: string }) =>
    unwrap(
      apiClient.POST('/v1/alerts/{alertId}/purchase-order', {
        params: { path: { alertId }, header: { 'Idempotency-Key': idempotencyKey } },
        ...(supplierId && { body: { supplierId } }),
      }),
    ),
  )

/** Every supplier; the form and the picker offer the active ones, the list filter all of them. */
export function useEverySupplierQuery(enabled = true) {
  return useQuery({
    enabled,
    queryKey: ['suppliers', 'every'],
    queryFn: () => fetchAllPages((query) => unwrap(apiClient.GET('/v1/suppliers', { params: { query } }))),
  })
}

const ITEM_TYPES = ['finished-good', 'raw-material', 'packing', 'label'] as const

/** Every stock item of every type, for the line picker. */
export function useEveryStockItemQuery() {
  return useQuery({
    queryKey: ['stock', 'items', 'every'],
    queryFn: async () =>
      (
        await Promise.all(ITEM_TYPES.map((itemType) => fetchAllPages((query) => unwrap(apiClient.GET('/v1/stock/items', { params: { query: { ...query, itemType } } })))))
      ).flat(),
  })
}

/** The GST rate of a finished good's product; undefined when it cannot be read (the user then chooses). */
export function useFetchProductRate() {
  const queryClient = useQueryClient()
  return async (productId: string) => {
    try {
      const product = await queryClient.fetchQuery({
        queryKey: ['products', 'rate', productId],
        queryFn: () => unwrap(apiClient.GET('/v1/products/{productId}', { params: { path: { productId } } })),
      })
      return product.taxType === 'taxable' ? product.rates?.igstRate : 0
    } catch {
      return undefined
    }
  }
}

/** Intra or inter state for a supplier: the server decides with the company's own state as the other side. */
export function useSupplyTypeQuery(supplierStateCode: string | undefined) {
  return useQuery({
    queryKey: ['tax', 'supply-type', supplierStateCode],
    queryFn: supplierStateCode
      ? async () => (await unwrap(apiClient.POST('/v1/tax/place-of-supply', { body: { buyerStateCode: supplierStateCode } }))).supplyType
      : skipToken,
  })
}
