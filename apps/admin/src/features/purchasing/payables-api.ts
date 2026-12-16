// UI-070 to UI-072: debit notes (supplier returns), supplier payments with allocation, the supplier ledger, payable ageing and the bill PDF (TS-028).
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { invoiceFileName, saveFile } from '@/shared/lib/download'
import { fetchAllPages } from '@/shared/paging'

type Schemas = components['schemas']
export type DebitNote = Schemas['DebitNote']
export type DebitNoteCreate = Schemas['DebitNoteCreate']
export type SupplierPayment = Schemas['SupplierPayment']
export type SupplierPaymentCreate = Schemas['SupplierPaymentCreate']
export type AllocationWrite = Schemas['AllocationWrite']
export type PaymentMode = Schemas['PaymentMode']
export type SupplierLedger = Schemas['SupplierLedger']
export type PayableAgeing = Schemas['PayableAgeing']

export interface PageParams {
  page: number
  pageSize: number
}

/** A return or a payment changes the bill's outstanding, the supplier's balance and (a return) the stock. */
const afterWrite = (queryClient: ReturnType<typeof useQueryClient>, ...extra: string[]) => {
  for (const key of ['purchase-bills', 'supplier-ledger', 'payable-ageing', ...extra]) void queryClient.invalidateQueries({ queryKey: [key] })
}

export function useDebitNotesQuery(params: PageParams & { purchaseBillId?: string }, enabled = true) {
  return useQuery({
    enabled,
    queryKey: ['debit-notes', 'list', params],
    queryFn: () => unwrap(apiClient.GET('/v1/debit-notes', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useDebitNoteQuery(debitNoteId: string) {
  return useQuery({
    queryKey: ['debit-notes', 'one', debitNoteId],
    queryFn: () => unwrap(apiClient.GET('/v1/debit-notes/{debitNoteId}', { params: { path: { debitNoteId } } })),
  })
}

export function useCreateDebitNoteMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: DebitNoteCreate; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/debit-notes', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSettled: () => {
      afterWrite(queryClient, 'debit-notes', 'stock', 'alerts')
    },
  })
}

export function useSupplierPaymentsQuery(params: PageParams) {
  return useQuery({
    queryKey: ['supplier-payments', 'list', params],
    queryFn: () => unwrap(apiClient.GET('/v1/supplier-payments', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useSupplierPaymentQuery(supplierPaymentId: string) {
  return useQuery({
    queryKey: ['supplier-payments', 'one', supplierPaymentId],
    queryFn: () => unwrap(apiClient.GET('/v1/supplier-payments/{supplierPaymentId}', { params: { path: { supplierPaymentId } } })),
  })
}

export function useCreatePaymentMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: SupplierPaymentCreate; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/supplier-payments', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSuccess: (payment) => queryClient.setQueryData(['supplier-payments', 'one', payment.id], payment),
    onSettled: () => {
      afterWrite(queryClient, 'supplier-payments')
    },
  })
}

export function useAllocatePaymentMutation(supplierPaymentId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: AllocationWrite[]; idempotencyKey: string }) =>
      unwrap(
        apiClient.POST('/v1/supplier-payments/{supplierPaymentId}/allocations', {
          params: { path: { supplierPaymentId }, header: { 'Idempotency-Key': idempotencyKey } },
          body: { allocations: body },
        }),
      ),
    onSuccess: (payment) => queryClient.setQueryData(['supplier-payments', 'one', supplierPaymentId], payment),
    onSettled: () => {
      afterWrite(queryClient, 'supplier-payments')
    },
  })
}

/** Every open bill of one supplier, for the allocation rows. shortcut(UI-071): all pages are read; upgrade when a supplier has hundreds of open bills. */
export function useOpenBillsQuery(supplierId: string) {
  return useQuery({
    queryKey: ['purchase-bills', 'open', supplierId],
    queryFn: supplierId
      ? async () => fetchAllPages((query) => unwrap(apiClient.GET('/v1/purchase-bills', { params: { query: { ...query, supplierId, status: 'open' } } })))
      : skipToken,
  })
}

export interface LedgerParams extends PageParams {
  fromDate: string
  toDate: string
}

export function useSupplierLedgerQuery(supplierId: string, params: LedgerParams, enabled = true) {
  return useQuery({
    enabled,
    queryKey: ['supplier-ledger', supplierId, params],
    queryFn: () => unwrap(apiClient.GET('/v1/suppliers/{supplierId}/ledger', { params: { path: { supplierId }, query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function usePayableAgeingQuery(params: PageParams & { asOf: string }, enabled = true) {
  return useQuery({
    enabled,
    queryKey: ['payable-ageing', params],
    queryFn: () => unwrap(apiClient.GET('/v1/payables/ageing', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

/** The printable bill with the bearer token, handed to the browser as a download (SEC-UI-010). */
export function useDownloadBillPdfMutation() {
  return useMutation({
    mutationFn: async ({ purchaseBillId, number }: { purchaseBillId: string; number: string }) => {
      const content = await unwrap(apiClient.GET('/v1/purchase-bills/{purchaseBillId}/pdf', { params: { path: { purchaseBillId } }, parseAs: 'arrayBuffer' }))
      saveFile(content as unknown as ArrayBuffer, 'application/pdf', invoiceFileName(number))
    },
  })
}
