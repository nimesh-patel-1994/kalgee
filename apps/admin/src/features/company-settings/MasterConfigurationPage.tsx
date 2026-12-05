// UI-034: every feature of the company with its switch and whether it is active.
import { useRef, useState } from 'react'
import { Link } from 'react-router'
import { toast } from 'sonner'
import { problemOf } from '@/features/auth/messages'
import { writeMessage } from '@/features/access/messages'
import { PageHeader } from '@/shared/page-header'
import { PINNED_CELL } from '@/shared/pinned-cell'
import { SaveProblem } from '@/shared/save-problem'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { FormNotice } from '@/shared/ui/form'
import { Switch } from '@/shared/ui/switch'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/shared/ui/table'
import { useMasterConfigurationQuery, useSaveFeatureMutation, type Feature, type FeatureCode } from './api'
import { FeatureSheet } from './FeatureSheet'
import { blockedByPlan, hasDetails, reasonText } from './features'

function Status({ feature, blocked }: { feature: Feature; blocked: boolean }) {
  if (feature.active) return <Badge>Active</Badge>
  // A feature the plan does not include says so, also while it is switched off.
  const reason = blocked ? 'not-in-plan' : feature.inactiveReason
  return (
    <span className="flex flex-wrap gap-2">
      <Badge variant="secondary">Inactive</Badge>
      {reason && <Badge variant="outline">{reasonText(reason, feature)}</Badge>}
    </span>
  )
}

export default function MasterConfigurationPage() {
  const query = useMasterConfigurationQuery()
  const toggle = useSaveFeatureMutation()
  const [busy, setBusy] = useState<FeatureCode[]>([])
  const [refused, setRefused] = useState<{ name: string; error: unknown }>()
  const [open, setOpen] = useState<FeatureCode>()
  const opener = useRef<HTMLButtonElement>(null)

  const reload = async () => {
    const result = await query.refetch()
    return result.isError ? undefined : result.data
  }

  async function turn(feature: Feature, enabled: boolean) {
    setRefused(undefined)
    setBusy((codes) => [...codes, feature.code])
    try {
      // mutateAsync: switching a second row must not drop the first one's outcome.
      const saved = await toggle.mutateAsync({ code: feature.code, body: { enabled, version: feature.version } })
      const reason = saved.enabled && saved.inactiveReason ? ` It stays inactive: ${reasonText(saved.inactiveReason, saved)}.` : ''
      toast.success(`${saved.name} switched ${saved.enabled ? 'on' : 'off'}.${reason}`)
    } catch (error) {
      setRefused({ name: feature.name, error })
    } finally {
      setBusy((codes) => codes.filter((code) => code !== feature.code))
    }
  }

  function content() {
    if (query.isPending) return <LoadingRows label="Loading Master Configuration" />
    if (!query.data) {
      return <ErrorWithRetry message={`Master Configuration could not be loaded. ${writeMessage(problemOf(query.error))}`} onRetry={() => void query.refetch()} />
    }
    const { features, ecommerceInPlan, secretStoreConfigured } = query.data
    if (features.length === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">There is nothing to configure yet.</p>
    return (
      <div className="space-y-4">
        {!secretStoreConfigured && <FormNotice>Keys cannot be saved yet: the platform's secret store is not set up.</FormNotice>}
        <Table aria-label="Features">
          <TableHeader>
            <TableRow>
              <TableHead className="sticky left-0 z-10 bg-background">Feature</TableHead>
              <TableHead>On or off</TableHead>
              <TableHead>Status</TableHead>
              <TableHead>Setup</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {features.map((feature) => {
              const blocked = feature.editable && blockedByPlan(feature, ecommerceInPlan)
              return (
                <TableRow key={feature.code}>
                  <TableCell className="sticky left-0 bg-background font-medium">
                    <div className={PINNED_CELL}>{feature.name}</div>
                  </TableCell>
                  <TableCell>
                    <Switch
                      aria-label={feature.name}
                      checked={feature.enabled}
                      disabled={!feature.editable || (blocked && !feature.enabled) || busy.includes(feature.code)}
                      onCheckedChange={(enabled) => void turn(feature, enabled)}
                    />
                  </TableCell>
                  <TableCell>
                    <Status feature={feature} blocked={blocked} />
                  </TableCell>
                  <TableCell>
                    {!feature.editable ? (
                      <span>
                        Managed in{' '}
                        <Link to="/settings/tax" className="rounded-sm text-primary underline underline-offset-4 focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none">
                          Tax settings
                        </Link>
                      </span>
                    ) : (
                      hasDetails(feature) && (
                        <Button
                          type="button"
                          variant="outline"
                          aria-label={`Configure ${feature.name}`}
                          onClick={(event) => {
                            opener.current = event.currentTarget
                            setOpen(feature.code)
                          }}
                        >
                          Configure
                        </Button>
                      )
                    )}
                  </TableCell>
                </TableRow>
              )
            })}
          </TableBody>
        </Table>
      </div>
    )
  }

  const opened = query.data?.features.find((feature) => feature.code === open)

  return (
    <>
      <PageHeader title="Master Configuration" crumbs={[{ label: 'Home', to: '/' }, { label: 'Master Configuration' }]} />
      <div className="space-y-4">
        {refused && (
          <SaveProblem
            prefix={`${refused.name} was not changed.`}
            problem={problemOf(refused.error)}
            onReload={() => void reload().then((latest) => latest && setRefused(undefined))}
          />
        )}
        {content()}
      </div>
      {query.data && opened && (
        <FeatureSheet
          feature={opened}
          secretStoreConfigured={query.data.secretStoreConfigured}
          reload={async () => (await reload())?.features.find((feature) => feature.code === opened.code)}
          onClose={() => setOpen(undefined)}
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            if (opener.current?.isConnected) opener.current.focus()
          }}
        />
      )}
    </>
  )
}
