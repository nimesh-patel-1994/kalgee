// UI-017, UI-018, UI-021: one company: status actions, 'login as', profile, Company Admin, subscription, payments, history and usage.
import { Link, useParams } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { useFileQuery } from '@/features/files/api'
import { PaymentsTab } from '@/features/billing/PaymentsTab'
import { SubscriptionTab } from '@/features/subscriptions/SubscriptionTab'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { useCompanyQuery, useCompanyStatusMutation, useStartImpersonationMutation, type Company, type CompanyStatusChange } from './api'
import { CompanyAdminTab } from './CompanyAdminTab'
import { CompanyStatusBadge } from './CompanyStatusBadge'
import { DeleteCompanyDialog } from './DeleteCompanyDialog'
import { Details } from './Details'
import { ReasonDialog } from './ReasonDialog'
import { StatusHistoryTab } from './StatusHistoryTab'
import { UsageTab } from './UsageTab'

const MONTH = new Intl.DateTimeFormat('en-IN', { month: 'long', timeZone: 'UTC' })

function Profile({ company }: { company: Company }) {
  const logo = useFileQuery(company.logoFileId)
  const { line1, line2, city, pincode } = company.address
  return (
    <div className="space-y-4">
      {logo.data && <img src={logo.data} alt={`${company.name} logo`} className="size-16 rounded-lg border object-cover" />}
      <Details
        items={[
          ['GSTIN', company.gstin],
          ['PAN', company.pan],
          ['State', company.stateName ?? company.stateCode],
          ['Address', [line1, line2, city, pincode].filter(Boolean).join(', ')],
          ['Contact email', company.contactEmail],
          ['Contact phone', company.contactPhone],
          ['Currency', company.currency],
          ['Time zone', company.timezone],
          ['Financial year starts in', MONTH.format(Date.UTC(2000, company.fyStartMonth - 1, 1))],
        ]}
      />
    </div>
  )
}

function Actions({ company }: { company: Company }) {
  const status = useCompanyStatusMutation(company.id)
  const loginAs = useStartImpersonationMutation(company.id, Boolean(company.deleted))
  const suspended = company.status === 'suspended'

  const change = (action: CompanyStatusChange['action']) => async (reason: string) => {
    await status.mutateAsync({ action, reason, version: company.version })
    toast.success(action === 'suspend' ? `${company.name} was suspended.` : `${company.name} was reactivated.`)
  }

  return (
    <div className="flex flex-wrap gap-2">
      <ReasonDialog
        label="Log in as this company"
        variant="default"
        title={`Log in as ${company.name}?`}
        description="You act as this company for up to 30 minutes. Every change is recorded with your name."
        confirmLabel="Start login-as"
        onConfirm={(reason) => loginAs.mutateAsync(reason)}
      />
      {/* A deleted company can only be entered for support; every change answers 404. */}
      {!company.deleted && (
        <>
          <Button asChild variant="outline">
            <Link to={`/platform/companies/${company.id}/edit`}>Edit</Link>
          </Button>
          <ReasonDialog
            label={suspended ? 'Reactivate' : 'Suspend'}
            title={suspended ? `Reactivate ${company.name}?` : `Suspend ${company.name}?`}
            description={
              suspended
                ? 'Its users can sign in again. The status follows the subscription; the previous status returns only when there is none or it is paused. Refused if the subscription has ended.'
                : 'Its users are signed out at once and cannot sign in until you reactivate it.'
            }
            confirmLabel={suspended ? 'Reactivate company' : 'Suspend company'}
            destructive={!suspended}
            onConfirm={change(suspended ? 'reactivate' : 'suspend')}
          />
          <DeleteCompanyDialog company={company} />
        </>
      )}
    </div>
  )
}

export default function CompanyDetailPage() {
  const { companyId = '' } = useParams()
  const company = useCompanyQuery(companyId)
  const title = company.data?.name ?? 'Company'

  function content() {
    if (!company.data) {
      if (!company.isError) return <LoadingRows label="Loading company" />
      return <ErrorWithRetry message={`The company could not be loaded. ${writeMessage(problemOf(company.error))}`} onRetry={() => void company.refetch()} />
    }
    const data = company.data
    return (
      <>
        <div className="mb-6 flex flex-wrap items-center justify-between gap-3">
          <CompanyStatusBadge status={data.status} deleted={data.deleted} />
          <Actions company={data} />
        </div>
        <Tabs defaultValue="profile" className="gap-4">
          <div className="overflow-x-auto p-1">
            <TabsList>
              <TabsTrigger value="profile">Profile</TabsTrigger>
              <TabsTrigger value="admin">Company Admin</TabsTrigger>
              <TabsTrigger value="subscription">Subscription</TabsTrigger>
              <TabsTrigger value="payments">Payments</TabsTrigger>
              <TabsTrigger value="history">Status history</TabsTrigger>
              <TabsTrigger value="usage">Usage</TabsTrigger>
            </TabsList>
          </div>
          <TabsContent value="profile">
            <Profile company={data} />
          </TabsContent>
          <TabsContent value="admin">
            <CompanyAdminTab companyId={data.id} readOnly={Boolean(data.deleted)} />
          </TabsContent>
          <TabsContent value="subscription">
            <SubscriptionTab companyId={data.id} timeZone={data.timezone} readOnly={Boolean(data.deleted)} />
          </TabsContent>
          <TabsContent value="payments">
            <PaymentsTab companyId={data.id} />
          </TabsContent>
          <TabsContent value="history">
            <StatusHistoryTab companyId={data.id} />
          </TabsContent>
          <TabsContent value="usage">
            <UsageTab companyId={data.id} />
          </TabsContent>
        </Tabs>
      </>
    )
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: 'Companies', to: '/platform/companies' }, { label: title }]} />
      {content()}
    </>
  )
}
