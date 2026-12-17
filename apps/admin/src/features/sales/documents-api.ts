// UI-078: the invoice PDF and the links that share it (TS-031).
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { fetchAllPages } from '@/shared/paging'

type Schemas = components['schemas']
export type ShareLink = Schemas['InvoiceShareLink']
export type ShareLinkCreated = Schemas['InvoiceShareLinkCreated']
export type ShareChannel = Schemas['InvoiceShareLinkCreate']['channel']
export type PdfFormat = 'a4' | 'thermal'

const linkKey = (salesInvoiceId: string) => ['invoice-share-links', salesInvoiceId] as const

/** The bytes of the invoice PDF; no `format` means the company's invoice template. Never cached. */
export function useInvoicePdfMutation() {
  return useMutation({
    mutationFn: async ({ salesInvoiceId, format }: { salesInvoiceId: string; format?: PdfFormat }) =>
      (await unwrap(
        apiClient.GET('/v1/sales-invoices/{salesInvoiceId}/pdf', { params: { path: { salesInvoiceId }, query: { format } }, parseAs: 'arrayBuffer' }),
      )) as unknown as ArrayBuffer,
    gcTime: 0,
  })
}

export function useShareLinksQuery(salesInvoiceId: string) {
  return useQuery({
    queryKey: linkKey(salesInvoiceId),
    queryFn: () =>
      fetchAllPages((query) => unwrap(apiClient.GET('/v1/sales-invoices/{salesInvoiceId}/share-links', { params: { path: { salesInvoiceId }, query } }))),
    // Opens are counted while the dialog is closed.
    staleTime: 0,
  })
}

/** The answer holds the token: the finished request is not kept, and the caller resets it (SEC-UI-011). */
export function useCreateShareLinkMutation(salesInvoiceId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: Schemas['InvoiceShareLinkCreate']; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/sales-invoices/{salesInvoiceId}/share-links', { params: { path: { salesInvoiceId }, header: { 'Idempotency-Key': idempotencyKey } }, body })),
    gcTime: 0,
    onSettled: () => queryClient.invalidateQueries({ queryKey: linkKey(salesInvoiceId) }),
  })
}

export function useEmailInvoiceMutation(salesInvoiceId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: Schemas['InvoiceEmailRequest']; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/sales-invoices/{salesInvoiceId}/email', { params: { path: { salesInvoiceId }, header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: linkKey(salesInvoiceId) }),
  })
}

export function useRevokeShareLinkMutation(salesInvoiceId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (shareLinkId: string) =>
      unwrap(apiClient.DELETE('/v1/sales-invoices/{salesInvoiceId}/share-links/{shareLinkId}', { params: { path: { salesInvoiceId, shareLinkId } } })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: linkKey(salesInvoiceId) }),
  })
}
