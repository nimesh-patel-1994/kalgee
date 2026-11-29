// UI-007: the user's active sessions (devices); log out one device or all of them.
import { toast } from 'sonner'
import { PINNED_CELL } from '@/shared/pinned-cell'
import { formatDateTime } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  AlertDialogTrigger,
} from '@/shared/ui/alert-dialog'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { Skeleton } from '@/shared/ui/skeleton'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/shared/ui/table'
import { useLogoutAllMutation, useRevokeSessionMutation, useSessionsQuery, type Session } from './api'
import { fallbackMessage, problemOf } from './messages'

const PLATFORMS: Record<Session['platform'], string> = { web: 'Web', android: 'Android', ios: 'iOS' }

function LogoutAllButton() {
  const logoutAll = useLogoutAllMutation()
  return (
    <AlertDialog>
      <AlertDialogTrigger asChild>
        <Button variant="destructive" disabled={logoutAll.isPending}>
          Log out from all devices
        </Button>
      </AlertDialogTrigger>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>Log out from all devices?</AlertDialogTitle>
          <AlertDialogDescription>Every device, including this one, is signed out. You will need to sign in again.</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>Cancel</AlertDialogCancel>
          <AlertDialogAction
            variant="destructive"
            onClick={() => logoutAll.mutate(undefined, { onError: (error) => toast.error(fallbackMessage(problemOf(error))) })}
          >
            Log out everywhere
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}

function SessionRow({ session }: { session: Session }) {
  const revoke = useRevokeSessionMutation()
  return (
    <TableRow>
      <TableCell className="sticky left-0 bg-background font-medium">
        <span className={`flex flex-wrap items-center gap-2 ${PINNED_CELL}`}>
          {session.deviceName}
          {session.current && <Badge variant="secondary">This device</Badge>}
        </span>
      </TableCell>
      <TableCell>{PLATFORMS[session.platform]}</TableCell>
      <TableCell>{formatDateTime(session.createdAt)}</TableCell>
      <TableCell>{formatDateTime(session.lastActivityAt)}</TableCell>
      <TableCell className="text-right">
        {!session.current && (
          <Button
            variant="outline"
            disabled={revoke.isPending}
            aria-label={`Log out ${session.deviceName}`}
            onClick={() => revoke.mutate(session.id, { onError: (error) => toast.error(fallbackMessage(problemOf(error))) })}
          >
            {revoke.isPending ? 'Logging out…' : 'Log out'}
          </Button>
        )}
      </TableCell>
    </TableRow>
  )
}

export default function SessionsPage() {
  const sessions = useSessionsQuery()
  const items = sessions.data?.items ?? []

  return (
    <>
      <PageHeader title="Active sessions" crumbs={[{ label: 'Home', to: '/' }, { label: 'Active sessions' }]}>
        {sessions.isSuccess && <LogoutAllButton />}
      </PageHeader>
      {sessions.isPending && (
        <div role="status" aria-label="Loading sessions" className="space-y-2">
          <Skeleton className="h-10 w-full" />
          <Skeleton className="h-10 w-full" />
          <Skeleton className="h-10 w-full" />
        </div>
      )}
      {sessions.isError && (
        <FormError className="flex flex-wrap items-center justify-between gap-3">
          <span>The sessions could not be loaded. {fallbackMessage(problemOf(sessions.error))}</span>
          <Button variant="outline" onClick={() => void sessions.refetch()}>
            Retry
          </Button>
        </FormError>
      )}
      {sessions.isSuccess && (
        <>
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead className="sticky left-0 bg-background">Device</TableHead>
                <TableHead>Platform</TableHead>
                <TableHead>Signed in</TableHead>
                <TableHead>Last activity</TableHead>
                <TableHead className="text-right">
                  <span className="sr-only">Actions</span>
                </TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {items.map((session) => (
                <SessionRow key={session.id} session={session} />
              ))}
            </TableBody>
          </Table>
          {items.every((session) => session.current) && <p className="mt-4 text-sm text-muted-foreground">No other devices are signed in.</p>}
        </>
      )}
    </>
  )
}
