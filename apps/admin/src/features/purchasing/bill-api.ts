// UI-069: purchase bills (TS-027) and the bill draft of a goods receipt.
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { saveFile } from '@/shared/lib/download'
import { fetchAllPages } from '@/shared/paging'

type Schemas = components['schemas']
export type PurchaseBill = Schemas['PurchaseBill']
export type PurchaseBillSummary = Schemas['PurchaseBillSummary']
export type PurchaseBillCreate = Schemas['PurchaseBillCreate']
export type PurchaseBillDraft = Schemas['PurchaseBillDraft']

export interface BillListParams {
  page: number
  pageSize: number
  status?: 'open' | 'paid'
}

const keys = {
  all: ['purchase-bills'] as const,
  list: (params: BillListParams) => ['purchase-bills', 'list', params] as const,
  one: (id: string) => ['purchase-bills', 'one', id] as const,
}

export function useBillsQuery(params: BillListParams) {
  return useQuery({
    queryKey: keys.list(params),
    queryFn: () => unwrap(apiClient.GET('/v1/purchase-bills', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useBillQuery(purchaseBillId: string) {
  return useQuery({
    queryKey: keys.one(purchaseBillId),
    queryFn: () => unwrap(apiClient.GET('/v1/purchase-bills/{purchaseBillId}', { params: { path: { purchaseBillId } } })),
  })
}

export const billDraftOptions = (goodsReceiptId: string) => ({
  queryKey: ['bill-drafts', goodsReceiptId],
  queryFn: () => unwrap(apiClient.GET('/v1/goods-receipts/{goodsReceiptId}/bill-draft', { params: { path: { goodsReceiptId } } })),
})

export function useBillDraftQuery(goodsReceiptId: string) {
  return useQuery({ ...billDraftOptions(goodsReceiptId), queryFn: goodsReceiptId ? billDraftOptions(goodsReceiptId).queryFn : skipToken })
}

/** Every receipt (of one supplier) that still has something to bill, for the picker. */
export function useUnbilledReceiptsQuery(supplierId: string, enabled: boolean) {
  return useQuery({
    enabled,
    queryKey: ['goods-receipts', 'unbilled', supplierId],
    queryFn: async () =>
      (await fetchAllPages((query) => unwrap(apiClient.GET('/v1/goods-receipts', { params: { query: { ...query, ...(supplierId && { supplierId }) } } })))).filter(
        (receipt) => !receipt.fullyBilled,
      ),
  })
}

/** A bill changes the payables, the receipt and order it is on, and (a direct bill, or another rate) the stock. */
export function useCreateBillMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: PurchaseBillCreate; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/purchase-bills', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSuccess: (bill) => {
      queryClient.setQueryData(keys.one(bill.id), bill)
      // A cached draft still holds the quantities from before this bill, and the form would open with them.
      queryClient.removeQueries({ queryKey: ['bill-drafts'] })
    },
    onSettled: () => {
      for (const queryKey of [keys.all, ['goods-receipts'], ['purchase-orders'], ['stock'], ['alerts']]) void queryClient.invalidateQueries({ queryKey })
    },
  })
}

/** Sets or replaces the file of a saved bill; the version refuses a change made on an older copy. */
export function useSetBillAttachmentMutation(purchaseBillId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: Schemas['BillAttachment']) =>
      unwrap(apiClient.PUT('/v1/purchase-bills/{purchaseBillId}/attachment', { params: { path: { purchaseBillId } }, body })),
    onSuccess: (bill) => queryClient.setQueryData(keys.one(purchaseBillId), bill),
  })
}

/** An attached file with the bearer token, handed to the browser as a download (SEC-UI-010). */
export function useDownloadFileMutation() {
  return useMutation({
    mutationFn: async ({ fileId, contentType, fileName }: { fileId: string; contentType: string; fileName: string }) => {
      const content = await unwrap(apiClient.GET('/v1/files/{fileId}', { params: { path: { fileId } }, parseAs: 'arrayBuffer' }))
      saveFile(content as unknown as ArrayBuffer, contentType, fileName)
    },
  })
}
