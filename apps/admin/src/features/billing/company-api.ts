// UI-025: the company's own invoices, their PDF and the online payment order (Company Admin).
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect } from 'react'
import { apiClient, unwrap } from '@/api/client'
import { newIdempotencyKey } from '@/api/idempotency'
import { invoiceFileName, saveFile } from '@/shared/lib/download'
import type { Invoice } from './api'

export const myBillingKeys = {
  subscription: ['billing', 'my-subscription'] as const,
  invoices: (params: { page: number; pageSize: number }) => ['billing', 'my-invoices', params] as const,
}

/** UI-035: the current plan, its usage and renewal date. */
export function useMySubscriptionQuery() {
  return useQuery({ queryKey: myBillingKeys.subscription, queryFn: () => unwrap(apiClient.GET('/v1/company/subscription')) })
}

/** With `until`, the list is read again every `everyMs` until that invoice shows as paid. */
export function useMyInvoicesQuery(params: { page: number; pageSize: number }, until?: { invoiceId: string; everyMs: number }) {
  return useQuery({
    queryKey: myBillingKeys.invoices(params),
    queryFn: () => unwrap(apiClient.GET('/v1/company/subscription/invoices', { params: { query: params } })),
    placeholderData: keepPreviousData,
    refetchInterval: (query) =>
      until && !query.state.data?.items.some((i) => i.id === until.invoiceId && i.status === 'paid') ? until.everyMs : false,
  })
}

/** A paid invoice can change the plan's status, period and renewal date. */
export function useRefreshSubscriptionWhenPaid(paid: boolean) {
  const queryClient = useQueryClient()
  useEffect(() => {
    if (paid) void queryClient.invalidateQueries({ queryKey: myBillingKeys.subscription })
  }, [paid, queryClient])
}

const REPORTED = ['billing', 'reported-payments'] as const
const NONE: string[] = []

/**
 * Invoices whose checkout reported success: they are not offered for payment again until the list shows them paid.
 * shortcut(UI-025): kept in memory only, so a page reload forgets them; upgrade when the API reports a pending payment.
 */
export function useReportedPayments() {
  const queryClient = useQueryClient()
  const { data = NONE } = useQuery<string[]>({ queryKey: REPORTED, queryFn: skipToken, gcTime: Infinity })
  const report = (invoiceId: string) => queryClient.setQueryData<string[]>(REPORTED, (ids = NONE) => [...ids, invoiceId])
  return [data, report] as const
}

export function useDownloadMyInvoiceMutation() {
  return useMutation({
    mutationFn: async ({ id, number }: Pick<Invoice, 'id' | 'number'>) => {
      const content = await unwrap(
        apiClient.GET('/v1/company/subscription/invoices/{invoiceId}/pdf', { params: { path: { invoiceId: id } }, parseAs: 'arrayBuffer' }),
      )
      saveFile(content as unknown as ArrayBuffer, 'application/pdf', invoiceFileName(number))
    },
  })
}

export function useCreateOrderMutation() {
  return useMutation({
    // A new key for each click (TS-022): the server reuses an open order by itself.
    mutationFn: (invoiceId: string) =>
      unwrap(
        apiClient.POST('/v1/company/subscription/invoices/{invoiceId}/razorpay-order', {
          params: { path: { invoiceId }, header: { 'Idempotency-Key': newIdempotencyKey() } },
        }),
      ),
    retry: false,
  })
}
