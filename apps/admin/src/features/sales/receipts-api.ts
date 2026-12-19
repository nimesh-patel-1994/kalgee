// UI-079, UI-080: customer receipts with allocation, the customer ledger, receivable ageing and the turnover (TS-032).
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { fetchAllPages } from '@/shared/paging'

type Schemas = components['schemas']
export type CustomerReceipt = Schemas['CustomerReceipt']
export type CustomerReceiptCreate = Schemas['CustomerReceiptCreate']
export type ReceiptAllocationWrite = Schemas['ReceiptAllocationWrite']
export type PaymentMode = Schemas['PaymentMode']
export type CustomerLedger = Schemas['CustomerLedger']
export type ReceivableAgeing = Schemas['ReceivableAgeing']
export type SalesTurnover = Schemas['SalesTurnover']

export interface PageParams {
  page: number
  pageSize: number
}

/** A receipt changes the invoices' outstanding, the customers' balances, the ledger and the ageing. */
const afterWrite = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ['sales-invoices', 'customers', 'customer-ledger', 'receivable-ageing', 'customer-receipts']) void queryClient.invalidateQueries({ queryKey: [key] })
}

export function useReceiptsQuery(params: PageParams) {
  return useQuery({
    queryKey: ['customer-receipts', 'list', params],
    queryFn: () => unwrap(apiClient.GET('/v1/customer-receipts', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useReceiptQuery(customerReceiptId: string) {
  return useQuery({
    queryKey: ['customer-receipts', 'one', customerReceiptId],
    queryFn: () => unwrap(apiClient.GET('/v1/customer-receipts/{customerReceiptId}', { params: { path: { customerReceiptId } } })),
  })
}

export function useCreateReceiptMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: CustomerReceiptCreate; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/customer-receipts', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSuccess: (receipt) => queryClient.setQueryData(['customer-receipts', 'one', receipt.id], receipt),
    onSettled: () => afterWrite(queryClient),
  })
}

export function useAllocateReceiptMutation(customerReceiptId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: ReceiptAllocationWrite[]; idempotencyKey: string }) =>
      unwrap(
        apiClient.POST('/v1/customer-receipts/{customerReceiptId}/allocations', {
          params: { path: { customerReceiptId }, header: { 'Idempotency-Key': idempotencyKey } },
          body: { allocations: body },
        }),
      ),
    onSuccess: (receipt) => queryClient.setQueryData(['customer-receipts', 'one', customerReceiptId], receipt),
    onSettled: () => afterWrite(queryClient),
  })
}

/** Every open invoice of one customer, for the allocation rows. shortcut(UI-079): all pages are read; upgrade when a customer has hundreds of open invoices. */
export function useOpenInvoicesQuery(customerId: string) {
  return useQuery({
    queryKey: ['sales-invoices', 'open', customerId],
    queryFn: customerId
      ? async () => fetchAllPages((query) => unwrap(apiClient.GET('/v1/sales-invoices', { params: { query: { ...query, customerId, status: 'open' } } })))
      : skipToken,
  })
}

export interface LedgerParams extends PageParams {
  fromDate: string
  toDate: string
}

export function useCustomerLedgerQuery(customerId: string, params: LedgerParams, enabled = true) {
  return useQuery({
    enabled,
    queryKey: ['customer-ledger', customerId, params],
    queryFn: () => unwrap(apiClient.GET('/v1/customers/{customerId}/ledger', { params: { path: { customerId }, query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useReceivableAgeingQuery(params: PageParams & { asOf: string }, enabled = true) {
  return useQuery({
    enabled,
    queryKey: ['receivable-ageing', params],
    queryFn: () => unwrap(apiClient.GET('/v1/receivables/ageing', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useTurnoverQuery() {
  return useQuery({
    queryKey: ['sales-turnover'],
    queryFn: () => unwrap(apiClient.GET('/v1/sales/turnover', { params: { query: {} } })),
  })
}
