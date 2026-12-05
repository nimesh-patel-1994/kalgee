// UI-038: units of measure and their conversions.
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { fetchAllPages } from '@/shared/paging'

type Schemas = components['schemas']
export type Unit = Schemas['Unit']
export type UnitWrite = Schemas['UnitWrite']
export type ConversionWrite = Schemas['UnitConversionWrite']
export interface ConvertInput {
  quantity: number
  fromUnitId: string
  toUnitId: string
}

const unitKeys = {
  all: ['units'] as const,
  page: (params: { page: number; pageSize: number }) => ['units', 'page', params] as const,
  every: ['units', 'every'] as const,
  convert: (input: ConvertInput | undefined) => ['units', 'convert', input] as const,
}

export function useUnitsQuery(params: { page: number; pageSize: number }) {
  return useQuery({
    queryKey: unitKeys.page(params),
    queryFn: () => unwrap(apiClient.GET('/v1/units', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

const everyUnit = () => fetchAllPages((query) => unwrap(apiClient.GET('/v1/units', { params: { query } })))

/** Every unit, for the choices of the form and of the conversion check. */
export function useEveryUnitQuery() {
  return useQuery({ queryKey: unitKeys.every, queryFn: everyUnit })
}

export function useFetchUnit() {
  const queryClient = useQueryClient()
  return async (unitId: string) => (await queryClient.fetchQuery({ queryKey: unitKeys.every, queryFn: everyUnit, staleTime: 0 })).find((unit) => unit.id === unitId)
}

export function useConvertQuery(input: ConvertInput | undefined) {
  return useQuery({
    queryKey: unitKeys.convert(input),
    queryFn: input ? () => unwrap(apiClient.GET('/v1/units/convert', { params: { query: input } })) : skipToken,
  })
}

/** Every write re-reads the list, the choices and the open check. */
function useUnitMutation<Variables, Result>(mutationFn: (variables: Variables) => Promise<Result>) {
  const queryClient = useQueryClient()
  return useMutation({ mutationFn, onSettled: () => queryClient.invalidateQueries({ queryKey: unitKeys.all }) })
}

export const useCreateUnitMutation = () =>
  useUnitMutation(({ body, idempotencyKey }: { body: UnitWrite; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/units', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export const useUpdateUnitMutation = () =>
  useUnitMutation(({ unitId, body }: { unitId: string; body: Schemas['UnitUpdate'] }) =>
    unwrap(apiClient.PUT('/v1/units/{unitId}', { params: { path: { unitId } }, body })),
  )

export const useDeleteUnitMutation = () =>
  useUnitMutation((unitId: string) => unwrap(apiClient.DELETE('/v1/units/{unitId}', { params: { path: { unitId } } })))

export const useCreateConversionMutation = () =>
  useUnitMutation(({ body, idempotencyKey }: { body: ConversionWrite; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/unit-conversions', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export const useDeleteConversionMutation = () =>
  useUnitMutation((conversionId: string) => unwrap(apiClient.DELETE('/v1/unit-conversions/{conversionId}', { params: { path: { conversionId } } })))
