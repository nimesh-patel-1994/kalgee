// UI-058: a changed default rate is confirmed with the old and the new rate before it is saved.
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '@/shared/ui/alert-dialog'
import { Button } from '@/shared/ui/button'
import type { TaxDefaults } from './api'
import { ratesText } from './tax-values'

export function TaxDefaultDialog({
  from,
  to,
  pending,
  onCancel,
  onConfirm,
  onCloseAutoFocus,
}: {
  from: TaxDefaults
  to: { cgstRate: number; sgstRate: number; igstRate: number }
  pending: boolean
  onCancel: () => void
  onConfirm: () => void
  onCloseAutoFocus: (event: Event) => void
}) {
  return (
    <AlertDialog open onOpenChange={(open) => !open && !pending && onCancel()}>
      <AlertDialogContent onCloseAutoFocus={onCloseAutoFocus}>
        <AlertDialogHeader>
          <AlertDialogTitle>Change the default tax rate?</AlertDialogTitle>
          <AlertDialogDescription>Products on the default rate follow it; products with their own rate keep it.</AlertDialogDescription>
        </AlertDialogHeader>
        <dl className="grid gap-1 text-sm">
          <div>
            <dt className="inline text-muted-foreground">Old rate: </dt>
            <dd className="inline font-medium">{ratesText(from)}</dd>
          </div>
          <div>
            <dt className="inline text-muted-foreground">New rate: </dt>
            <dd className="inline font-medium">{ratesText(to)}</dd>
          </div>
        </dl>
        <AlertDialogFooter>
          <AlertDialogCancel disabled={pending}>Cancel</AlertDialogCancel>
          <Button type="button" disabled={pending} onClick={onConfirm}>
            {pending ? 'Saving…' : 'Change rate'}
          </Button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
