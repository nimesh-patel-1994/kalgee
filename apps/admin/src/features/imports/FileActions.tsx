// UI-041, UI-042: the Import button and the Export menu of a master list, each shown with its own permission.
import { Download, Upload } from 'lucide-react'
import { Link } from 'react-router'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { Button } from '@/shared/ui/button'
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from '@/shared/ui/dropdown-menu'
import { FormError } from '@/shared/ui/form'
import { useExportDownload } from './api'
import { FORMATS, type ImportEntity } from './entities'
import { exportMessage } from './messages'

export function ImportButton({ entity }: { entity: ImportEntity }) {
  if (!usePermission(entity, 'create')) return null
  return (
    <Button asChild variant="outline">
      <Link to={`/imports/new?entity=${entity}`}>
        <Upload aria-hidden="true" />
        Import
      </Link>
    </Button>
  )
}

/** `q` is the current search of the list; the export holds the records that match it. */
export function ExportButton({ entity, q }: { entity: ImportEntity; q?: string }) {
  const allowed = usePermission(entity, 'export')
  const download = useExportDownload(entity)
  if (!allowed) return null
  return (
    <div className="grid justify-items-start gap-2">
      {/* Non-modal: a modal menu hides the page from assistive technology while focus is still in it. */}
      <DropdownMenu modal={false}>
        <DropdownMenuTrigger asChild>
          <Button type="button" variant="outline" aria-busy={download.isPending}>
            <Download aria-hidden="true" />
            {download.isPending ? 'Exporting…' : 'Export'}
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end" className="min-w-40">
          {FORMATS.map(([format, label]) => (
            <DropdownMenuItem key={format} disabled={download.isPending} onSelect={() => download.mutate({ format, q })}>
              {label}
            </DropdownMenuItem>
          ))}
        </DropdownMenuContent>
      </DropdownMenu>
      {download.isError && <FormError>{exportMessage(problemOf(download.error))}</FormError>}
    </div>
  )
}
