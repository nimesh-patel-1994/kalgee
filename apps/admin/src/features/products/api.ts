// UI-044, UI-045, UI-064: the finished-goods products, their defaults and their images (TS-016).
import { keepPreviousData, skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { apiClient, unwrap } from '@/api/client'
import type { components } from '@/api/schema'
import { serverFileName } from '@/shared/lib/download'
import { fetchAllPages } from '@/shared/paging'

type Schemas = components['schemas']
export type Product = Schemas['Product']
export type ProductSummary = Schemas['ProductSummary']
export type ProductWrite = Schemas['ProductWrite']
export type ProductDefaults = Schemas['ProductDefaults']
export type ImageSize = 'original' | 'thumb' | 'medium'
export type Symbology = Schemas['Symbology']
export type BarcodeLabelRequest = Schemas['BarcodeLabelRequest']

export type ProductSort = 'name' | '-name' | 'sku' | '-updatedAt'
export interface ProductListParams {
  page: number
  pageSize: number
  q?: string
  categoryId?: string
  active?: boolean
  sort?: ProductSort
}

const productKeys = {
  all: ['products'] as const,
  list: (params: ProductListParams) => ['products', 'list', params] as const,
  one: (productId: string) => ['products', 'one', productId] as const,
  defaults: ['products', 'defaults'] as const,
}

/** The columns of the list: the server returns only these (and `id`). */
const LIST_FIELDS = 'name,sku,categoryName,unitCode,mrp,sellingPrice,onHandQty,active,visibleOnWebsite,mainImageFileId,updatedAt'
/** The picker of the tax settings page: names and the rates a product follows. */
const PICKER_FIELDS = 'name,sku,rates,taxOnDefault'

export function useProductsQuery(params: ProductListParams, fields = LIST_FIELDS, enabled = true) {
  return useQuery({
    enabled,
    queryKey: [...productKeys.list(params), fields],
    queryFn: () => unwrap(apiClient.GET('/v1/products', { params: { query: { ...params, fields } } })),
    placeholderData: keepPreviousData,
  })
}

export const usePickerProductsQuery = (params: ProductListParams, enabled: boolean) => useProductsQuery(params, PICKER_FIELDS, enabled)

export function useProductDefaultsQuery() {
  return useQuery({ queryKey: productKeys.defaults, queryFn: () => unwrap(apiClient.GET('/v1/products/defaults')) })
}

export function useProductQuery(productId: string | undefined) {
  return useQuery({
    queryKey: productKeys.one(productId ?? ''),
    queryFn: productId ? () => unwrap(apiClient.GET('/v1/products/{productId}', { params: { path: { productId } } })) : skipToken,
    // The form starts from what it reads, so it never starts from an old copy.
    gcTime: 0,
  })
}

/** Every brand, for the choice of the form. */
export function useEveryBrandQuery() {
  return useQuery({
    queryKey: ['brands', 'every'],
    queryFn: () => fetchAllPages((query) => unwrap(apiClient.GET('/v1/brands', { params: { query } }))),
  })
}

function useProductMutation<Variables, Result>(mutationFn: (variables: Variables) => Promise<Result>) {
  const queryClient = useQueryClient()
  // Every write, whatever its outcome, re-reads the lists and the open product.
  return useMutation({ mutationFn, onSettled: () => queryClient.invalidateQueries({ queryKey: productKeys.all }) })
}

export const useCreateProductMutation = () =>
  useProductMutation(({ body, idempotencyKey }: { body: ProductWrite; idempotencyKey: string }) =>
    unwrap(apiClient.POST('/v1/products', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body })),
  )

export const useUpdateProductMutation = () =>
  useProductMutation(({ productId, body }: { productId: string; body: Schemas['ProductUpdate'] }) =>
    unwrap(apiClient.PUT('/v1/products/{productId}', { params: { path: { productId } }, body })),
  )

export const useDeleteProductMutation = () =>
  useProductMutation((productId: string) => unwrap(apiClient.DELETE('/v1/products/{productId}', { params: { path: { productId } } })))

export const useSetProductImagesMutation = () =>
  useProductMutation(({ productId, fileIds, version }: { productId: string; fileIds: string[]; version: number }) =>
    unwrap(apiClient.PUT('/v1/products/{productId}/images', { params: { path: { productId } }, body: { fileIds, version } })),
  )

/** Puts the chosen products back on the company default (Company Admin, UI-064). One key per submission. */
export function useApplyDefaultMutation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ productIds, idempotencyKey }: { productIds: string[]; idempotencyKey: string }) =>
      unwrap(apiClient.POST('/v1/company/tax-defaults/apply-to-products', { params: { header: { 'Idempotency-Key': idempotencyKey } }, body: { productIds } })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: productKeys.all }),
  })
}

/**
 * A product image through the bearer token (SEC-UI-009): fetched as a blob and shown from an object URL that is revoked when the
 * image is no longer shown. The token never appears in an `img` address.
 */
export function useProductImage(fileId: string | null | undefined, size: ImageSize = 'thumb') {
  const query = useQuery({
    queryKey: ['files', 'blob', fileId ?? '', size],
    queryFn: fileId
      ? () => unwrap(apiClient.GET('/v1/files/{fileId}', { params: { path: { fileId }, query: { size } }, parseAs: 'blob' }))
      : skipToken,
    staleTime: Infinity, // a file never changes; a new image gets a new id
  })
  const url = useObjectUrl(query.data)
  return { url, isPending: Boolean(fileId) && query.isPending, isError: query.isError }
}

/** An address for fetched bytes, released when they are no longer shown. */
function useObjectUrl(blob: Blob | undefined) {
  const [url, setUrl] = useState<string>()
  useEffect(() => {
    if (!blob) return
    const objectUrl = URL.createObjectURL(blob)
    // eslint-disable-next-line react-hooks/set-state-in-effect -- the object URL is a resource that is made and released with this effect
    setUrl(objectUrl)
    return () => {
      URL.revokeObjectURL(objectUrl)
      setUrl(undefined)
    }
  }, [blob])
  return url
}

/** The barcode (or QR code) image a label of this product carries (UI-055). */
export function useBarcodePreview(productId: string, symbology: Symbology) {
  const query = useQuery({
    queryKey: [...productKeys.one(productId), 'barcode', symbology],
    queryFn: () => unwrap(apiClient.GET('/v1/products/{productId}/barcode', { params: { path: { productId }, query: { symbology } }, parseAs: 'blob' })),
  })
  const url = useObjectUrl(query.data)
  return { url, error: query.error, refetch: query.refetch }
}

/** The labels as one PDF, with the file name the server chose. Nothing is stored, so it may be sent again. */
export function usePrintLabelsMutation() {
  return useMutation({
    mutationFn: async (body: BarcodeLabelRequest) => {
      const request = apiClient.POST('/v1/barcode-labels/pdf', { body, parseAs: 'arrayBuffer' })
      const content = (await unwrap(request)) as unknown as ArrayBuffer
      return { content, fileName: serverFileName((await request).response, 'labels.pdf') }
    },
  })
}
