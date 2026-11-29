// UI-012: the own profile.
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { authKeys } from '@/features/auth/api'

export function useUpdateMeMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: components['schemas']['UpdateMeRequest']) => unwrap(apiClient.PATCH('/v1/me', { body })),
    onSuccess: (me) => queryClient.setQueryData(authKeys.me, me),
    onError: () => queryClient.invalidateQueries({ queryKey: authKeys.me }), // a 409 needs the latest version
  })
}
