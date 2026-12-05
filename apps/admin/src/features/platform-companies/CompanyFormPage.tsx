// UI-016: create or edit a company.
import { useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { isOpen, useCompanyOffboardingQuery } from '@/features/offboarding/api'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormNotice } from '@/shared/ui/form'
import { useCompanyQuery, useCreateCompanyMutation, useUpdateCompanyMutation } from './api'
import { toBody, toChanges } from './company-values'
import { CompanyForm } from './CompanyForm'

function CreateCompany() {
  const navigate = useNavigate()
  const create = useCreateCompanyMutation()
  const submit = useCreateSubmit(create.mutate)

  return (
    <>
      <PageHeader title="New company" crumbs={[{ label: 'Home', to: '/' }, { label: 'Companies', to: '/platform/companies' }, { label: 'New company' }]} />
      <CompanyForm
        pending={create.isPending}
        problem={create.isError ? problemOf(create.error) : undefined}
        onSave={(values, onError) => {
          const body = { ...toBody(values), initialStatus: values.initialStatus }
          submit(
            body,
            (company) => {
              toast.success('Company created.')
              void navigate(`/platform/companies/${company.id}`)
            },
            onError,
          )
        }}
      />
    </>
  )
}

function EditCompany({ companyId }: { companyId: string }) {
  const navigate = useNavigate()
  // The form is built once from a fresh record, so its version is the one the user is looking at.
  const company = useCompanyQuery(companyId, { refetchOnMount: 'always' })
  const update = useUpdateCompanyMutation(companyId)
  const offboarding = useCompanyOffboardingQuery(companyId)
  const [formKey, setFormKey] = useState(0)
  const detail = `/platform/companies/${companyId}`
  const title = company.data ? `Edit ${company.data.name}` : 'Edit company'

  function content() {
    if (!company.data || !company.isFetchedAfterMount) {
      if (company.isError) {
        return <ErrorWithRetry message={`The company could not be loaded. ${writeMessage(problemOf(company.error))}`} onRetry={() => void company.refetch()} />
      }
      return <LoadingRows label="Loading company" />
    }
    if (company.data.deleted) return <FormNotice>This company is deleted and cannot be changed.</FormNotice>
    if (offboarding.data?.some(isOpen)) {
      return <FormNotice>This company is being offboarded and cannot be changed. Cancel the request on the Offboarding screen first.</FormNotice>
    }
    return (
      <CompanyForm
        key={formKey}
        company={company.data}
        pending={update.isPending}
        problem={update.isError ? problemOf(update.error) : undefined}
        onReload={() =>
          void company.refetch().then(({ isSuccess }) => {
            if (!isSuccess) return
            update.reset()
            setFormKey((key) => key + 1)
          })
        }
        onSave={(values, onError, opened = company.data) =>
          update.mutate(toChanges(values, opened), {
            onSuccess: () => {
              toast.success('Changes saved.')
              void navigate(detail)
            },
            onError: (error) => onError(problemOf(error)),
          })
        }
      />
    )
  }

  return (
    <>
      <PageHeader
        title={title}
        crumbs={[{ label: 'Home', to: '/' }, { label: 'Companies', to: '/platform/companies' }, { label: company.data?.name ?? 'Company', to: detail }, { label: 'Edit' }]}
      />
      {content()}
    </>
  )
}

export default function CompanyFormPage() {
  const { companyId } = useParams()
  return companyId ? <EditCompany key={companyId} companyId={companyId} /> : <CreateCompany />
}
