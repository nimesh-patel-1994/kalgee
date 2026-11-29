import { Link } from 'react-router'
import { Button } from '@/shared/ui/button'

/** The 403 page (UI-009). UX only: the API authorises every request (SEC-UI-003). */
export default function ForbiddenPage() {
  return (
    <section className="mx-auto flex max-w-md flex-col items-center gap-3 py-16 text-center">
      <h1 className="text-2xl font-semibold">No access</h1>
      <p className="text-muted-foreground">You don't have access to this page.</p>
      <Button asChild>
        <Link to="/">Go to the dashboard</Link>
      </Button>
    </section>
  )
}
