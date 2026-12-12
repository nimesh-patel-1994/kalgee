// UI-052: a label's design reference: an image or a PDF, fetched with the bearer token (SEC-UI-009), never parsed or embedded.
import { useState } from 'react'
import { toast } from 'sonner'
import { apiClient, unwrap } from '@/api/client'
import type { AppProblem } from '@/api/problem'
import { fallbackMessage, problemOf } from '@/features/auth/messages'
import { useUploadPhotoMutation } from '@/features/files/api'
import { useProductImage } from '@/features/products/api'
import { saveFile } from '@/shared/lib/download'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Skeleton } from '@/shared/ui/skeleton'
import type { DesignFile } from './api'

const PDF = 'application/pdf'
const MB = 1024 * 1024

const extension = (contentType: string) => (contentType === PDF ? 'pdf' : (contentType.split('/')[1] ?? 'bin'))

export function DesignDownload({ file, of }: { file: DesignFile; of: string }) {
  const [busy, setBusy] = useState(false)
  async function download() {
    setBusy(true)
    try {
      const content = await unwrap(apiClient.GET('/v1/files/{fileId}', { params: { path: { fileId: file.id } }, parseAs: 'arrayBuffer' }))
      saveFile(content as unknown as ArrayBuffer, file.contentType, file.originalName ?? `label-design.${extension(file.contentType)}`)
    } catch (error) {
      toast.error(`The design could not be downloaded. ${fallbackMessage(problemOf(error))}`)
    } finally {
      setBusy(false)
    }
  }
  return (
    <Button type="button" variant="outline" size="sm" disabled={busy} aria-label={`Download the design of ${of}`} onClick={() => void download()}>
      {file.contentType === PDF ? 'Download PDF' : 'Download image'}
    </Button>
  )
}

function Preview({ file }: { file: DesignFile }) {
  const isImage = file.contentType !== PDF
  const image = useProductImage(isImage ? file.id : undefined)
  if (!isImage) return <DesignDownload file={file} of="this label" />
  if (image.url) return <img src={image.url} alt="Design preview" className="size-28 rounded-lg border object-contain" />
  if (image.isPending) return <Skeleton className="size-28" />
  return <p className="text-sm text-muted-foreground">The design preview could not be loaded.</p>
}

function refused(problem: AppProblem) {
  if (problem.status === 413) return 'The file is too large: images up to 2 MB, PDF up to 5 MB.'
  if (problem.status === 415) return 'Use a PNG, JPEG or WebP image, or a PDF.'
  return problem.fieldErrors.file?.join(' ') ?? fallbackMessage(problem)
}

export function DesignField({ value, onChange, disabled }: { value: DesignFile | null; onChange: (file: DesignFile) => void; disabled?: boolean }) {
  const upload = useUploadPhotoMutation('label-design')
  const [tooLarge, setTooLarge] = useState<string>()

  function choose(file: File) {
    upload.reset()
    // The API refuses a larger file before it has read it all, so the browser often loses the answer (BUG-001): check here too.
    const limit = file.type === PDF ? 5 : 2
    const issue = file.size > limit * MB ? `The file is larger than ${limit} MB.` : undefined
    setTooLarge(issue)
    if (!issue) upload.mutate(file, { onSuccess: onChange })
  }

  return (
    <div className="flex flex-wrap items-center gap-4">
      {value && <Preview file={value} />}
      <FormField
        label="Design file"
        hint={upload.isPending ? 'Uploading…' : 'PNG, JPEG or WebP up to 2 MB, or PDF up to 5 MB. Save to keep it.'}
        error={tooLarge ?? (upload.isError ? refused(problemOf(upload.error)) : undefined)}
      >
        {(control) => (
          <Input
            {...control}
            type="file"
            accept="image/png,image/jpeg,image/webp,application/pdf"
            disabled={disabled || upload.isPending}
            onChange={(event) => {
              const file = event.target.files?.[0]
              event.target.value = '' // choosing the same file again must upload again
              if (file) choose(file)
            }}
          />
        )}
      </FormField>
    </div>
  )
}
