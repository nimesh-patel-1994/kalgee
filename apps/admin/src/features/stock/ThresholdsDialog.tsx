// UI-053: the minimum stock (the low-stock alert) and the reorder quantity of one item.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { problemOf } from '@/features/auth/messages'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useThresholdsMutation, type StockItemDetail } from './api'
import { thresholdsSchema, type ThresholdValues } from './values'

const toValues = (item: StockItemDetail): ThresholdValues => ({ minStockQty: String(item.minStockQty ?? 0), reorderQty: String(item.reorderQty ?? 0) })

export function ThresholdsDialog({
  item,
  onClose,
  onCloseAutoFocus,
  onReload,
}: {
  item: StockItemDetail
  onClose: () => void
  onCloseAutoFocus: (event: Event) => void
  /** Reads the item again after a version conflict. */
  onReload: () => Promise<StockItemDetail | undefined>
}) {
  const unit = { code: item.unitCode ?? '', decimals: item.unitDecimals ?? 0 }
  const save = useThresholdsMutation(item.id)
  const [failure, setFailure] = useState<AppProblem>()
  // The version the values were read with; it moves on only after "Reload".
  const [version, setVersion] = useState(item.version ?? 0)
  const form = useForm<ThresholdValues>({ resolver: zodResolver(thresholdsSchema(unit)), mode: 'onTouched', defaultValues: toValues(item) })
  const { errors } = form.formState
  const pending = save.isPending

  const onSubmit = form.handleSubmit((values) => {
    setFailure(undefined)
    save.mutate(
      { minStockQty: Number(values.minStockQty), reorderQty: Number(values.reorderQty), version },
      {
        onSuccess: () => {
          toast.success('Minimum stock saved.')
          onClose()
        },
        onError: (error) => {
          const problem = problemOf(error)
          applyFieldErrors(form, problem)
          if (Object.keys(problem.fieldErrors).length === 0) setFailure(problem)
        },
      },
    )
  })

  const reload = async () => {
    const latest = await onReload()
    if (!latest) return
    setVersion(latest.version ?? 0)
    form.reset(toValues(latest))
    setFailure(undefined)
  }

  return (
    <Dialog open onOpenChange={(open) => !open && !pending && onClose()}>
      <DialogContent onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Minimum stock</DialogTitle>
          <DialogDescription>{item.name}: a low-stock alert is raised when the stock falls below the minimum. 0 switches it off.</DialogDescription>
        </DialogHeader>
        <form noValidate aria-label="Minimum stock" onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid gap-4">
          {failure && <SaveProblem problem={failure} onReload={() => void reload()} />}
          <FormField label={`Minimum (${unit.code})`} required error={errors.minStockQty?.message}>
            {(control) => <Input {...control} {...form.register('minStockQty')} inputMode="decimal" maxLength={13} autoComplete="off" disabled={pending} />}
          </FormField>
          <FormField label={`Reorder quantity (${unit.code})`} required error={errors.reorderQty?.message}>
            {(control) => <Input {...control} {...form.register('reorderQty')} inputMode="decimal" maxLength={13} autoComplete="off" disabled={pending} />}
          </FormField>
          <DialogFooter>
            <Button type="button" variant="outline" disabled={pending} onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" disabled={pending}>
              {pending ? 'Saving…' : 'Save minimum'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
