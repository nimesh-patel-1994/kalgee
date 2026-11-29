// UI-024: Super Admin billing: invoices and the billing settings they need.
import { useEffect, useRef, useState } from 'react'
import { PageHeader } from '@/shared/page-header'
import { Button } from '@/shared/ui/button'
import { FormNotice } from '@/shared/ui/form'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { useSettingsQuery } from './api'
import { BillingSettingsForm } from './BillingSettingsForm'
import { InvoiceList } from './InvoiceList'

export default function BillingPage() {
  const [tab, setTab] = useState('invoices')
  const settings = useSettingsQuery()
  const missing = settings.data && !settings.data.billing
  const settingsTab = useRef<HTMLButtonElement>(null)
  const focusSettings = useRef(false)

  // The button that asked for the settings (on the page or in a pop-up) is gone afterwards, so the focus moves to the
  // tab. In an effect: a pop-up has released its focus trap by then.
  const openSettings = () => {
    focusSettings.current = true
    setTab('settings')
  }
  useEffect(() => {
    if (!focusSettings.current) return
    focusSettings.current = false
    settingsTab.current?.focus()
  }, [tab])

  return (
    <>
      <PageHeader title="Billing" crumbs={[{ label: 'Home', to: '/' }, { label: 'Billing' }]} />
      {missing && (
        <FormNotice className="mb-4 flex flex-wrap items-center justify-between gap-3">
          <span>Complete these first: legal name, GSTIN, address, SAC code, GST rate and invoice number prefix. No invoice can be issued until they are saved.</span>
          {tab !== 'settings' && (
            <Button variant="outline" onClick={openSettings}>
              Complete billing settings
            </Button>
          )}
        </FormNotice>
      )}
      <Tabs value={tab} onValueChange={setTab} className="gap-4">
        <div className="overflow-x-auto p-1">
          <TabsList>
            <TabsTrigger value="invoices">Invoices</TabsTrigger>
            <TabsTrigger ref={settingsTab} value="settings">Billing settings</TabsTrigger>
          </TabsList>
        </div>
        <TabsContent value="invoices">
          <InvoiceList onOpenSettings={openSettings} />
        </TabsContent>
        <TabsContent value="settings">
          <BillingSettingsForm />
        </TabsContent>
      </Tabs>
    </>
  )
}
