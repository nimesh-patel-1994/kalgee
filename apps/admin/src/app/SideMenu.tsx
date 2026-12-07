import { Fragment } from 'react'
import { NavLink } from 'react-router'
import { useMyPermissionsQuery } from '@/features/access/api'
import { isAllowed } from '@/features/access/permissions'
import { useSession } from '@/features/auth/api'
import { rateLimitNote } from '@/features/auth/messages'
import { cn } from '@/lib/utils'
import { Button } from '@/shared/ui/button'
import { Skeleton } from '@/shared/ui/skeleton'
import { menuItems } from './menu'

/** Main navigation; `collapsed` shows icons only (labels stay available to assistive tech). */
export function SideMenu({ collapsed = false, onNavigate }: { collapsed?: boolean; onNavigate?: () => void }) {
  const permissions = useMyPermissionsQuery()
  const impersonating = Boolean(useSession().impersonation)
  const items = menuItems.filter(
    ({ access, ownAccount }) => !(ownAccount && impersonating) && (!access || (permissions.data && isAllowed(permissions.data, access))),
  )

  return (
    <nav aria-label="Main" className="flex flex-col gap-1 p-3">
      {items.map(({ group, to, label, icon: Icon, badge: Badge }, index) => (
        <Fragment key={to}>
          {group !== items[index - 1]?.group && (
            <p className={cn('px-3 pt-3 pb-1 text-xs font-medium text-sidebar-muted-foreground first:pt-0', collapsed && 'sr-only')}>{group}</p>
          )}
          <NavLink
            to={to}
            // An entry whose address starts another entry's (Stock on hand, Adjustments) is active on its own address only.
            end={to === '/' || menuItems.some((other) => other.to.startsWith(`${to}/`))}
            onClick={onNavigate}
            title={collapsed ? label : undefined}
            className={({ isActive }) =>
              cn(
                'flex min-h-10 items-center gap-3 rounded-md px-3 text-sm font-medium text-sidebar-foreground outline-none hover:bg-sidebar-accent focus-visible:ring-3 focus-visible:ring-ring/50',
                isActive && 'bg-sidebar-accent text-sidebar-accent-foreground',
                collapsed && 'justify-center px-0',
              )
            }
          >
            <Icon aria-hidden="true" className="size-5 shrink-0" />
            <span className={cn(collapsed && 'sr-only')}>{label}</span>
            {Badge && <Badge />}
          </NavLink>
        </Fragment>
      ))}
      {permissions.isPending && (
        <div role="status" aria-label="Loading menu" className="space-y-1">
          <Skeleton className="h-10 w-full" />
          <Skeleton className="h-10 w-full" />
        </div>
      )}
      {permissions.isError && !permissions.data && (
        <div role="alert" className={cn('space-y-2 text-sm text-destructive', collapsed && 'sr-only')}>
          <p>The menu could not be loaded.{rateLimitNote(permissions.error)}</p>
          <Button variant="outline" onClick={() => void permissions.refetch()}>
            Retry
          </Button>
        </div>
      )}
    </nav>
  )
}
