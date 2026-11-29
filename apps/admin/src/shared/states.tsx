// The loading and error states every data screen shares (ui-scope: default states).
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { Skeleton } from '@/shared/ui/skeleton'

export function LoadingRows({ label }: { label: string }) {
  return (
    <div role="status" aria-label={label} className="space-y-2">
      <Skeleton className="h-10 w-full" />
      <Skeleton className="h-10 w-full" />
      <Skeleton className="h-10 w-full" />
    </div>
  )
}

export function ErrorWithRetry({ message, onRetry }: { message: string; onRetry: () => void }) {
  return (
    <FormError className="flex flex-wrap items-center justify-between gap-3">
      <span>{message}</span>
      <Button variant="outline" onClick={onRetry}>
        Retry
      </Button>
    </FormError>
  )
}
