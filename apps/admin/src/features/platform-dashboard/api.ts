// UI-026: the platform dashboard and its three reports (Super Admin).
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'

export type ReportKind = components['schemas']['PlatformReport']['report']

export function useDashboardQuery(days: number) {
  return useQuery({
    queryKey: ['platform', 'dashboard', days],
    queryFn: () => unwrap(apiClient.GET('/v1/platform/dashboard', { params: { query: { days } } })),
    placeholderData: keepPreviousData,
  })
}

export function useReportQuery(report: ReportKind, range: { from: string; to: string }, enabled: boolean) {
  return useQuery({
    queryKey: ['platform', 'report', report, range],
    queryFn: () => unwrap(apiClient.GET('/v1/platform/reports/{report}', { params: { path: { report }, query: range } })),
    enabled,
  })
}
