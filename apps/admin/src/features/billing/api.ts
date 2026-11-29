// UI-024: query keys and hooks for the billing settings, subscription invoice and payment operations (Super Admin).
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components, operations } from '@/api/schema'
import { companyKeys } from '@/features/platform-companies/api'
import { subscriptionKeys } from '@/features/subscriptions/api'

type Schemas = components['schemas']
export type BillingSettings = Schemas['BillingSettings']
export type PlatformSettings = Schemas['PlatformSettings']
export type Invoice = Schemas['SubscriptionInvoice']
export type IssueInvoiceRequest = Schemas['IssueInvoiceRequest']
export type ManualPaymentRequest = Schemas['ManualPaymentRequest']
export type Payment = Schemas['SubscriptionPayment']
export type InvoiceListParams = NonNullable<operations['listSubscriptionInvoices']['parameters']['query']>

export const billingKeys = {
  settings: ['billing', 'settings'] as const,
  invoices: ['billing', 'invoices'] as const,
  invoiceList: (params: InvoiceListParams) => ['billing', 'invoices', 'list', params] as const,
  invoice: (id: string) => ['billing', 'invoices', 'one', id] as const,
  payments: ['billing', 'payments'] as const,
  companyPayments: (companyId: string, params: object) => ['billing', 'payments', companyId, params] as const,
}

export function useSettingsQuery() {
  return useQuery({ queryKey: billingKeys.settings, queryFn: () => unwrap(apiClient.GET('/v1/platform/settings')) })
}

export function useSaveBillingSettingsMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: { billing: BillingSettings; version: number }) => unwrap(apiClient.PUT('/v1/platform/settings', { body })),
    onSuccess: (saved) => queryClient.setQueryData(billingKeys.settings, saved),
    // After a version conflict the form takes the latest record and keeps what was typed.
    onError: () => queryClient.invalidateQueries({ queryKey: billingKeys.settings }),
  })
}

export function useInvoicesQuery(params: InvoiceListParams) {
  return useQuery({
    queryKey: billingKeys.invoiceList(params),
    queryFn: () => unwrap(apiClient.GET('/v1/platform/subscription-invoices', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useInvoiceQuery(invoiceId: string) {
  return useQuery({
    queryKey: billingKeys.invoice(invoiceId),
    queryFn: () => unwrap(apiClient.GET('/v1/platform/subscription-invoices/{invoiceId}', { params: { path: { invoiceId } } })),
  })
}

export function useIssueInvoiceMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: IssueInvoiceRequest; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/platform/subscription-invoices', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: billingKeys.invoices }),
  })
}

export function useRecordPaymentMutation(invoice: Pick<Invoice, 'id' | 'companyId'>) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ body, idempotencyKey }: { body: ManualPaymentRequest; idempotencyKey: string }) =>
      unwrap(
        apiClient.POST('/v1/platform/subscription-invoices/{invoiceId}/payments', {
          params: { path: { invoiceId: invoice.id }, header: { 'Idempotency-Key': idempotencyKey } },
          body,
        }),
      ),
    // Also after a refusal. A payment moves the subscription end and can reactivate the company. Not awaited.
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: billingKeys.invoices })
      void queryClient.invalidateQueries({ queryKey: billingKeys.payments })
      void queryClient.invalidateQueries({ queryKey: subscriptionKeys.one(invoice.companyId) })
      void queryClient.invalidateQueries({ queryKey: companyKeys.all })
    },
  })
}

/** The PDF needs the bearer token, so it is fetched and handed to the browser as a download. */
export function useDownloadInvoiceMutation() {
  return useMutation({
    mutationFn: async ({ id, number }: Pick<Invoice, 'id' | 'number'>) => {
      const content = await unwrap(
        apiClient.GET('/v1/platform/subscription-invoices/{invoiceId}/pdf', { params: { path: { invoiceId: id } }, parseAs: 'arrayBuffer' }),
      )
      const url = URL.createObjectURL(new Blob([content as unknown as ArrayBuffer], { type: 'application/pdf' }))
      const link = document.createElement('a')
      link.href = url
      link.download = `${number.replaceAll('/', '-')}.pdf`
      link.click()
      // Later, so the browser has taken the file.
      setTimeout(() => URL.revokeObjectURL(url), 60_000)
    },
  })
}

export function useCompanyPaymentsQuery(companyId: string, params: { page: number; pageSize: number }) {
  return useQuery({
    queryKey: billingKeys.companyPayments(companyId, params),
    queryFn: () => unwrap(apiClient.GET('/v1/platform/companies/{companyId}/payments', { params: { path: { companyId }, query: params } })),
    placeholderData: keepPreviousData,
  })
}
