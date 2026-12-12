// UI-022: the email switches on the profile. In-app notifications cannot be switched off (TS-009 step 5).
import { useId } from 'react'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Checkbox } from '@/shared/ui/checkbox'
import { FormError } from '@/shared/ui/form'
import { Label } from '@/shared/ui/label'
import { usePreferencesQuery, useUpdatePreferencesMutation, type NotificationType } from './api'

const TYPES: Record<NotificationType, string> = {
  'subscription-expiring': 'Subscription ending soon',
  'subscription-expired': 'Subscription ended',
  'payment-received': 'Payment received',
  'approval-requested': 'Approval requests',
  'approval-decided': 'Approval decisions',
  'stock-alerts': 'Stock alerts',
}

function Switches() {
  const id = useId()
  const query = usePreferencesQuery()
  const update = useUpdatePreferencesMutation()

  if (!query.data) {
    if (!query.isError) return <LoadingRows label="Loading email settings" />
    return <ErrorWithRetry message={`The email settings could not be loaded. ${writeMessage(problemOf(query.error))}`} onRetry={() => void query.refetch()} />
  }
  // While saving, the boxes show what was sent; a refusal falls back to what the server holds.
  const shown = update.isPending ? update.variables : query.data.preferences
  if (shown.length === 0) return <p className="text-muted-foreground">There are no email notifications to choose.</p>
  return (
    <div className="space-y-2" aria-busy={update.isPending}>
      {update.isError && <FormError>{writeMessage(problemOf(update.error))}</FormError>}
      {shown.map(({ type, email }) => (
        <div key={type} className="flex min-h-9 items-center gap-2">
          <Checkbox
            id={`${id}-${type}`}
            checked={email}
            // Not `disabled`: that would drop the keyboard focus during the save.
            aria-disabled={update.isPending}
            onCheckedChange={(checked) => {
              if (update.isPending) return
              update.mutate(
                shown.map((entry) => (entry.type === type ? { type, email: checked === true } : entry)),
                { onSuccess: () => toast.success('Email settings saved.') },
              )
            }}
          />
          <Label htmlFor={`${id}-${type}`}>{TYPES[type] ?? type}</Label>
        </div>
      ))}
    </div>
  )
}

export function NotificationPreferences() {
  const heading = useId()
  return (
    <section aria-labelledby={heading} className="mt-8 max-w-md space-y-3">
      <h2 id={heading} className="text-lg font-semibold">
        Email notifications
      </h2>
      <p className="text-sm text-muted-foreground">Choose which notices are also sent by email. All of them appear under the bell.</p>
      <Switches />
    </section>
  )
}
