import { useHealthQuery } from './health'

/** Development only (UI-001): tells the developer when the API or its database does not answer. Never rendered in production builds. */
export function DevHealthBanner() {
  const { data, isError } = useHealthQuery(import.meta.env.DEV)
  if (!import.meta.env.DEV) return null
  if (!isError && data?.status !== 'unhealthy') return null
  return (
    <p role="status" className="mb-4 rounded-md border border-warning bg-warning-muted px-3 py-2 text-sm text-warning">
      Development: the API is not healthy or not reachable.
    </p>
  )
}
