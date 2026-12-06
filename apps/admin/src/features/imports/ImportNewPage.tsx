// UI-041: the first two steps of an import: take the template, upload the filled file. The server reads the file.
import { useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useTemplateDownload, useUploadImportMutation } from './api'
import { ENTITIES, FORMATS, isImportEntity, type ImportEntity } from './entities'
import { MAX_FILE_BYTES, TOO_LARGE, uploadMessage, WRONG_TYPE } from './messages'

const fileProblem = (file: File) => {
  if (!/\.(xlsx|csv)$/i.test(file.name)) return WRONG_TYPE
  return file.size > MAX_FILE_BYTES ? TOO_LARGE : undefined
}

function Wizard({ entity }: { entity: ImportEntity }) {
  const { title, path } = ENTITIES[entity]
  const navigate = useNavigate()
  const template = useTemplateDownload(entity)
  const upload = useUploadImportMutation(entity)
  const [file, setFile] = useState<File>()
  const [error, setError] = useState<string>()

  const send = () => {
    if (!file) return setError('Choose a file.')
    if (fileProblem(file)) return
    upload.mutate(file, { onSuccess: (job) => void navigate(`/imports/${job.id}`) })
  }

  return (
    <>
      <PageHeader title={`Import ${title.toLowerCase()}`} crumbs={[{ label: 'Home', to: '/' }, { label: title, to: path }, { label: 'Import' }]} />
      <div className="max-w-xl space-y-8">
        <section aria-labelledby="import-template" className="space-y-3">
          <h2 id="import-template" className="text-lg font-semibold">
            1. Template
          </h2>
          <p className="text-sm text-muted-foreground">Download the empty template, fill one row per record and keep the column headings.</p>
          <div className="flex flex-wrap gap-2">
            {FORMATS.map(([format, label]) => (
              <Button key={format} type="button" variant="outline" disabled={template.isPending} onClick={() => template.mutate(format)}>
                Download {label} template
              </Button>
            ))}
          </div>
          {template.isError && <FormError>The template could not be downloaded. {uploadMessage(problemOf(template.error))}</FormError>}
        </section>
        <section aria-labelledby="import-upload" className="space-y-3">
          <h2 id="import-upload" className="text-lg font-semibold">
            2. Upload
          </h2>
          <form
            noValidate
            aria-label="Upload file"
            aria-busy={upload.isPending}
            className="grid gap-4"
            onSubmit={(event) => {
              event.preventDefault()
              send()
            }}
          >
            {upload.isError && <FormError>{uploadMessage(problemOf(upload.error))}</FormError>}
            <FormField label="File" required hint="One .xlsx or .csv file, up to 5 MB and 5,000 rows." error={error}>
              {(control) => (
                <Input
                  {...control}
                  type="file"
                  accept=".xlsx,.csv"
                  disabled={upload.isPending}
                  onChange={(event) => {
                    const chosen = event.target.files?.[0]
                    setFile(chosen)
                    setError(chosen && fileProblem(chosen))
                    upload.reset()
                  }}
                />
              )}
            </FormField>
            <Button type="submit" size="lg" disabled={upload.isPending} className="justify-self-start">
              {upload.isPending ? 'Uploading…' : 'Upload and check'}
            </Button>
          </form>
        </section>
      </div>
    </>
  )
}

/** The route guard has checked `entity` and the permission (`ImportRoute`). */
export default function ImportNewPage() {
  const entity = useSearchParams()[0].get('entity')
  return isImportEntity(entity) ? <Wizard key={entity} entity={entity} /> : null
}
