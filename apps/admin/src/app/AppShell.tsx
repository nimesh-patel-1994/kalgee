// UI-001: top bar, side menu (collapsible; a sheet below 768 px) and content area.
import { Suspense, useLayoutEffect, useState } from 'react'
import { Link, Outlet, useLocation, useNavigationType } from 'react-router'
import { CircleUser, Menu, PanelLeftClose, PanelLeftOpen } from 'lucide-react'
import { Button } from '@/shared/ui/button'
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuLabel, DropdownMenuSeparator, DropdownMenuTrigger } from '@/shared/ui/dropdown-menu'
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from '@/shared/ui/sheet'
import { Skeleton } from '@/shared/ui/skeleton'
import { ThemeSwitch } from '@/shared/theme-switch'
import { useMediaQuery } from '@/shared/use-media-query'
import { AnnouncementBanners } from '@/features/announcements/AnnouncementBanners'
import { signOut, useMeQuery, useSession } from '@/features/auth/api'
import { NotificationBell } from '@/features/notifications/NotificationBell'
import { ImpersonationBanner } from '@/features/platform-companies/ImpersonationBanner'
import { DevHealthBanner } from '@/features/shell/DevHealthBanner'
import { ExpiryBanner } from '@/features/shell/ExpiryBanner'
import { SideMenu } from './SideMenu'

export function PageSkeleton() {
  return (
    <div role="status" aria-label="Loading page" className="space-y-4">
      <Skeleton className="h-8 w-1/3" />
      <Skeleton className="h-32 w-full" />
    </div>
  )
}

export function AppShell() {
  const isDesktop = useMediaQuery('(min-width: 768px)')
  const [collapsed, setCollapsed] = useState(false)
  const [sheetOpen, setSheetOpen] = useState(false)
  // UI-003: the signed-in user and company come from /v1/me (the Super Admin has no company).
  const me = useMeQuery().data
  const impersonating = Boolean(useSession().impersonation)
  // A newly opened page starts at its top; Back and Forward keep the position the browser restores. Not ScrollRestoration:
  // it writes to web storage (SEC-UI-007).
  const { pathname } = useLocation()
  const navigationType = useNavigationType()
  useLayoutEffect(() => {
    if (navigationType !== 'POP') document.documentElement.scrollTop = 0
    // Only another page resets the position, not a filter or a page number in the address.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [pathname])

  return (
    <div className="flex min-h-screen flex-col bg-background">
      <a
        href="#main"
        className="sr-only focus:not-sr-only focus:absolute focus:z-50 focus:m-2 focus:rounded-md focus:bg-primary focus:px-3 focus:py-2 focus:text-primary-foreground"
      >
        Skip to content
      </a>
      <div className="sticky top-0 z-30">
        <ImpersonationBanner />
        <header className="flex h-14 items-center gap-2 border-b bg-background px-3 md:px-4">
          {isDesktop ? (
            <Button variant="ghost" size="icon" aria-label={collapsed ? 'Expand side menu' : 'Collapse side menu'} aria-expanded={!collapsed} onClick={() => setCollapsed((c) => !c)}>
              {collapsed ? <PanelLeftOpen aria-hidden="true" /> : <PanelLeftClose aria-hidden="true" />}
            </Button>
          ) : (
            <Button variant="ghost" size="icon" aria-label="Open menu" aria-haspopup="dialog" onClick={() => setSheetOpen(true)}>
              <Menu aria-hidden="true" />
            </Button>
          )}
          <span className="text-xl font-semibold text-primary">Kalagee</span>
          <span className="ml-2 hidden truncate text-sm text-muted-foreground sm:inline" data-testid="company-name">
            {me && (me.company?.name ?? 'Platform administration')}
          </span>
          <div className="ml-auto flex items-center gap-1">
            <ThemeSwitch />
            {/* UI-022: only for a company user who is signed in as themselves. */}
            {me && me.roleKind !== 'super_admin' && !impersonating && <NotificationBell />}
            {/* Non-modal: a modal menu puts aria-hidden on a page that still holds focusable elements (axe aria-hidden-focus). */}
            <DropdownMenu modal={false}>
              <DropdownMenuTrigger asChild>
                <Button variant="ghost" size="icon" aria-label="User menu">
                  <CircleUser aria-hidden="true" />
                </Button>
              </DropdownMenuTrigger>
              <DropdownMenuContent align="end" className="min-w-56">
                <DropdownMenuLabel>
                  <span className="block truncate text-foreground">{me?.fullName ?? 'Account'}</span>
                  {me && <span className="block truncate font-normal">{me.email}</span>}
                </DropdownMenuLabel>
                <DropdownMenuSeparator />
                {!impersonating && (
                  <>
                    <DropdownMenuItem asChild>
                      <Link to="/profile">Profile</Link>
                    </DropdownMenuItem>
                    <DropdownMenuItem asChild>
                      <Link to="/profile/password">Change password</Link>
                    </DropdownMenuItem>
                    <DropdownMenuItem asChild>
                      <Link to="/profile/sessions">Active sessions</Link>
                    </DropdownMenuItem>
                    <DropdownMenuSeparator />
                  </>
                )}
                <DropdownMenuItem onSelect={() => void signOut()}>Sign out</DropdownMenuItem>
              </DropdownMenuContent>
            </DropdownMenu>
          </div>
        </header>
      </div>

      <div className="flex flex-1">
        {isDesktop ? (
          <aside className={collapsed ? 'w-16 shrink-0 border-r border-sidebar-border bg-sidebar' : 'w-60 shrink-0 border-r border-sidebar-border bg-sidebar'}>
            {/* Scrolls on its own, below the header (and the 'login as' banner above it). */}
            <div className={impersonating ? 'sticky top-24 max-h-[calc(100dvh-6rem)] overflow-y-auto' : 'sticky top-14 max-h-[calc(100dvh-3.5rem)] overflow-y-auto'}>
              <SideMenu collapsed={collapsed} />
            </div>
          </aside>
        ) : (
          <Sheet open={sheetOpen} onOpenChange={setSheetOpen}>
            <SheetContent side="left" className="overflow-y-auto bg-sidebar text-sidebar-foreground">
              <SheetHeader>
                <SheetTitle>Menu</SheetTitle>
                <SheetDescription className="sr-only">Main navigation</SheetDescription>
              </SheetHeader>
              <SideMenu onNavigate={() => setSheetOpen(false)} />
            </SheetContent>
          </Sheet>
        )}
        <main id="main" tabIndex={-1} className="min-w-0 flex-1 p-4 outline-none md:p-6">
          <DevHealthBanner />
          {me?.company?.status === 'expired' && <ExpiryBanner />}
          {/* UI-027: company users only; 'login as' sees them without Dismiss. */}
          {me?.company && <AnnouncementBanners canDismiss={!impersonating} />}
          <Suspense fallback={<PageSkeleton />}>
            <Outlet />
          </Suspense>
        </main>
      </div>
    </div>
  )
}
