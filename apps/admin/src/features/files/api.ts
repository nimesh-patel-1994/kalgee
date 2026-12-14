// UI-011, UI-012: photo upload and download. Files need the bearer token, so they are fetched and shown as data URLs.
import { useMutation, useQuery } from '@tanstack/react-query'
import { apiClient, unwrap } from '@/api/client'
import { newIdempotencyKey } from '@/api/idempotency'

export const fileKeys = {
  upload: ['files', 'upload'] as const,
  content: (id: string) => ['files', 'content', id] as const,
}

function toDataUrl(content: ArrayBuffer, type: string) {
  const bytes = new Uint8Array(content)
  let binary = ''
  for (let i = 0; i < bytes.length; i += 0x8000) binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000))
  return `data:${type};base64,${btoa(binary)}`
}

export function useFileQuery(fileId: string | null | undefined) {
  return useQuery({
    queryKey: fileKeys.content(fileId ?? ''),
    queryFn: async () => {
      const request = apiClient.GET('/v1/files/{fileId}', { params: { path: { fileId: fileId ?? '' } }, parseAs: 'arrayBuffer' })
      const content = await unwrap(request)
      const type = (await request).response.headers.get('Content-Type') ?? 'application/octet-stream'
      return toDataUrl(content as unknown as ArrayBuffer, type)
    },
    enabled: Boolean(fileId),
    staleTime: Infinity, // a file never changes; a new photo gets a new id
  })
}

export type FilePurpose = 'avatar' | 'company-logo' | 'product-image' | 'label-design' | 'delivery-photo' | 'purchase-bill'

export function useUploadPhotoMutation(purpose: FilePurpose = 'avatar') {
  return useMutation({
    mutationKey: fileKeys.upload,
    mutationFn: (file: File) =>
      unwrap(
        apiClient.POST('/v1/files', {
          // A new key per attempt: a retry builds a new multipart boundary, which the API treats as another body.
          params: { header: { 'Idempotency-Key': newIdempotencyKey() } },
          body: { purpose, file: file.name }, // the generated type of a binary field is `string`
          bodySerializer: () => {
            const form = new FormData()
            form.append('purpose', purpose)
            form.append('file', file)
            return form
          },
        }),
      ),
    retry: false,
  })
}
