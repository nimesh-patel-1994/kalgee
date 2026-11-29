// Read-only label and value pairs of a record.
import type { ReactNode } from 'react'

export function Details({ items }: { items: [string, ReactNode][] }) {
  return (
    <dl className="grid max-w-3xl gap-4 lg:grid-cols-2">
      {items.map(([label, value]) => (
        <div key={label} className="space-y-1">
          <dt className="text-muted-foreground">{label}</dt>
          <dd className="font-medium break-words">{value || 'Not given'}</dd>
        </div>
      ))}
    </dl>
  )
}
