// UI-045: up to 8 product images, the first is the main one. Files are uploaded when chosen; the product stores their order when saved.
import { ArrowLeft, ArrowRight, ImageIcon, Trash2 } from 'lucide-react'
import { useId, useState } from 'react'
import type { AppProblem } from '@/api/problem'
import { fallbackMessage, problemOf } from '@/features/auth/messages'
import { useUploadPhotoMutation } from '@/features/files/api'
import { formatBytes } from '@/shared/lib/format'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Skeleton } from '@/shared/ui/skeleton'
import { useProductImage } from './api'

function Tile({ fileId, position, count, disabled, onMove, onRemove }: { fileId: string; position: number; count: number; disabled: boolean; onMove: (by: -1 | 1) => void; onRemove: () => void }) {
  const image = useProductImage(fileId, 'thumb')
  const number = position + 1
  return (
    <li className="grid w-28 gap-1.5">
      {image.url ? (
        <img src={image.url} alt={`View ${number} of the product`} className="size-28 rounded-lg border object-cover" />
      ) : image.isPending ? (
        <Skeleton className="size-28" />
      ) : (
        <span className="flex size-28 items-center justify-center rounded-lg border bg-muted text-muted-foreground">
          <ImageIcon aria-hidden="true" className="size-8" />
          <span className="sr-only">{`Image ${number} could not be loaded`}</span>
        </span>
      )}
      {position === 0 && <Badge variant="secondary">Main image</Badge>}
      {!disabled && (
        <div className="flex gap-1">
          <Button type="button" variant="outline" size="icon-sm" aria-label={`Move image ${number} earlier`} disabled={position === 0} onClick={() => onMove(-1)}>
            <ArrowLeft aria-hidden="true" />
          </Button>
          <Button type="button" variant="outline" size="icon-sm" aria-label={`Move image ${number} later`} disabled={position === count - 1} onClick={() => onMove(1)}>
            <ArrowRight aria-hidden="true" />
          </Button>
          <Button type="button" variant="outline" size="icon-sm" aria-label={`Remove image ${number}`} onClick={onRemove}>
            <Trash2 aria-hidden="true" />
          </Button>
        </div>
      )}
    </li>
  )
}

export function ProductImages({
  value,
  onChange,
  max,
  maxBytes,
  disabled,
}: {
  /** File ids in order; the first is the main image. */
  value: string[]
  onChange: (next: string[]) => void
  max: number
  maxBytes: number
  disabled?: boolean
}) {
  const headingId = useId()
  const upload = useUploadPhotoMutation('product-image')
  const [error, setError] = useState<string>()
  const limit = `Up to ${formatBytes(maxBytes)} per image.`
  const full = value.length >= max

  function refused(problem: AppProblem) {
    if (problem.status === 413) return `The image is larger than the limit. ${limit}`
    if (problem.status === 415) return 'Use a PNG, JPEG or WebP image.'
    if (problem.code === 'image-too-large') return 'The image has too many pixels. Use a smaller image.'
    if (problem.code === 'image-unreadable') return 'The image could not be read. Choose another file.'
    return problem.fieldErrors.file?.join(' ') ?? fallbackMessage(problem)
  }

  async function add(files: File[]) {
    setError(undefined)
    let next = value
    for (const file of files) {
      if (next.length >= max) return setError(`A product has up to ${max} images.`)
      // The API refuses a larger file before it has read it all, so the browser often loses the answer (BUG-001): check here too.
      if (file.size > maxBytes) return setError(`${file.name} is too large. ${limit}`)
      try {
        // shortcut(UI-045): unlinked product-image uploads are cleaned up by a sweep in WB-1.4.4
        const stored = await upload.mutateAsync(file)
        next = [...next, stored.id]
        onChange(next)
      } catch (cause) {
        return setError(refused(problemOf(cause)))
      }
    }
  }

  const move = (index: number, by: -1 | 1) => {
    const next = [...value]
    ;[next[index], next[index + by]] = [next[index + by] as string, next[index] as string]
    onChange(next)
  }

  return (
    <section aria-labelledby={headingId} className="grid gap-3">
      <h2 id={headingId} className="text-lg font-semibold">
        Images
      </h2>
      {value.length === 0 ? (
        <p className="text-sm text-muted-foreground">No images yet. The first image you add is the main image.</p>
      ) : (
        <ul className="flex flex-wrap gap-3" aria-label="Product images">
          {value.map((fileId, index) => (
            <Tile
              key={fileId}
              fileId={fileId}
              position={index}
              count={value.length}
              disabled={Boolean(disabled)}
              onMove={(by) => move(index, by)}
              onRemove={() => onChange(value.filter((id) => id !== fileId))}
            />
          ))}
        </ul>
      )}
      {!disabled && (
        <FormField
          label="Add images"
          hint={upload.isPending ? 'Uploading…' : full ? `The limit of ${max} images is reached. Remove one to add another.` : `PNG, JPEG or WebP, ${formatBytes(maxBytes)} at most each. ${value.length} of ${max} added.`}
          error={error}
          className="max-w-md"
        >
          {(control) => (
            <Input
              {...control}
              type="file"
              multiple
              accept="image/png,image/jpeg,image/webp"
              disabled={full || upload.isPending}
              onChange={(event) => {
                const files = Array.from(event.target.files ?? [])
                event.target.value = '' // choosing the same file again must upload again
                if (files.length > 0) void add(files)
              }}
            />
          )}
        </FormField>
      )}
    </section>
  )
}
