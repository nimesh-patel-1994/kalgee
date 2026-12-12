// UI-050 to UI-052: the raw material, packing item and label masters and the price history (TS-018). Their stock is posted
// through the stock operations of `features/stock/api.ts`.
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { fetchAllPages } from '@/shared/paging'

type Schemas = components['schemas']
export type RawMaterial = Schemas['RawMaterial']
export type PackingItem = Schemas['PackingItem']
export type Label = Schemas['Label']
export type PriceHistoryEntry = Schemas['PriceHistoryEntry']
export type DesignFile = Schemas['FileRef']

export interface MasterListParams {
  page: number
  pageSize: number
  q?: string
}

/** The stock mutations invalidate this key too: the lists show the quantity on hand. */
const masterKeys = {
  all: ['stock-masters'] as const,
  list: (resource: string, params: MasterListParams) => ['stock-masters', resource, params] as const,
  prices: (rawMaterialId: string, params: MasterListParams) => ['stock-masters', 'prices', rawMaterialId, params] as const,
}

const rawMaterialPage = (query: MasterListParams) => unwrap(apiClient.GET('/v1/raw-materials', { params: { query } }))
const packingItemPage = (query: MasterListParams) => unwrap(apiClient.GET('/v1/packing-items', { params: { query } }))
const labelPage = (query: MasterListParams) => unwrap(apiClient.GET('/v1/labels', { params: { query } }))

export const useRawMaterialsQuery = (params: MasterListParams) =>
  useQuery({ queryKey: masterKeys.list('raw-materials', params), queryFn: () => rawMaterialPage(params), placeholderData: keepPreviousData })
export const usePackingItemsQuery = (params: MasterListParams) =>
  useQuery({ queryKey: masterKeys.list('packing-items', params), queryFn: () => packingItemPage(params), placeholderData: keepPreviousData })
export const useLabelsQuery = (params: MasterListParams) =>
  useQuery({ queryKey: masterKeys.list('labels', params), queryFn: () => labelPage(params), placeholderData: keepPreviousData })

/** The latest record after a version conflict: the contract has no single read of a stock master, so the whole list is read. */
export const fetchRawMaterial = async (id: string) => (await fetchAllPages(rawMaterialPage)).find((row) => row.id === id)
export const fetchPackingItem = async (id: string) => (await fetchAllPages(packingItemPage)).find((row) => row.id === id)
export const fetchLabel = async (id: string) => (await fetchAllPages(labelPage)).find((row) => row.id === id)

export function usePriceHistoryQuery(rawMaterialId: string, params: MasterListParams) {
  return useQuery({
    queryKey: masterKeys.prices(rawMaterialId, params),
    queryFn: () => unwrap(apiClient.GET('/v1/raw-materials/{rawMaterialId}/price-history', { params: { path: { rawMaterialId }, query: params } })),
    placeholderData: keepPreviousData,
  })
}

/** The products a label can belong to. */
export function useProductChoicesQuery() {
  return useQuery({
    queryKey: ['products', 'choices'],
    queryFn: () => fetchAllPages((query) => unwrap(apiClient.GET('/v1/products', { params: { query: { ...query, fields: 'name', sort: 'name' } } }))),
  })
}

function useMasterMutation<Variables, Result>(mutationFn: (variables: Variables) => Promise<Result>) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn,
    onSettled: () => Promise.all([masterKeys.all, ['stock']].map((queryKey) => queryClient.invalidateQueries({ queryKey }))),
  })
}

type Create<Body> = { body: Body; idempotencyKey: string }
const withKey = (idempotencyKey: string) => ({ header: { 'Idempotency-Key': idempotencyKey } })

export const useCreateRawMaterialMutation = () =>
  useMasterMutation(({ body, idempotencyKey }: Create<Schemas['RawMaterialWrite']>) =>
    unwrap(apiClient.POST('/v1/raw-materials', { params: withKey(idempotencyKey), body })),
  )

export const useUpdateRawMaterialMutation = () =>
  useMasterMutation(({ id, body }: { id: string; body: Schemas['RawMaterialUpdate'] }) =>
    unwrap(apiClient.PUT('/v1/raw-materials/{rawMaterialId}', { params: { path: { rawMaterialId: id } }, body })),
  )

export const useCreatePackingItemMutation = () =>
  useMasterMutation(({ body, idempotencyKey }: Create<Schemas['PackingItemWrite']>) =>
    unwrap(apiClient.POST('/v1/packing-items', { params: withKey(idempotencyKey), body })),
  )

export const useUpdatePackingItemMutation = () =>
  useMasterMutation(({ id, body }: { id: string; body: Schemas['PackingItemUpdate'] }) =>
    unwrap(apiClient.PUT('/v1/packing-items/{packingItemId}', { params: { path: { packingItemId: id } }, body })),
  )

export const useCreateLabelMutation = () =>
  useMasterMutation(({ body, idempotencyKey }: Create<Schemas['LabelWrite']>) => unwrap(apiClient.POST('/v1/labels', { params: withKey(idempotencyKey), body })))

export const useUpdateLabelMutation = () =>
  useMasterMutation(({ id, body }: { id: string; body: Schemas['LabelUpdate'] }) =>
    unwrap(apiClient.PUT('/v1/labels/{labelId}', { params: { path: { labelId: id } }, body })),
  )
