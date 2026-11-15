import { Link } from 'react-router'

export interface Crumb {
  label: string
  to?: string
}

/** Page header with breadcrumb (UI-001). The last crumb is the current page. */
export function PageHeader({ title, crumbs, children }: { title: string; crumbs: Crumb[]; children?: React.ReactNode }) {
  return (
    <header className="mb-6 flex flex-wrap items-end justify-between gap-4">
      <div className="space-y-1">
        <nav aria-label="Breadcrumb">
          <ol className="flex items-center gap-1.5 text-sm text-muted-foreground">
            {crumbs.map((crumb, i) => {
              const last = i === crumbs.length - 1
              return (
                <li key={crumb.label} className="flex items-center gap-1.5">
                  {i > 0 && <span aria-hidden="true">/</span>}
                  {crumb.to && !last ? (
                    <Link to={crumb.to} className="rounded-sm underline-offset-4 hover:underline focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none">
                      {crumb.label}
                    </Link>
                  ) : (
                    <span aria-current={last ? 'page' : undefined}>{crumb.label}</span>
                  )}
                </li>
              )
            })}
          </ol>
        </nav>
        <h1 className="text-2xl font-semibold text-foreground">{title}</h1>
      </div>
      {children}
    </header>
  )
}
