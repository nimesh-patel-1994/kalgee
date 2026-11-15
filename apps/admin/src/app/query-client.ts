// UI-002: the one QueryClient (staleTime 30 s; retry only network errors and 409 stock-busy / refresh-race).
import { QueryClient } from '@tanstack/react-query'
import { shouldRetry } from '@/api/problem'

export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: { staleTime: 30_000, retry: shouldRetry, refetchOnWindowFocus: false },
      mutations: { retry: shouldRetry },
    },
  })
}
