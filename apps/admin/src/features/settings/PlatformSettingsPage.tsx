// UI-029: platform settings, one tab per section.
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { useSettingsQuery } from '@/features/billing/api'
import { BillingSettingsForm } from '@/features/billing/BillingSettingsForm'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { StorageForm, TaxTemplatesForm } from './ListSettingsForms'
import { SectionForm } from './SectionForm'
import { SECTIONS } from './sections'

const TABS: [string, string][] = [
  ['billing', 'Billing'],
  ...SECTIONS.map(({ id, title }): [string, string] => [id, title]),
  ['storage', 'File storage'],
  ['tax', 'Tax templates'],
]

export default function PlatformSettingsPage() {
  const settings = useSettingsQuery()

  function content() {
    if (!settings.data) {
      if (!settings.isError) return <LoadingRows label="Loading settings" />
      return <ErrorWithRetry message={`The settings could not be loaded. ${writeMessage(problemOf(settings.error))}`} onRetry={() => void settings.refetch()} />
    }
    const data = settings.data
    return (
      <Tabs defaultValue="billing" className="gap-4">
        <div className="overflow-x-auto p-1">
          <TabsList>
            {TABS.map(([id, title]) => (
              <TabsTrigger key={id} value={id}>
                {title}
              </TabsTrigger>
            ))}
          </TabsList>
        </div>
        <TabsContent value="billing">
          <BillingSettingsForm />
        </TabsContent>
        {SECTIONS.map((section) => (
          <TabsContent key={section.id} value={section.id}>
            <SectionForm section={section} settings={data} />
          </TabsContent>
        ))}
        <TabsContent value="storage">
          <StorageForm settings={data} />
        </TabsContent>
        <TabsContent value="tax">
          <TaxTemplatesForm settings={data} />
        </TabsContent>
      </Tabs>
    )
  }

  return (
    <>
      <PageHeader title="Settings" crumbs={[{ label: 'Home', to: '/' }, { label: 'Settings' }]} />
      {content()}
    </>
  )
}
