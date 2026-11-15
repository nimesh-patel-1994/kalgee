import { useRouteError } from 'react-router'
import { Button } from '@/shared/ui/button'

/** Route-level error boundary with Retry (UI-001). Shows no technical detail to the user. */
export default function RouteError() {
  const error = useRouteError()
  if (import.meta.env.DEV) console.error(error)
  return (
    <section role="alert" className="mx-auto flex max-w-md flex-col items-center gap-3 py-16 text-center">
      <h1 className="text-2xl font-semibold">Something went wrong</h1>
      <p className="text-muted-foreground">This page could not be shown. Please try again.</p>
      <Button onClick={() => window.location.reload()}>Retry</Button>
    </section>
  )
}
