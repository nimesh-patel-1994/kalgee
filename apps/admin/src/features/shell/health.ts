// UI-001 (getHealth, dev banner only). Query-key factory + hook pattern for later features (UI-002).
import { useQuery } from '@tanstack/react-query'
import { apiClient } from '@/api/client'
import { ProblemError, toProblem } from '@/api/problem'

export const healthKeys = { all: ['health'] as const }

export function useHealthQuery(enabled: boolean) {
  return useQuery({
    queryKey: healthKeys.all,
    queryFn: async () => {
      const { data, error, response } = await apiClient.GET('/health')
      if (response.ok) return data!
      if (response.status === 503 && error) return error // 503 body is a Health document: "unhealthy", not a failure
      throw new ProblemError(toProblem(error, response.status))
    },
    enabled,
    refetchInterval: 30_000,
  })
}
