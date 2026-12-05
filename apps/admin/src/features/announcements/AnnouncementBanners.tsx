// UI-027: the running announcements above every page, maintenance first (the server's order), until dismissed.
// Title and body are rendered as text only (SEC-UI-002).
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { cn } from '@/lib/utils'
import { ErrorWithRetry } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { useActiveAnnouncementsQuery, useDismissMutation } from './api'
import { KINDS } from './labels'

export function AnnouncementBanners({ canDismiss }: { canDismiss: boolean }) {
  const active = useActiveAnnouncementsQuery()
  const dismiss = useDismissMutation()

  if (!active.data) {
    // Loading shows nothing: most of the time there is nothing to show.
    if (!active.isError) return null
    return (
      <div className="mb-4">
        <ErrorWithRetry message={`Announcements could not be loaded. ${writeMessage(problemOf(active.error))}`} onRetry={() => void active.refetch()} />
      </div>
    )
  }
  if (active.data.items.length === 0) return null

  return (
    <section aria-label="Announcements" className="mb-4 space-y-2">
      {active.data.items.map((item) => (
        <div
          key={item.id}
          className={cn(
            'flex flex-wrap items-start justify-between gap-3 rounded-md border px-3 py-2 text-sm',
            item.kind === 'maintenance' ? 'border-warning bg-warning/10' : 'border-primary-200 bg-primary-50',
          )}
        >
          <div className="min-w-0 flex-1 break-words">
            <p className="font-semibold">
              {KINDS[item.kind]}: {item.title}
            </p>
            <p className="whitespace-pre-line">{item.body}</p>
          </div>
          {canDismiss && (
            <Button
              type="button"
              variant="outline"
              aria-label={`Dismiss ${item.title}`}
              disabled={dismiss.isPending && dismiss.variables === item.id}
              onClick={() =>
                dismiss.mutate(item.id, {
                  // The banner is gone, so the focus goes to the page content.
                  onSuccess: () => document.getElementById('main')?.focus(),
                  onError: (error) => toast.error(`The announcement could not be dismissed. ${writeMessage(problemOf(error))}`),
                })
              }
            >
              Dismiss
            </Button>
          )}
        </div>
      ))}
    </section>
  )
}
