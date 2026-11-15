import { Link } from 'react-router'
import { Button } from '@/shared/ui/button'

export default function NotFoundPage() {
  return (
    <section className="mx-auto flex max-w-md flex-col items-center gap-3 py-16 text-center">
      <h1 className="text-2xl font-semibold">Page not found</h1>
      <p className="text-muted-foreground">The page you are looking for does not exist or has moved.</p>
      <Button asChild>
        <Link to="/">Back to the dashboard</Link>
      </Button>
    </section>
  )
}
