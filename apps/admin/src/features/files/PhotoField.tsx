// UI-011, UI-012, UI-016: choose, upload and preview a photo or company logo. The form keeps the file id; saving the form stores it.
import { ImageIcon, UserRound } from 'lucide-react'
import { useState } from 'react'
import type { AppProblem } from '@/api/problem'
import { fallbackMessage, problemOf } from '@/features/auth/messages'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Skeleton } from '@/shared/ui/skeleton'
import { useFileQuery, useUploadPhotoMutation, type FilePurpose } from './api'

// The API refuses a larger file before it has read it all, so the browser often loses the answer (BUG-001): check here too.
const MAX_BYTES = 2 * 1024 * 1024
const TOO_LARGE = 'The file is larger than 2 MB.'

function uploadMessage(problem: AppProblem) {
  if (problem.status === 413) return TOO_LARGE
  if (problem.status === 415) return 'Use a PNG, JPEG or WebP image.'
  return problem.fieldErrors.file?.join(' ') ?? fallbackMessage(problem)
}

export function PhotoField({
  value,
  onChange,
  disabled,
  error,
  purpose = 'avatar',
}: {
  purpose?: FilePurpose
  value: string | null
  onChange: (fileId: string) => void
  disabled?: boolean
  /** A server message about the stored photo. */
  error?: string
}) {
  const upload = useUploadPhotoMutation(purpose)
  const [tooLarge, setTooLarge] = useState(false)
  const photo = useFileQuery(value)
  const logo = purpose === 'company-logo'
  const noun = logo ? 'logo' : 'photo'
  const Placeholder = logo ? ImageIcon : UserRound

  return (
    <div className="flex flex-wrap items-center gap-4">
      {value && photo.isPending ? (
        <Skeleton className="size-16" />
      ) : photo.data ? (
        <img src={photo.data} alt={logo ? 'Logo preview' : 'Profile preview'} className="size-16 rounded-lg border object-cover" />
      ) : (
        <span className="flex size-16 items-center justify-center rounded-lg border bg-muted text-muted-foreground">
          <Placeholder aria-hidden="true" className="size-8" />
          <span className="sr-only">{photo.isError ? `The ${noun} could not be loaded` : `No ${noun}`}</span>
        </span>
      )}
      {!disabled && (
        <FormField
          label={logo ? 'Logo' : 'Photo'}
          hint={upload.isPending ? 'Uploading…' : `PNG, JPEG or WebP, up to 2 MB. Save to keep a new ${noun}.`}
          error={tooLarge ? TOO_LARGE : upload.isError ? uploadMessage(problemOf(upload.error)) : error}
        >
          {(control) => (
            <Input
              {...control}
              type="file"
              accept="image/png,image/jpeg,image/webp"
              disabled={upload.isPending}
              onChange={(event) => {
                const file = event.target.files?.[0]
                event.target.value = '' // choosing the same file again must upload again
                if (!file) return
                setTooLarge(file.size > MAX_BYTES)
                if (file.size > MAX_BYTES) upload.reset()
                else upload.mutate(file, { onSuccess: (stored) => onChange(stored.id) })
              }}
            />
          )}
        </FormField>
      )}
    </div>
  )
}
