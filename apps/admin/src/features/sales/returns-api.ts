// UI-081 to UI-083: credit notes (sales returns), delivery challans and the B2B/B2C sales tax summary (TS-033).
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { invoiceFileName, saveFile } from '@/shared/lib/download'

type Schemas = components['schemas']
export type CreditNote = Schemas['CreditNote']
export type CreditNoteCreate = Schemas['CreditNoteCreate']
export type DeliveryChallan = Schemas['DeliveryChallan']
export type DeliveryChallanCreate = Schemas['DeliveryChallanCreate']
export type DeliveryChallanLine = Schemas['DeliveryChallanLine']
export type ChallanReturnRequest = Schemas['ChallanReturnRequest']
export type ChallanPurpose = Schemas['ChallanPurpose']
export type SalesTaxSummary = Schemas['SalesTaxSummary']
export type SalesTaxAmounts = Schemas['SalesTaxAmounts']

interface PageParams {
  page: number
  pageSize: number
}
export interface ChallanListParams extends PageParams {
  q?: string
  status?: 'all' | 'open' | 'closed'
  purpose?: ChallanPurpose
}

/** Stock, balances, the invoice and the figures of the period all move with a return or a challan. */
const afterWrite = (queryClient: ReturnType<typeof useQueryClient>, ...own: string[]) => {
  for (const key of [...own, 'sales-invoices', 'customers', 'customer-ledger', 'receivable-ageing', 'sales-turnover', 'sales-tax-summary', 'stock', 'alerts', 'sellable-products'])
    void queryClient.invalidateQueries({ queryKey: [key] })
}

export function useCreditNotesQuery(params: PageParams & { salesInvoiceId?: string }, enabled = true) {
  return useQuery({
    enabled,
    queryKey: ['credit-notes', 'list', params],
    queryFn: () => unwrap(apiClient.GET('/v1/credit-notes', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useCreditNoteQuery(creditNoteId: string) {
  return useQuery({
    queryKey: ['credit-notes', 'one', creditNoteId],
    queryFn: () => unwrap(apiClient.GET('/v1/credit-notes/{creditNoteId}', { params: { path: { creditNoteId } } })),
  })
}

export function useCreateCreditNoteMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: CreditNoteCreate; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/credit-notes', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSettled: () => afterWrite(queryClient, 'credit-notes'),
  })
}

export function useDownloadCreditNotePdfMutation() {
  return useMutation({
    mutationFn: async ({ creditNoteId, number }: { creditNoteId: string; number: string }) => {
      const content = await unwrap(apiClient.GET('/v1/credit-notes/{creditNoteId}/pdf', { params: { path: { creditNoteId } }, parseAs: 'arrayBuffer' }))
      saveFile(content as unknown as ArrayBuffer, 'application/pdf', invoiceFileName(number))
    },
  })
}

export function useChallansQuery(params: ChallanListParams) {
  return useQuery({
    queryKey: ['delivery-challans', 'list', params],
    queryFn: () => unwrap(apiClient.GET('/v1/delivery-challans', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useChallanQuery(deliveryChallanId: string | undefined) {
  return useQuery({
    queryKey: ['delivery-challans', 'one', deliveryChallanId ?? ''],
    queryFn: deliveryChallanId ? () => unwrap(apiClient.GET('/v1/delivery-challans/{deliveryChallanId}', { params: { path: { deliveryChallanId } } })) : skipToken,
  })
}

export function useCreateChallanMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: DeliveryChallanCreate; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/delivery-challans', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSettled: () => afterWrite(queryClient, 'delivery-challans'),
  })
}

export function useReturnChallanStockMutation(deliveryChallanId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: ChallanReturnRequest; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/delivery-challans/{deliveryChallanId}/returns', { params: { path: { deliveryChallanId }, header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSettled: () => afterWrite(queryClient, 'delivery-challans'),
  })
}

export function useDownloadChallanPdfMutation() {
  return useMutation({
    mutationFn: async ({ deliveryChallanId, number }: { deliveryChallanId: string; number: string }) => {
      const content = await unwrap(apiClient.GET('/v1/delivery-challans/{deliveryChallanId}/pdf', { params: { path: { deliveryChallanId } }, parseAs: 'arrayBuffer' }))
      saveFile(content as unknown as ArrayBuffer, 'application/pdf', invoiceFileName(number))
    },
  })
}

export function useSalesTaxSummaryQuery(range: { fromDate: string; toDate: string } | undefined) {
  return useQuery({
    queryKey: ['sales-tax-summary', range],
    queryFn: range ? () => unwrap(apiClient.GET('/v1/sales/tax-summary', { params: { query: range } })) : skipToken,
    // A sale or a return in the period changes it.
    staleTime: 0,
  })
}
