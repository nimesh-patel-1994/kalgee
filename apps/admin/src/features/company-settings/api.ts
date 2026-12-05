// UI-033, UI-034: the company's own profile, settings and Master Configuration (Company Admin).
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { authKeys } from '@/features/auth/api'

type Schemas = components['schemas']
export type CompanyProfile = Schemas['CompanyProfile']
export type CompanyProfileUpdate = Schemas['CompanyProfileUpdate']
export type CompanySettings = Schemas['CompanySettings']
export type CompanySettingsUpdate = Schemas['CompanySettingsUpdate']
export type MasterConfiguration = Schemas['MasterConfiguration']
export type Feature = Schemas['MasterConfigurationFeature']
export type FeatureUpdate = Schemas['MasterConfigurationFeatureUpdate']
export type FeatureCode = Schemas['FeatureCode']
export type FeatureSecretName = Schemas['FeatureSecretName']

export const companySetupKeys = {
  profile: ['company-setup', 'profile'] as const,
  settings: ['company-setup', 'settings'] as const,
  masterConfiguration: ['company-setup', 'master-configuration'] as const,
}

export function useProfileQuery() {
  return useQuery({ queryKey: companySetupKeys.profile, queryFn: () => unwrap(apiClient.GET('/v1/company/profile')) })
}

export function useSaveProfileMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: CompanyProfileUpdate) => unwrap(apiClient.PATCH('/v1/company/profile', { body })),
    onSuccess: (saved) => {
      queryClient.setQueryData(companySetupKeys.profile, saved)
      // The top bar shows the company name.
      return queryClient.invalidateQueries({ queryKey: authKeys.me })
    },
  })
}

export function useCompanySettingsQuery() {
  return useQuery({ queryKey: companySetupKeys.settings, queryFn: () => unwrap(apiClient.GET('/v1/company/settings')) })
}

export function useSaveCompanySettingsMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: CompanySettingsUpdate) => unwrap(apiClient.PATCH('/v1/company/settings', { body })),
    // The body can hold the account number: the finished request is not kept (SEC-UI-008).
    gcTime: 0,
    onSuccess: (saved) => queryClient.setQueryData(companySetupKeys.settings, saved),
  })
}

export function useMasterConfigurationQuery() {
  return useQuery({ queryKey: companySetupKeys.masterConfiguration, queryFn: () => unwrap(apiClient.GET('/v1/company/master-configuration')) })
}

export function useSaveFeatureMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ code, body }: { code: FeatureCode; body: FeatureUpdate }) =>
      unwrap(apiClient.PUT('/v1/company/master-configuration/{featureCode}', { params: { path: { featureCode: code } }, body })),
    // The body can hold keys: the finished request is not kept (SEC-UI-008).
    gcTime: 0,
    // The row shows what the server answered; nothing is assumed before that.
    onSuccess: (saved) =>
      queryClient.setQueryData<MasterConfiguration>(
        companySetupKeys.masterConfiguration,
        (current) => current && { ...current, features: current.features.map((feature) => (feature.code === saved.code ? saved : feature)) },
      ),
  })
}
