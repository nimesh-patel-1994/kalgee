// UI-074 to UI-077: customers, sellable products and sales invoices (TS-030).
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { fetchAllPages } from '@/shared/paging'

type Schemas = components['schemas']
export type Customer = Schemas['Customer']
export type CustomerWrite = Schemas['CustomerWrite']
export type CustomerType = Schemas['CustomerType']
export type SellableProduct = Schemas['SellableProduct']
export type SalesInvoice = Schemas['SalesInvoice']
export type SalesInvoiceSummary = Schemas['SalesInvoiceSummary']
export type SalesInvoiceCreate = Schemas['SalesInvoiceCreate']
export type SalesInvoicePreview = Schemas['SalesInvoicePreview']
export type BillType = Schemas['BillType']
export type InvoiceType = Schemas['InvoiceType']

export interface CustomerListParams {
  page: number
  pageSize: number
  q?: string
  customerType?: CustomerType
  active?: boolean
}

export interface InvoiceListParams {
  page: number
  pageSize: number
  q?: string
  customerId?: string
  billType?: BillType
  invoiceType?: InvoiceType
  status?: 'issued' | 'cancelled' | 'open' | 'paid'
  fromDate?: string
  toDate?: string
}

const customerKeys = {
  all: ['customers'] as const,
  list: (params: CustomerListParams) => ['customers', 'list', params] as const,
  one: (id: string) => ['customers', 'one', id] as const,
}

const invoiceKeys = {
  all: ['sales-invoices'] as const,
  list: (params: InvoiceListParams) => ['sales-invoices', 'list', params] as const,
  one: (id: string) => ['sales-invoices', 'one', id] as const,
}

const getCustomers = (query: CustomerListParams) => unwrap(apiClient.GET('/v1/customers', { params: { query } }))

export function useCustomersQuery(params: CustomerListParams, enabled = true) {
  return useQuery({ enabled, queryKey: customerKeys.list(params), queryFn: () => getCustomers(params), placeholderData: keepPreviousData })
}

/** Every active customer, for the filter of the invoice list. */
export function useEveryCustomerQuery(enabled: boolean) {
  return useQuery({ enabled, queryKey: ['customers', 'every'], queryFn: () => fetchAllPages((query) => getCustomers(query)) })
}

export function useCustomerQuery(customerId: string | undefined) {
  return useQuery({
    queryKey: customerKeys.one(customerId ?? ''),
    queryFn: customerId ? () => unwrap(apiClient.GET('/v1/customers/{customerId}', { params: { path: { customerId } } })) : skipToken,
  })
}

export function useCreateCustomerMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: CustomerWrite; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/customers', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: customerKeys.all }),
  })
}

export function useUpdateCustomerMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ customerId, body }: { customerId: string; body: Schemas['CustomerUpdate'] }) =>
      unwrap(apiClient.PUT('/v1/customers/{customerId}', { params: { path: { customerId } }, body })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: customerKeys.all }),
  })
}

export const sellableProductsOptions = (q: string) => ({
  queryKey: ['sellable-products', q],
  queryFn: () => unwrap(apiClient.GET('/v1/sales/products', { params: { query: { page: 1, pageSize: 10, q } } })),
  // Stock moves with every sale.
  staleTime: 0,
})

export function useSellableProductsQuery(q: string) {
  return useQuery({ ...sellableProductsOptions(q), queryFn: q ? sellableProductsOptions(q).queryFn : skipToken })
}

/** The batches of one item a bill may pin: available, not expired, earliest expiry first. */
export function useBatchesQuery(stockItemId: string, enabled: boolean) {
  return useQuery({
    queryKey: ['sellable-products', 'batches', stockItemId],
    queryFn: enabled
      ? () => fetchAllPages((query) => unwrap(apiClient.GET('/v1/sales/products/{itemId}/batches', { params: { path: { itemId: stockItemId }, query } })))
      : skipToken,
    staleTime: 0,
  })
}

/**
 * The server's figures for the invoice as entered; nothing is saved. `productIds` says which lines they were computed
 * for, so that a line added or removed meanwhile does not show another line's figures.
 */
export function usePreviewQuery(body: SalesInvoiceCreate | undefined) {
  return useQuery({
    queryKey: ['sales-invoice-preview', body],
    queryFn: body
      ? async () => ({
          preview: await unwrap(apiClient.POST('/v1/sales-invoices/preview', { body })),
          productIds: body.lines.map((line) => line.productId ?? ''),
        })
      : skipToken,
    placeholderData: keepPreviousData,
    staleTime: 0,
  })
}

export function useInvoicesQuery(params: InvoiceListParams) {
  return useQuery({
    queryKey: invoiceKeys.list(params),
    queryFn: () => unwrap(apiClient.GET('/v1/sales-invoices', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useInvoiceQuery(salesInvoiceId: string) {
  return useQuery({
    queryKey: invoiceKeys.one(salesInvoiceId),
    queryFn: () => unwrap(apiClient.GET('/v1/sales-invoices/{salesInvoiceId}', { params: { path: { salesInvoiceId } } })),
  })
}

/** A sale and its cancellation move stock. */
function useInvoiceMutation<Variables>(mutationFn: (variables: Variables) => Promise<SalesInvoice>) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn,
    onSuccess: (invoice) => queryClient.setQueryData(invoiceKeys.one(invoice.id), invoice),
    onSettled: () => {
      for (const key of ['stock', 'alerts', 'sellable-products', 'sales-turnover', 'delivery-challans']) void queryClient.invalidateQueries({ queryKey: [key] })
      void queryClient.invalidateQueries({ queryKey: invoiceKeys.all, refetchType: 'none' })
    },
  })
}

export const useCreateInvoiceMutation = () =>
  useInvoiceMutation(({ body, idempotencyKey }: { body: SalesInvoiceCreate; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/sales-invoices', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export interface CancelInvoice {
  salesInvoiceId: string
  version: number
  reason: string
}

export const useCancelInvoiceMutation = () =>
  useInvoiceMutation(({ body: { salesInvoiceId, ...body }, idempotencyKey }: { body: CancelInvoice; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/sales-invoices/{salesInvoiceId}/cancel', { params: { path: { salesInvoiceId }, header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )
