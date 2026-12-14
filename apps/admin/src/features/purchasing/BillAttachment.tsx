// UI-069: the supplier's bill as a file: chosen and uploaded on the form, previewed or downloaded on the view (SEC-UI-010).
import { useState } from 'react'
import { toast } from 'sonner'
import type { AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { fallbackMessage, problemOf } from '@/features/auth/messages'
import { useUploadPhotoMutation } from '@/features/files/api'
import { useProductImage } from '@/features/products/api'
import { invoiceFileName } from '@/shared/lib/download'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Skeleton } from '@/shared/ui/skeleton'
import { useDownloadFileMutation, useSetBillAttachmentMutation, type PurchaseBill } from './bill-api'

const MB = 1024 * 1024

function refused(problem: AppProblem) {
  if (problem.status === 413) return 'The file is too large: images up to 2 MB, PDF up to 5 MB.'
  if (problem.status === 415) return 'Use a PNG, JPEG, WebP or PDF file.'
  return problem.fieldErrors.file?.join(' ') ?? fallbackMessage(problem)
}

export interface Attached {
  id: string
  name: string
}

export function AttachBill({
  label = "Attach the supplier's bill",
  error: saveError,
  attached,
  disabled,
  onChange,
  onBusyChange,
}: {
  label?: string
  /** Why the server refused to keep the uploaded file. */
  error?: React.ReactNode
  attached?: Attached
  disabled: boolean
  onChange: (next: Attached | undefined) => void
  onBusyChange?: (busy: boolean) => void
}) {
  const upload = useUploadPhotoMutation('purchase-bill')
  const [error, setError] = useState<string>()

  async function add(file: File) {
    setError(undefined)
    // The API refuses a larger file before it has read it all, so the browser often loses the answer (BUG-001): check here too.
    const max = file.type === 'application/pdf' ? 5 : 2
    if (file.size > max * MB) return setError(`${file.name} is larger than ${max} MB.`)
    onBusyChange?.(true)
    try {
      onChange({ id: (await upload.mutateAsync(file)).id, name: file.name })
    } catch (cause) {
      setError(refused(problemOf(cause)))
    }
    onBusyChange?.(false)
  }

  return (
    <div className="grid gap-2">
      <FormField label={label} hint={upload.isPending ? 'Uploading…' : 'PNG, JPEG or WebP up to 2 MB, or PDF up to 5 MB.'} error={error} className="max-w-md">
        {(control) => (
          <Input
            {...control}
            type="file"
            accept="image/png,image/jpeg,image/webp,application/pdf"
            disabled={disabled || upload.isPending}
            onChange={(event) => {
              const file = event.target.files?.[0]
              event.target.value = '' // choosing the same file again must upload again
              if (file) void add(file)
            }}
          />
        )}
      </FormField>
      {saveError}
      {attached && (
        <p className="flex flex-wrap items-center gap-2 text-sm">
          <span className="break-all">Attached: {attached.name}</span>
          <Button type="button" variant="outline" size="sm" disabled={disabled} onClick={() => onChange(undefined)}>
            Remove file
          </Button>
        </p>
      )}
    </div>
  )
}

export function BillFile({ bill, onReload }: { bill: PurchaseBill; onReload: () => void }) {
  const canAttach = usePermission('purchase_bills', 'create')
  const save = useSetBillAttachmentMutation(bill.id)
  const file = bill.attachment
  const isImage = file?.contentType.startsWith('image/')
  const image = useProductImage(isImage ? file?.id : undefined, 'original')
  const download = useDownloadFileMutation()

  function content() {
    if (!file) return <p className="text-muted-foreground">No file attached.</p>
    if (isImage) {
      if (image.url) return <img src={image.url} alt={`Supplier bill ${bill.supplierBillNumber}`} className="max-h-96 max-w-full justify-self-start rounded-lg border" />
      return image.isPending ? <Skeleton className="size-48" /> : <FormError>The attached image could not be loaded.</FormError>
    }
    return (
      <>
        <Button
          type="button"
          variant="outline"
          className="justify-self-start"
          disabled={download.isPending}
          onClick={() => download.mutate({ fileId: file.id, contentType: file.contentType, fileName: file.originalName ?? invoiceFileName(bill.number) })}
        >
          Download bill (PDF)
        </Button>
        {download.error && <FormError>The file could not be downloaded. {writeMessage(problemOf(download.error))}</FormError>}
      </>
    )
  }

  return (
    <section aria-label="Attachment" className="grid gap-3">
      <h2 className="text-lg font-semibold">Attachment</h2>
      {content()}
      {canAttach && (
        <AttachBill
          label={file ? 'Replace the attached file' : "Attach the supplier's bill"}
          disabled={save.isPending}
          error={
            save.error && (
              <SaveProblem
                problem={problemOf(save.error)}
                prefix="The file was not attached."
                onReload={() => {
                  save.reset()
                  onReload()
                }}
              />
            )
          }
          onChange={(next) => {
            if (next) save.mutate({ fileId: next.id, version: bill.version }, { onSuccess: () => toast.success('File attached.') })
          }}
        />
      )}
    </section>
  )
}
