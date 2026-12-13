// UI-053: the dashboard's "Low stock" and "Expiring soon": the 5 newest open alerts of each, the total and a link to the list.
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { CreatePoButton } from '@/features/purchasing/CreatePoButton'
import { formatNumber } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { TextLink } from '@/shared/ui/text-link'
import { useAlertsQuery, type AlertKind } from './api'
import { alertText } from './words'

const ROWS = 5

function AlertWidget({ title, kind, empty }: { title: string; kind: AlertKind; empty: string }) {
  const list = useAlertsQuery({ page: 1, pageSize: ROWS, status: 'open', kind })
  const headingId = `widget-${kind}`

  function content() {
    if (list.isPending) return <LoadingRows label={`Loading ${title.toLowerCase()}`} />
    if (!list.data) return <ErrorWithRetry message={`The alerts could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) return <p className="text-sm text-muted-foreground">{empty}</p>
    return (
      <>
        <ul className="grid gap-2">
          {list.data.items.map((alert) => (
            <li key={alert.id} className="grid text-sm">
              <span>
                <TextLink to={`/stock/${alert.stockItemId}`}>{alert.itemName}</TextLink>
              </span>
              <span className="text-muted-foreground">{alertText(alert)}</span>
              <span className="justify-self-start">
                <CreatePoButton alert={alert} />
              </span>
            </li>
          ))}
        </ul>
        <p className="text-sm">
          <TextLink to={`/alerts?kind=${kind}`}>
            View all {formatNumber(list.data.totalCount)} {title.toLowerCase()} alerts
          </TextLink>
        </p>
      </>
    )
  }

  return (
    <section aria-labelledby={headingId} className="grid content-start gap-3 rounded-lg border p-4">
      <h2 id={headingId} className="text-lg font-semibold">
        {title}
      </h2>
      {content()}
    </section>
  )
}

export function AlertWidgets() {
  return (
    <div className="grid gap-4 lg:grid-cols-2">
      <AlertWidget title="Low stock" kind="low-stock" empty="Nothing is below its minimum." />
      <AlertWidget title="Expiring soon" kind="expiry" empty="Nothing is about to expire." />
    </div>
  )
}
