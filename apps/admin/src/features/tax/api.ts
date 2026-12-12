// UI-040: the tax master (read only) and the company's default tax.
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { companySetupKeys } from '@/features/company-settings/api'
import { MAX_PAGE_SIZE } from '@/shared/paging'

type Schemas = components['schemas']
export type TaxRate = Schemas['TaxRate']
export type HsnCode = Schemas['HsnCode']
export type TaxDefaults = Schemas['CompanyTaxDefaults']
export type TaxDefaultsUpdate = Schemas['CompanyTaxDefaultsUpdate']
export type RateChange = Schemas['TaxRateChange']
export interface HsnParams {
  page: number
  pageSize: number
  q?: string
}

const taxKeys = {
  systems: ['tax', 'systems'] as const,
  rates: (systemCode: string) => ['tax', 'rates', systemCode] as const,
  hsn: (params: HsnParams) => ['tax', 'hsn', params] as const,
  defaults: ['tax', 'defaults'] as const,
  changes: ['tax', 'changes'] as const,
}

const onePage = { page: 1, pageSize: MAX_PAGE_SIZE }

export function useTaxSystemsQuery() {
  return useQuery({ queryKey: taxKeys.systems, queryFn: () => unwrap(apiClient.GET('/v1/tax/systems', { params: { query: onePage } })) })
}

/** The rates of a system, lowest first; the list is small, so one page holds it. */
export function useTaxRatesQuery(systemCode: string, enabled = true) {
  return useQuery({
    enabled,
    queryKey: taxKeys.rates(systemCode),
    queryFn: () => unwrap(apiClient.GET('/v1/tax/rates', { params: { query: { ...onePage, systemCode } } })),
  })
}

export function useHsnCodesQuery(params: HsnParams, enabled = true) {
  return useQuery({
    enabled,
    queryKey: taxKeys.hsn(params),
    queryFn: () => unwrap(apiClient.GET('/v1/tax/hsn-codes', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useTaxDefaultsQuery() {
  return useQuery({ queryKey: taxKeys.defaults, queryFn: () => unwrap(apiClient.GET('/v1/company/tax-defaults')) })
}

/** The server answers the last 30 days unless asked, and at most 366 days; the margin tolerates a client clock that is behind. */
const HISTORY_DAYS = 360

/** Rate changes, newest first (the server's order). */
export function useRateChangesQuery(params: { page: number; pageSize: number }) {
  return useQuery({
    queryKey: [...taxKeys.changes, params],
    // shortcut(UI-058): the last 12 months only; upgrade with a date filter when older changes must be shown.
    queryFn: () => {
      const from = new Date(Date.now() - HISTORY_DAYS * 86_400_000).toISOString()
      return unwrap(apiClient.GET('/v1/tax/rate-changes', { params: { query: { ...params, from } } }))
    },
    placeholderData: keepPreviousData,
    staleTime: 0, // opened right after a change, it must show that change
  })
}

export function useSaveTaxDefaultsMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: TaxDefaultsUpdate) => unwrap(apiClient.PUT('/v1/company/tax-defaults', { body })),
    onSuccess: (saved) => {
      queryClient.setQueryData<TaxDefaults>(taxKeys.defaults, saved)
      // The history gains a row; Master Configuration shows whether the default tax is set; products on the default follow it.
      return Promise.all([
        queryClient.invalidateQueries({ queryKey: ['products'] }),
        queryClient.invalidateQueries({ queryKey: taxKeys.changes }),
        queryClient.invalidateQueries({ queryKey: companySetupKeys.masterConfiguration }),
      ])
    },
  })
}
