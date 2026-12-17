// UI-078: the invoice as a PDF, on A4 or an 80 mm roll, or opened for the browser's print dialog.
import { ChevronDownIcon, PrinterIcon } from 'lucide-react'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { invoiceFileName, openInNewTab, saveFile } from '@/shared/lib/download'
import { Button } from '@/shared/ui/button'
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from '@/shared/ui/dropdown-menu'
import { useInvoicePdfMutation, type PdfFormat } from './documents-api'

const PDF = 'application/pdf'

export function InvoicePrintMenu({ salesInvoiceId, number }: { salesInvoiceId: string; number: string }) {
  const pdf = useInvoicePdfMutation()

  const fetchPdf = (format: PdfFormat | undefined, print = false) =>
    pdf.mutate(
      { salesInvoiceId, format },
      {
        onSuccess: (content) => {
          saveFile(content, PDF, invoiceFileName(number))
          if (print) openInNewTab(content, PDF)
        },
        onError: (error) => toast.error(`The PDF could not be made. ${writeMessage(problemOf(error))}`),
      },
    )

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button type="button" variant="outline" disabled={pdf.isPending}>
          <PrinterIcon aria-hidden />
          {pdf.isPending ? 'Preparing PDF…' : 'Print / PDF'}
          <ChevronDownIcon aria-hidden />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="start" className="w-56">
        {/* Without a format the server uses the company's invoice template. */}
        <DropdownMenuItem onSelect={() => fetchPdf(undefined, true)}>Print</DropdownMenuItem>
        <DropdownMenuItem onSelect={() => fetchPdf('a4')}>Download A4</DropdownMenuItem>
        <DropdownMenuItem onSelect={() => fetchPdf('thermal')}>Download thermal (80 mm)</DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  )
}
