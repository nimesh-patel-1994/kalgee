// UI-053: low-stock and expiry alerts (TS-019).
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'

type Schemas = components['schemas']
export type StockAlert = Schemas['StockAlert']
export type AlertStatus = StockAlert['status']
export type AlertKind = StockAlert['kind']

export interface AlertListParams {
  page: number
  pageSize: number
  status: AlertStatus
  kind?: AlertKind
  itemType?: Schemas['StockItemType']
}

export function useAlertsQuery(params: AlertListParams) {
  return useQuery({
    queryKey: ['alerts', params],
    queryFn: () => unwrap(apiClient.GET('/v1/alerts', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useAcknowledgeAlertMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (alertId: string) => unwrap(apiClient.POST('/v1/alerts/{alertId}/acknowledge', { params: { path: { alertId } } })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['alerts'] }),
  })
}
