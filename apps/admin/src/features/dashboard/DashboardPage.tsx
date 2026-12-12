import { LayoutDashboard } from 'lucide-react'
import { useMyPermissionsQuery } from '@/features/access/api'
import { isAllowed } from '@/features/access/permissions'
import { AlertWidgets } from '@/features/alerts/AlertWidgets'
import { PageHeader } from '@/shared/page-header'

/** The dashboard (UI-001); business widgets arrive with their features: the stock alerts (UI-053). */
export default function DashboardPage() {
  // The menu reports a failed load and offers Retry: this page, which mounts later, must not start the load again.
  const { data: mine } = useMyPermissionsQuery({ retryOnMount: false })
  const seesAlerts = mine && isAllowed(mine, { module: 'alerts', action: 'view' })
  return (
    <>
      <PageHeader title="Dashboard" crumbs={[{ label: 'Home', to: '/' }, { label: 'Dashboard' }]} />
      {seesAlerts ? (
        <AlertWidgets />
      ) : (
        <section aria-labelledby="empty-title" className="flex flex-col items-center gap-2 rounded-lg border border-dashed p-8 text-center">
          <LayoutDashboard aria-hidden="true" className="size-8 text-muted-foreground" />
          <h2 id="empty-title" className="text-lg font-semibold">Nothing to show yet</h2>
          <p className="max-w-md text-sm text-muted-foreground">Your dashboard fills up as modules are switched on for your company.</p>
        </section>
      )}
    </>
  )
}
