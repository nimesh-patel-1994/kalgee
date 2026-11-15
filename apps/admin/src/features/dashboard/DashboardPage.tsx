import { LayoutDashboard } from 'lucide-react'
import { PageHeader } from '@/shared/page-header'

/** Empty dashboard (UI-001); business widgets arrive with their features. */
export default function DashboardPage() {
  return (
    <>
      <PageHeader title="Dashboard" crumbs={[{ label: 'Home', to: '/' }, { label: 'Dashboard' }]} />
      <section aria-labelledby="empty-title" className="flex flex-col items-center gap-2 rounded-lg border border-dashed p-8 text-center">
        <LayoutDashboard aria-hidden="true" className="size-8 text-muted-foreground" />
        <h2 id="empty-title" className="text-lg font-semibold">Nothing to show yet</h2>
        <p className="max-w-md text-sm text-muted-foreground">Your dashboard fills up as modules are switched on for your company.</p>
      </section>
    </>
  )
}
