// UI-036 to UI-039: the company's catalogue masters: units and their conversions, categories, brands and suppliers.
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { fetchAllPages, MAX_PAGE_SIZE } from '@/shared/paging'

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

/** Every write, whatever its outcome, re-reads everything of its master: the lists, the choices and an open check. */
function useMasterMutation<Variables, Result>(queryKey: readonly string[], mutationFn: (variables: Variables) => Promise<Result>) {
  const queryClient = useQueryClient()
  return useMutation({ mutationFn, onSettled: () => queryClient.invalidateQueries({ queryKey }) })
}

function useUnitMutation<Variables, Result>(mutationFn: (variables: Variables) => Promise<Result>) {
  return useMasterMutation(unitKeys.all, mutationFn)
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

export type Category = Schemas['Category']
export type CategoryWrite = Schemas['CategoryWrite']
export type CategoryScope = 'all' | 'own' | 'global'

const categoryKeys = {
  all: ['company-categories'] as const,
  scope: (scope: CategoryScope) => ['company-categories', scope] as const,
}

/** Both levels, every page: the screen draws the tree. */
const everyCategory = (scope: CategoryScope) => () =>
  fetchAllPages((query) => unwrap(apiClient.GET('/v1/categories', { params: { query: { ...query, scope } } })))

export function useCategoriesQuery(scope: CategoryScope) {
  return useQuery({ queryKey: categoryKeys.scope(scope), queryFn: everyCategory(scope), placeholderData: keepPreviousData })
}

export function useFetchCategory() {
  const queryClient = useQueryClient()
  return async (categoryId: string) =>
    (await queryClient.fetchQuery({ queryKey: categoryKeys.scope('all'), queryFn: everyCategory('all'), staleTime: 0 })).find((item) => item.id === categoryId)
}

/** The profiles a company user may read (`listComplianceProfiles` is the Super Admin's). */
export function useReferenceProfilesQuery() {
  return useQuery({
    queryKey: ['reference-compliance-profiles'],
    queryFn: () => unwrap(apiClient.GET('/v1/reference/compliance-profiles', { params: { query: { page: 1, pageSize: MAX_PAGE_SIZE } } })),
    staleTime: Infinity,
  })
}

export const useCreateCategoryMutation = () =>
  useMasterMutation(categoryKeys.all, ({ body, idempotencyKey }: { body: CategoryWrite; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/categories', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export const useUpdateCategoryMutation = () =>
  useMasterMutation(categoryKeys.all, ({ categoryId, body }: { categoryId: string; body: Schemas['CategoryUpdate'] }) =>
    unwrap(apiClient.PUT('/v1/categories/{categoryId}', { params: { path: { categoryId } }, body })),
  )

export const useDeleteCategoryMutation = () =>
  useMasterMutation(categoryKeys.all, (categoryId: string) => unwrap(apiClient.DELETE('/v1/categories/{categoryId}', { params: { path: { categoryId } } })))

export type Brand = Schemas['Brand']
export type BrandWrite = Schemas['BrandWrite']
export interface BrandListParams {
  page: number
  pageSize: number
  q?: string
}

const brandKeys = {
  all: ['brands'] as const,
  list: (params: BrandListParams) => ['brands', 'list', params] as const,
  every: ['brands', 'every'] as const,
}

const brandPage = (query: BrandListParams) => unwrap(apiClient.GET('/v1/brands', { params: { query } }))

export function useBrandsQuery(params: BrandListParams) {
  return useQuery({ queryKey: brandKeys.list(params), queryFn: () => brandPage(params), placeholderData: keepPreviousData })
}

/** The latest record after a version conflict: the contract has no single-brand read, so the whole list is read. */
export function useFetchBrand() {
  const queryClient = useQueryClient()
  return async (brandId: string) =>
    (await queryClient.fetchQuery({ queryKey: brandKeys.every, queryFn: () => fetchAllPages(brandPage), staleTime: 0 })).find((brand) => brand.id === brandId)
}

export const useCreateBrandMutation = () =>
  useMasterMutation(brandKeys.all, ({ body, idempotencyKey }: { body: BrandWrite; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/brands', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export const useUpdateBrandMutation = () =>
  useMasterMutation(brandKeys.all, ({ brandId, body }: { brandId: string; body: Schemas['BrandUpdate'] }) =>
    unwrap(apiClient.PUT('/v1/brands/{brandId}', { params: { path: { brandId } }, body })),
  )

export const useDeleteBrandMutation = () =>
  useMasterMutation(brandKeys.all, (brandId: string) => unwrap(apiClient.DELETE('/v1/brands/{brandId}', { params: { path: { brandId } } })))

export type Supplier = Schemas['Supplier']
export type SupplierWrite = Schemas['SupplierWrite']
export interface SupplierListParams {
  page: number
  pageSize: number
  q?: string
  active?: boolean
}

const supplierKeys = {
  all: ['suppliers'] as const,
  list: (params: SupplierListParams) => ['suppliers', 'list', params] as const,
  one: (supplierId: string) => ['suppliers', 'one', supplierId] as const,
}

export function useSuppliersQuery(params: SupplierListParams, enabled = true) {
  return useQuery({
    enabled,
    queryKey: supplierKeys.list(params),
    queryFn: () => unwrap(apiClient.GET('/v1/suppliers', { params: { query: params } })),
    placeholderData: keepPreviousData,
  })
}

export function useSupplierQuery(supplierId: string | undefined) {
  return useQuery({
    queryKey: supplierKeys.one(supplierId ?? ''),
    queryFn: supplierId ? () => unwrap(apiClient.GET('/v1/suppliers/{supplierId}', { params: { path: { supplierId } } })) : skipToken,
    // The form starts from what it reads, so it never starts from an old copy.
    gcTime: 0,
  })
}

export const useCreateSupplierMutation = () =>
  useMasterMutation(supplierKeys.all, ({ body, idempotencyKey }: { body: SupplierWrite; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/suppliers', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export const useUpdateSupplierMutation = () =>
  useMasterMutation(supplierKeys.all, ({ supplierId, body }: { supplierId: string; body: Schemas['SupplierUpdate'] }) =>
    unwrap(apiClient.PUT('/v1/suppliers/{supplierId}', { params: { path: { supplierId } }, body })),
  )
