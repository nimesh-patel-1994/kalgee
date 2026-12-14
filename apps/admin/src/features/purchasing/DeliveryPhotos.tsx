// UI-068: delivery photos: thumbnails fetched with the bearer token, and a picker that uploads what is chosen.
import { ImageIcon } from 'lucide-react'
import { useState } from 'react'
import type { AppProblem } from '@/api/problem'
import { fallbackMessage, problemOf } from '@/features/auth/messages'
import { useUploadPhotoMutation } from '@/features/files/api'
import { useProductImage } from '@/features/products/api'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Skeleton } from '@/shared/ui/skeleton'

const MAX_PHOTOS = 10
const MAX_BYTES = 2 * 1024 * 1024

function Photo({ fileId, number, onRemove }: { fileId: string; number: number; onRemove?: () => void }) {
  const image = useProductImage(fileId, 'thumb')
  return (
    <li className="grid w-28 gap-1.5">
      {image.url ? (
        <img src={image.url} alt={`Goods at delivery ${number}`} className="size-28 rounded-lg border object-cover" />
      ) : image.isPending ? (
        <Skeleton className="size-28" />
      ) : (
        <span className="flex size-28 items-center justify-center rounded-lg border bg-muted text-muted-foreground">
          <ImageIcon aria-hidden="true" className="size-8" />
          <span className="sr-only">{`Photo ${number} could not be loaded`}</span>
        </span>
      )}
      {onRemove && (
        <Button type="button" variant="outline" size="sm" aria-label={`Remove photo ${number}`} onClick={onRemove}>
          Remove
        </Button>
      )}
    </li>
  )
}

export function PhotoList({ fileIds, onRemove }: { fileIds: string[]; onRemove?: (fileId: string) => void }) {
  return (
    <ul className="flex flex-wrap gap-3" aria-label="Delivery photos">
      {fileIds.map((fileId, index) => (
        <Photo key={fileId} fileId={fileId} number={index + 1} onRemove={onRemove && (() => onRemove(fileId))} />
      ))}
    </ul>
  )
}

function refused(problem: AppProblem) {
  if (problem.status === 413) return 'The image is larger than 2 MB.'
  if (problem.status === 415) return 'Use a PNG, JPEG or WebP image.'
  return problem.fieldErrors.file?.join(' ') ?? fallbackMessage(problem)
}

export function AddPhotos({
  count,
  disabled,
  error: saveError,
  onUploaded,
  onBusyChange,
}: {
  /** Photos there already. */
  count: number
  disabled?: boolean
  /** Why the server refused to keep the uploaded photos. */
  error?: string
  onUploaded: (fileIds: string[]) => void
  /** True from the first to the last upload of a choice. */
  onBusyChange?: (busy: boolean) => void
}) {
  const upload = useUploadPhotoMutation('delivery-photo')
  const [error, setError] = useState<string>()
  const full = count >= MAX_PHOTOS

  async function add(files: File[]) {
    setError(undefined)
    if (count + files.length > MAX_PHOTOS) return setError(`A goods receipt has at most ${MAX_PHOTOS} photos.`)
    // The API refuses a larger file before it has read it all, so the browser often loses the answer (BUG-001): check here too.
    const large = files.find((file) => file.size > MAX_BYTES)
    if (large) return setError(`${large.name} is larger than 2 MB.`)
    const stored: string[] = []
    onBusyChange?.(true)
    try {
      for (const file of files) stored.push((await upload.mutateAsync(file)).id)
    } catch (cause) {
      setError(refused(problemOf(cause)))
    }
    if (stored.length) onUploaded(stored)
    onBusyChange?.(false)
  }

  return (
    <FormField
      label="Add photos"
      hint={upload.isPending ? 'Uploading…' : `PNG, JPEG or WebP, 2 MB at most each. ${count} of ${MAX_PHOTOS} added.`}
      error={error ?? saveError}
      className="max-w-md"
    >
      {(control) => (
        <Input
          {...control}
          type="file"
          multiple
          accept="image/png,image/jpeg,image/webp"
          disabled={disabled || full || upload.isPending}
          onChange={(event) => {
            const files = Array.from(event.target.files ?? [])
            event.target.value = '' // choosing the same file again must upload again
            if (files.length > 0) void add(files)
          }}
        />
      )}
    </FormField>
  )
}
