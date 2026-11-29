// UI-022: the bell with the unread count and its side panel (a dialog: Esc closes, focus is trapped and returns).
import { useRef, useState } from 'react'
import { Bell } from 'lucide-react'
import { useNavigate } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { formatDateTime } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle, SheetTrigger } from '@/shared/ui/sheet'
import { useMarkAllReadMutation, useMarkReadMutation, useNotificationsQuery, useUnreadCountQuery, type Notification } from './api'

/** The in-app path of a notification link; undefined for anything that would leave the app. */
function appPath(link: string | null | undefined) {
  // Control characters are dropped by URL parsing (`/<tab>/host` becomes `//host`), so they are refused first.
  if (!link?.startsWith('/') || /\p{Cc}/u.test(link) || !URL.canParse(link, window.location.origin)) return undefined
  const { origin, pathname, search, hash } = new URL(link, window.location.origin)
  return origin === window.location.origin && !pathname.startsWith('//') ? pathname + search + hash : undefined
}

function Item({ item, onOpen }: { item: Notification; onOpen: (item: Notification) => void }) {
  const unread = !item.readAt
  const content = (
    <>
      <span className="flex items-start justify-between gap-2">
        <span className={unread ? 'font-semibold' : 'font-medium'}>{item.title}</span>
        {unread && <Badge>Unread</Badge>}
      </span>
      <span className="block break-words">{item.body}</span>
      <span className="block text-muted-foreground">{formatDateTime(item.createdAt)}</span>
    </>
  )
  // A read notification without a target has nothing to do, so it is not a control.
  if (!unread && !appPath(item.link)) return <div className="space-y-1 p-3">{content}</div>
  return (
    <button
      type="button"
      className="block w-full space-y-1 rounded-md p-3 text-left outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring/50"
      onClick={() => onOpen(item)}
    >
      {content}
    </button>
  )
}

function Panel({ unread, onNavigate }: { unread: number; onNavigate: (to: string) => void }) {
  const list = useNotificationsQuery(true)
  const markRead = useMarkReadMutation()
  const markAll = useMarkAllReadMutation()
  const heading = useRef<HTMLDivElement>(null)
  const failure = markRead.error ?? markAll.error

  const open = (item: Notification) => {
    if (!item.readAt) markRead.mutate(item.id)
    const path = appPath(item.link)
    if (path) onNavigate(path)
    // The item stops being a control once read, so the focus stays in the panel.
    else heading.current?.focus()
  }

  /** A failed refresh or "older" page keeps what is already shown, below the message. */
  const loadError = list.isError && (
    <ErrorWithRetry message={`The notifications could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
  )

  function content() {
    if (!list.data) return loadError || <LoadingRows label="Loading notifications" />
    const items = list.data.pages.flatMap((page) => page.items)
    if (items.length === 0) return <p className="text-muted-foreground">No notifications in the last 30 days.</p>
    return (
      <>
        <ul aria-label="Notifications, newest first" className="divide-y">
          {items.map((item) => (
            <li key={item.id}>
              <Item item={item} onOpen={open} />
            </li>
          ))}
        </ul>
        {list.hasNextPage && (
          <Button variant="outline" disabled={list.isFetchingNextPage} onClick={() => void list.fetchNextPage()}>
            Show older notifications
          </Button>
        )}
      </>
    )
  }

  return (
    <div ref={heading} tabIndex={-1} className="flex min-h-0 flex-1 flex-col gap-3 overflow-y-auto px-4 pb-4 outline-none">
      {failure && <FormError>{writeMessage(problemOf(failure))}</FormError>}
      {unread > 0 && (
        <Button
          variant="outline"
          className="self-start"
          disabled={markAll.isPending}
          onClick={() => {
            markAll.mutate()
            heading.current?.focus()
          }}
        >
          Mark all as read
        </Button>
      )}
      {list.data && loadError}
      {content()}
    </div>
  )
}

export function NotificationBell() {
  const [open, setOpen] = useState(false)
  const unread = useUnreadCountQuery().data?.unread ?? 0
  const navigate = useNavigate()

  return (
    <Sheet open={open} onOpenChange={setOpen}>
      <SheetTrigger asChild>
        <Button variant="ghost" size="icon" className="relative" aria-label={unread > 0 ? `Notifications, ${unread} unread` : 'Notifications'}>
          <Bell aria-hidden="true" />
          {unread > 0 && (
            <Badge aria-hidden="true" className="absolute -top-1 -right-1 px-1">
              {unread > 99 ? '99+' : unread}
            </Badge>
          )}
        </Button>
      </SheetTrigger>
      <SheetContent side="right">
        <SheetHeader>
          <SheetTitle>Notifications</SheetTitle>
          <SheetDescription>Messages of the last 30 days.</SheetDescription>
        </SheetHeader>
        <Panel
          unread={unread}
          onNavigate={(to) => {
            setOpen(false)
            void navigate(to)
          }}
        />
      </SheetContent>
    </Sheet>
  )
}
