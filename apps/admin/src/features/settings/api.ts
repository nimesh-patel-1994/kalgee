// UI-029: saving platform settings. Reading shares the query of the billing settings (UI-024).
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { billingKeys } from '@/features/billing/api'

export type SettingsUpdate = components['schemas']['PlatformSettingsUpdate']
export type SecretName = components['schemas']['SecretState']['name']

export function useSaveSettingsMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: SettingsUpdate) => unwrap(apiClient.PUT('/v1/platform/settings', { body })),
    // The request body can hold secret values: the finished request is not kept (REQ-016).
    gcTime: 0,
    onSuccess: (saved) => queryClient.setQueryData(billingKeys.settings, saved),
    // After a version conflict the form takes the latest record and keeps what was typed.
    onError: () => queryClient.invalidateQueries({ queryKey: billingKeys.settings }),
  })
}
