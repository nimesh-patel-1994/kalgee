// UI-033: company settings, one tab per section, the open one in `?tab=`.
import type { ReactNode } from 'react'
import { useSearchParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { useCompanySettingsQuery, useProfileQuery } from './api'
import { ProfileTab } from './ProfileTab'
import { AlertsTab, BankTab, InvoicesTab, SessionTab, StockRulesTab, type SettingsTabProps } from './SettingsTabs'

const SETTINGS_TABS = {
  bank: ['Bank', BankTab],
  invoices: ['Invoices', InvoicesTab],
  alerts: ['Alerts', AlertsTab],
  'stock-rules': ['Stock rules', StockRulesTab],
  session: ['Session', SessionTab],
} satisfies Record<string, [string, (props: SettingsTabProps) => ReactNode]>

const TABS: [string, string][] = [['profile', 'Profile'], ...Object.entries(SETTINGS_TABS).map(([id, [title]]): [string, string] => [id, title])]

/** The loading, error and loaded states of the record behind a tab. */
function Loaded<T>({
  query,
  what,
  children,
}: {
  query: { data?: T; error: unknown; isError: boolean; refetch: () => Promise<{ data?: T; isError: boolean }> }
  what: string
  children: (data: T, refetch: () => Promise<T | undefined>) => ReactNode
}) {
  if (query.data === undefined) {
    if (!query.isError) return <LoadingRows label={`Loading ${what}`} />
    return <ErrorWithRetry message={`The ${what} could not be loaded. ${writeMessage(problemOf(query.error))}`} onRetry={() => void query.refetch()} />
  }
  return children(query.data, async () => {
    const result = await query.refetch()
    return result.isError ? undefined : result.data
  })
}

function ProfileSection() {
  return (
    <Loaded query={useProfileQuery()} what="company profile">
      {(profile, refetch) => <ProfileTab profile={profile} refetch={refetch} />}
    </Loaded>
  )
}

function SettingsSection({ Tab }: { Tab: (props: SettingsTabProps) => ReactNode }) {
  return (
    <Loaded query={useCompanySettingsQuery()} what="company settings">
      {(settings, refetch) => <Tab settings={settings} refetch={refetch} />}
    </Loaded>
  )
}

export default function CompanySettingsPage() {
  const [search, setSearch] = useSearchParams()
  const asked = search.get('tab')
  const tab = TABS.some(([id]) => id === asked) ? (asked as string) : 'profile'

  return (
    <>
      <PageHeader title="Company settings" crumbs={[{ label: 'Home', to: '/' }, { label: 'Company settings' }]} />
      {/* Manual: focus that returns to a tab after 'Keep editing' must not open it. */}
      <Tabs value={tab} onValueChange={(next) => setSearch({ tab: next })} activationMode="manual" className="gap-4">
        <div className="overflow-x-auto p-1">
          <TabsList>
            {TABS.map(([id, title]) => (
              <TabsTrigger key={id} value={id}>
                {title}
              </TabsTrigger>
            ))}
          </TabsList>
        </div>
        <TabsContent value="profile">
          <ProfileSection />
        </TabsContent>
        {Object.entries(SETTINGS_TABS).map(([id, [, Tab]]) => (
          <TabsContent key={id} value={id}>
            <SettingsSection Tab={Tab} />
          </TabsContent>
        ))}
      </Tabs>
    </>
  )
}
