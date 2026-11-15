// UI-001: top bar, side menu (collapsible; a sheet below 768 px) and content area.
import { Suspense, useState } from 'react'
import { Outlet } from 'react-router'
import { Bell, CircleUser, Menu, PanelLeftClose, PanelLeftOpen } from 'lucide-react'
import { Button } from '@/shared/ui/button'
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuLabel, DropdownMenuSeparator, DropdownMenuTrigger } from '@/shared/ui/dropdown-menu'
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from '@/shared/ui/sheet'
import { Skeleton } from '@/shared/ui/skeleton'
import { useMediaQuery } from '@/shared/use-media-query'
import { DevHealthBanner } from '@/features/shell/DevHealthBanner'
import { SideMenu } from './SideMenu'

// shortcut(UI-001): company name and user are placeholders; they come from /v1/me with the auth session (UI-003).
const COMPANY_NAME = 'Your company'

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

  return (
    <div className="flex min-h-screen flex-col bg-background">
      <a
        href="#main"
        className="sr-only focus:not-sr-only focus:absolute focus:z-50 focus:m-2 focus:rounded-md focus:bg-primary focus:px-3 focus:py-2 focus:text-primary-foreground"
      >
        Skip to content
      </a>
      <header className="sticky top-0 z-30 flex h-14 items-center gap-2 border-b bg-background px-3 md:px-4">
        {isDesktop ? (
          <Button variant="ghost" size="icon" aria-label={collapsed ? 'Expand side menu' : 'Collapse side menu'} aria-expanded={!collapsed} onClick={() => setCollapsed((c) => !c)}>
            {collapsed ? <PanelLeftOpen aria-hidden="true" /> : <PanelLeftClose aria-hidden="true" />}
          </Button>
        ) : (
          <Button variant="ghost" size="icon" aria-label="Open menu" aria-haspopup="dialog" onClick={() => setSheetOpen(true)}>
            <Menu aria-hidden="true" />
          </Button>
        )}
        <span className="text-xl font-semibold text-primary">Kalgee</span>
        <span className="ml-2 hidden truncate text-sm text-muted-foreground sm:inline" data-testid="company-name">
          {COMPANY_NAME}
        </span>
        <div className="ml-auto flex items-center gap-1">
          <Button variant="ghost" size="icon" aria-label="Notifications (coming soon)" disabled>
            <Bell aria-hidden="true" />
          </Button>
          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <Button variant="ghost" size="icon" aria-label="User menu">
                <CircleUser aria-hidden="true" />
              </Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end">
              <DropdownMenuLabel>Not signed in</DropdownMenuLabel>
              <DropdownMenuSeparator />
              <DropdownMenuItem disabled>Profile</DropdownMenuItem>
              <DropdownMenuItem disabled>Sign out</DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>
        </div>
      </header>

      <div className="flex flex-1">
        {isDesktop ? (
          <aside className={collapsed ? 'w-16 shrink-0 border-r bg-sidebar' : 'w-60 shrink-0 border-r bg-sidebar'}>
            <SideMenu collapsed={collapsed} />
          </aside>
        ) : (
          <Sheet open={sheetOpen} onOpenChange={setSheetOpen}>
            <SheetContent side="left" className="bg-sidebar">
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
          <Suspense fallback={<PageSkeleton />}>
            <Outlet />
          </Suspense>
        </main>
      </div>
    </div>
  )
}
