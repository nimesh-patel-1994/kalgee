// UI-017, UI-018, UI-021: one company: status actions, 'login as', profile, Company Admin, subscription, payments, history and usage.
import { useRef } from 'react'
import { Link, useParams } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { isOpen, useCompanyOffboardingQuery } from '@/features/offboarding/api'
import { StartOffboardingDialog } from '@/features/offboarding/StartOffboardingDialog'
import { problemOf } from '@/features/auth/messages'
import { useFileQuery } from '@/features/files/api'
import { PaymentsTab } from '@/features/billing/PaymentsTab'
import { SubscriptionTab } from '@/features/subscriptions/SubscriptionTab'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { TextLink } from '@/shared/ui/text-link'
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

function Actions({ company, offboarding }: { company: Company; offboarding: ReturnType<typeof useCompanyOffboardingQuery> }) {
  const status = useCompanyStatusMutation(company.id)
  const loginAs = useStartImpersonationMutation(company.id)
  const suspended = company.status === 'suspended'
  /** Takes the focus when the "Offboard" button goes away. */
  const group = useRef<HTMLDivElement>(null)
  // UI-031: an open offboarding request refuses every change and 'login as'; a purged company is gone for good.
  const open = offboarding.data?.some(isOpen)
  const purged = offboarding.data?.some((request) => request.status === 'deleted')

  const change = (action: CompanyStatusChange['action']) => async (reason: string) => {
    await status.mutateAsync({ action, reason, version: company.version })
    toast.success(action === 'suspend' ? `${company.name} was suspended.` : `${company.name} was reactivated.`)
  }

  return (
    <div
      ref={group}
      role="group"
      aria-label="Company actions"
      tabIndex={-1}
      className="flex flex-wrap items-center gap-2 rounded-sm focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
    >
      {offboarding.isError && !offboarding.data && (
        <div className="w-full">
          <ErrorWithRetry
            message={`The offboarding status could not be loaded. ${writeMessage(problemOf(offboarding.error))}`}
            onRetry={() => void offboarding.refetch()}
          />
        </div>
      )}
      {open && (
        <p className="w-full text-sm text-muted-foreground">
          An <TextLink to="/platform/offboarding">offboarding request</TextLink> is open: the company cannot be changed, reactivated or entered
          until you cancel it.
        </p>
      )}
      {purged && <p className="w-full text-sm text-muted-foreground">This company was offboarded and its data has been deleted.</p>}
      {/* 'Login as' of a deleted company answers 404. */}
      {!company.deleted && !open && (
        <ReasonDialog
          label="Log in as this company"
          variant="default"
          title={`Log in as ${company.name}?`}
          description="You act as this company for up to 30 minutes. Every change is recorded with your name."
          confirmLabel="Start login-as"
          onConfirm={(reason) => loginAs.mutateAsync(reason)}
        />
      )}
      {/* Every change of a deleted company answers 404. */}
      {!company.deleted && (
        <>
          {!open && (
            <Button asChild variant="outline">
              <Link to={`/platform/companies/${company.id}/edit`}>Edit</Link>
            </Button>
          )}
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
            disabled={suspended && (!offboarding.data || open)}
            onConfirm={change(suspended ? 'reactivate' : 'suspend')}
          />
          {!open && <DeleteCompanyDialog company={company} />}
        </>
      )}
      {/* A soft-deleted company can be offboarded too. */}
      {offboarding.data && !open && !purged && <StartOffboardingDialog company={company} focusAfterStart={group} />}
    </div>
  )
}

export default function CompanyDetailPage() {
  const { companyId = '' } = useParams()
  const company = useCompanyQuery(companyId)
  const offboarding = useCompanyOffboardingQuery(companyId)
  const title = company.data?.name ?? 'Company'

  function content() {
    if (!company.data) {
      if (!company.isError) return <LoadingRows label="Loading company" />
      return <ErrorWithRetry message={`The company could not be loaded. ${writeMessage(problemOf(company.error))}`} onRetry={() => void company.refetch()} />
    }
    const data = company.data
    const readOnly = Boolean(data.deleted) || Boolean(offboarding.data?.some(isOpen))
    return (
      <>
        <div className="mb-6 flex flex-wrap items-center justify-between gap-3">
          <CompanyStatusBadge status={data.status} deleted={data.deleted} />
          <Actions company={data} offboarding={offboarding} />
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
            <CompanyAdminTab companyId={data.id} readOnly={readOnly} />
          </TabsContent>
          <TabsContent value="subscription">
            <SubscriptionTab companyId={data.id} timeZone={data.timezone} readOnly={readOnly} />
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
