// UI-040, UI-058: the tax system, the company's default tax and the HSN lookup; the rate history on its own tab.
import { useSearchParams } from 'react-router'
import { useMyPermissionsQuery } from '@/features/access/api'
import { writeMessage } from '@/features/access/messages'
import { isAllowed } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormNotice } from '@/shared/ui/form'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { ApplyDefaultDialog } from './ApplyDefaultDialog'
import { useTaxDefaultsQuery, useTaxRatesQuery, useTaxSystemsQuery } from './api'
import { HsnLookup } from './HsnLookup'
import { RateHistory } from './RateHistory'
import { TaxDefaultsForm } from './TaxDefaultsForm'

const INDIA_GST = 'IN-GST'

export default function TaxSettingsPage() {
  const [search, setSearch] = useSearchParams()
  const tab = search.get('tab') === 'history' ? 'history' : 'defaults'
  const mine = useMyPermissionsQuery()
  // Saving belongs to the Company Admin alone (`x-auth: company-admin`; no 'login as').
  const canSave = mine.data ? isAllowed(mine.data, 'company-admin') : false
  const defaults = useTaxDefaultsQuery()
  const systemCode = defaults.data?.taxSystemCode ?? INDIA_GST
  const systems = useTaxSystemsQuery()
  const rates = useTaxRatesQuery(systemCode)
  const system = systems.data?.items.find((item) => item.code === systemCode)
  const denied = defaults.isError && problemOf(defaults.error).status === 403

  function form() {
    if (denied) return <FormNotice>The company's default tax is shown to the Company Admin only.</FormNotice>
    const failed = [defaults, rates].find((query) => query.isError && !query.data)
    if (failed) {
      return (
        <ErrorWithRetry
          message={`The tax settings could not be loaded. ${writeMessage(problemOf(failed.error))}`}
          onRetry={() => {
            void defaults.refetch()
            void rates.refetch()
          }}
        />
      )
    }
    if (!defaults.data || !rates.data) return <LoadingRows label="Loading tax settings" />
    return (
      <TaxDefaultsForm
        defaults={defaults.data}
        rates={rates.data.items}
        readOnly={!canSave}
        refetch={async () => {
          const result = await defaults.refetch()
          return result.isError ? undefined : result.data
        }}
      />
    )
  }

  return (
    <>
      <PageHeader title="Tax settings" crumbs={[{ label: 'Home', to: '/' }, { label: 'Tax settings' }]} />
      {/* Manual: focus that returns to a tab after 'Keep editing' must not open it. */}
      <Tabs value={tab} onValueChange={(next) => setSearch({ tab: next })} activationMode="manual" className="gap-4">
        <div className="overflow-x-auto p-1">
          <TabsList>
            <TabsTrigger value="defaults">Defaults</TabsTrigger>
            <TabsTrigger value="history">Rate history</TabsTrigger>
          </TabsList>
        </div>
        <TabsContent value="defaults" className="space-y-8">
          {system && (
            <p className="text-sm text-muted-foreground">
              Tax system: <span className="font-medium text-foreground">{system.name}</span>, currency {system.currency}
            </p>
          )}
          {systems.isError && !systems.data && (
            <ErrorWithRetry message={`The tax system could not be loaded. ${writeMessage(problemOf(systems.error))}`} onRetry={() => void systems.refetch()} />
          )}
          {form()}
          {canSave && defaults.data && <ApplyDefaultDialog defaults={defaults.data} />}
          <HsnLookup />
        </TabsContent>
        <TabsContent value="history">
          <RateHistory />
        </TabsContent>
      </Tabs>
    </>
  )
}
