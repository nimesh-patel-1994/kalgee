// UI-055: printable barcode or QR labels of up to 20 products, with a preview of each code. The server makes the PDF.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useFieldArray, useForm, useWatch } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import type { AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { ChoiceField } from '@/shared/choice-field'
import { openInNewTab, saveFile } from '@/shared/lib/download'
import { formatNumber } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Skeleton } from '@/shared/ui/skeleton'
import { useBarcodePreview, usePrintLabelsMutation, type Symbology } from './api'
import { MAX_LABEL_PRODUCTS, MAX_LABELS } from './label-limits'

export interface LabelProduct {
  id: string
  name: string
}

const count = z
  .string()
  .trim()
  .refine((text) => /^\d{1,3}$/.test(text) && Number(text) >= 1 && Number(text) <= 500, 'Enter a whole number from 1 to 500.')

const schema = z.object({
  items: z.array(z.object({ productId: z.string(), name: z.string(), count })).min(1).max(MAX_LABEL_PRODUCTS),
  layout: z.enum(['a4-24', 'roll-50x25']),
  symbology: z.enum(['auto', 'code128', 'ean13', 'qr']),
  price: z.enum(['mrp', 'selling', 'none']),
})
type Values = z.infer<typeof schema>

const LAYOUTS: [Values['layout'], string][] = [
  ['a4-24', 'A4 sheet, 24 labels'],
  ['roll-50x25', 'Roll, 50 × 25 mm'],
]
const SYMBOLOGIES: [Symbology, string][] = [
  ['auto', 'Automatic'],
  ['code128', 'Code 128'],
  ['ean13', 'EAN-13'],
  ['qr', 'QR code'],
]
const PRICES: [Values['price'], string][] = [
  ['mrp', 'MRP'],
  ['selling', 'Selling price'],
  ['none', 'No price'],
]

const NOT_EAN13 = 'EAN-13 needs a valid 13-digit barcode. Choose another symbology.'

function Preview({ product, symbology }: { product: LabelProduct; symbology: Symbology }) {
  const preview = useBarcodePreview(product.id, symbology)
  if (preview.error) {
    if (problemOf(preview.error).code === 'barcode-not-encodable') return <FormError>{NOT_EAN13}</FormError>
    return (
      <FormError className="flex flex-wrap items-center gap-2">
        <span>The preview could not be loaded.</span>
        <Button type="button" variant="outline" size="sm" aria-label={`Retry the preview of ${product.name}`} onClick={() => void preview.refetch()}>
          Retry
        </Button>
      </FormError>
    )
  }
  if (!preview.url) return <Skeleton role="status" aria-label={`Loading the preview of ${product.name}`} className="h-20 w-40" />
  return <img src={preview.url} alt={`Code on the label of ${product.name}`} className="h-20 max-w-full justify-self-start rounded-md border object-contain p-1" />
}

function printMessage(problem: AppProblem) {
  if (problem.code === 'barcode-not-encodable') return `One of these products cannot be printed as EAN-13. ${NOT_EAN13}`
  if (problem.status === 404) return 'A chosen product no longer exists. Close this and choose again.'
  return writeMessage(problem)
}

export function PrintLabelsDialog({
  products,
  onClose,
  onCloseAutoFocus,
}: {
  /** 1 to 20 saved products. */
  products: LabelProduct[]
  onClose: () => void
  onCloseAutoFocus: (event: Event) => void
}) {
  const print = usePrintLabelsMutation()
  const [failure, setFailure] = useState<string>()
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    mode: 'onTouched',
    defaultValues: { items: products.map((product) => ({ productId: product.id, name: product.name, count: '1' })), layout: 'a4-24', symbology: 'auto', price: 'mrp' },
  })
  const { fields } = useFieldArray({ control: form.control, name: 'items' })
  const [items, symbology] = useWatch({ control: form.control, name: ['items', 'symbology'] })
  const total = items.reduce((sum, item) => sum + (Number(item.count) || 0), 0)
  const pending = print.isPending

  const onSubmit = form.handleSubmit((values) => {
    setFailure(undefined)
    const labels = values.items.reduce((sum, item) => sum + Number(item.count), 0)
    if (labels > MAX_LABELS) return setFailure(`Print at most ${formatNumber(MAX_LABELS)} labels at a time.`)
    print.mutate(
      {
        items: values.items.map((item) => ({ productId: item.productId, count: Number(item.count) })),
        layout: values.layout,
        symbology: values.symbology,
        price: values.price,
        showName: true,
      },
      {
        onSuccess: ({ content, fileName }) => {
          saveFile(content, 'application/pdf', fileName)
          openInNewTab(content, 'application/pdf')
          toast.success(`${formatNumber(labels)} ${labels === 1 ? 'label' : 'labels'} downloaded.`)
          onClose()
        },
        onError: (error) => setFailure(printMessage(problemOf(error))),
      },
    )
  })

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Print labels</DialogTitle>
          <DialogDescription>Each label carries the saved barcode of the product, or its SKU when it has none.</DialogDescription>
        </DialogHeader>
        <form noValidate aria-label="Print labels" onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid gap-4">
          {failure && <FormError>{failure}</FormError>}
          <div className="grid items-start gap-4 sm:grid-cols-3">
            <ChoiceField form={form} name="layout" label="Layout" options={LAYOUTS} disabled={pending} />
            <ChoiceField form={form} name="symbology" label="Symbology" options={SYMBOLOGIES} disabled={pending} />
            <ChoiceField form={form} name="price" label="Price line" options={PRICES} disabled={pending} />
          </div>
          <ul className="grid gap-3" aria-label="Products to label">
            {fields.map((field, index) => (
              <li key={field.id} className="grid items-start gap-3 rounded-lg border p-3 sm:grid-cols-2">
                <FormField label={`Labels for ${field.name}`} required error={form.formState.errors.items?.[index]?.count?.message}>
                  {(control) => <Input {...control} {...form.register(`items.${index}.count`)} inputMode="numeric" autoComplete="off" disabled={pending} />}
                </FormField>
                <Preview product={{ id: field.productId, name: field.name }} symbology={symbology} />
              </li>
            ))}
          </ul>
          <p className="text-sm text-muted-foreground" aria-live="polite">
            {formatNumber(total)} {total === 1 ? 'label' : 'labels'} in all (at most {formatNumber(MAX_LABELS)}).
          </p>
          <DialogFooter>
            <Button type="button" variant="outline" disabled={pending} onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" disabled={pending}>
              {pending ? 'Preparing…' : 'Print'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
