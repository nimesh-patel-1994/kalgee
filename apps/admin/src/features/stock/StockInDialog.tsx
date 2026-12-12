// UI-050 to UI-052: stock-in of a raw material, packing item or label, as 1 to 50 new lots with the master's price filled in.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm, type Path } from 'react-hook-form'
import { toast } from 'sonner'
import type { AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { formatQuantity } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError } from '@/shared/ui/form'
import { useStockItemQuery, useStockReceiptMutation, useSupplierChoices, type StockItemDetail } from './api'
import { LineList } from './LineFields'
import { emptyLine, openingSchema, toHoldingInput, type OpeningValues } from './values'

/** `lines[0].quantity` of a server field error as the form path `lines.0.quantity`. */
const formPath = (path: string) => path.replace(/\[(\d+)\]/g, '.$1') as Path<OpeningValues>

function StockInForm({ item, price, onClose }: { item: StockItemDetail; price: number | null | undefined; onClose: () => void }) {
  const unit = { code: item.unitCode ?? '', decimals: item.unitDecimals ?? 0 }
  const receipt = useStockReceiptMutation()
  const submit = useCreateSubmit(receipt.mutate)
  const suppliers = useSupplierChoices('lot')
  const [failure, setFailure] = useState<AppProblem>()
  const newLine = () => ({ ...emptyLine(), unitCost: price == null ? '' : String(price) })
  const form = useForm<OpeningValues>({ resolver: zodResolver(openingSchema('lot', unit)), mode: 'onTouched', defaultValues: { lines: [newLine()] } })
  const pending = receipt.isPending

  const onSubmit = form.handleSubmit((values) => {
    setFailure(undefined)
    submit(
      { stockItemId: item.id, lines: values.lines.map((line) => toHoldingInput(line, 'lot')) },
      (result) => {
        toast.success(`Stock added. On hand: ${formatQuantity(result.onHandQty)} ${unit.code}.`)
        onClose()
      },
      (problem) => {
        const fields = Object.entries(problem.fieldErrors)
        for (const [path, messages] of fields) form.setError(formPath(path), { type: 'server', message: messages.join(' ') })
        if (fields.length === 0) setFailure(problem)
      },
    )
  })

  return (
    <form noValidate aria-label="Stock in" onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid gap-4">
      {failure && <FormError>{failure.code === 'stock-busy' ? 'The stock of this item is busy. Try again.' : writeMessage(failure)}</FormError>}
      <LineList form={form} newLine={newLine} kind="lot" unitCode={unit.code} disabled={pending} suppliers={suppliers} />
      <DialogFooter>
        <Button type="button" variant="outline" disabled={pending} onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={pending}>
          {pending ? 'Saving…' : 'Save stock in'}
        </Button>
      </DialogFooter>
    </form>
  )
}

export function StockInDialog({
  stockItemId,
  name,
  price,
  onClose,
  onCloseAutoFocus,
}: {
  stockItemId: string
  name: string
  /** Pre-fills the unit cost of each lot. */
  price: number | null | undefined
  onClose: () => void
  onCloseAutoFocus: (event: Event) => void
}) {
  // The item gives the unit and its decimals.
  const item = useStockItemQuery(stockItemId)

  function content() {
    if (item.data) return <StockInForm item={item.data} price={price} onClose={onClose} />
    if (item.isPending) return <LoadingRows label="Loading item" />
    return <ErrorWithRetry message={`The item could not be loaded. ${writeMessage(problemOf(item.error))}`} onRetry={() => void item.refetch()} />
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-3xl" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Stock in</DialogTitle>
          <DialogDescription>{name}: each line becomes a new lot.</DialogDescription>
        </DialogHeader>
        {content()}
      </DialogContent>
    </Dialog>
  )
}
