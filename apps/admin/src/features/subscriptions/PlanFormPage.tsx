// UI-020: create or edit a plan.
import { useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormNotice } from '@/shared/ui/form'
import { useCreatePlanMutation, usePlanQuery, useUpdatePlanMutation } from './api'
import { PlanForm } from './PlanForm'

const LIST = '/platform/plans'
const crumbs = (last: string) => [{ label: 'Home', to: '/' }, { label: 'Plans', to: LIST }, { label: last }]

function CreatePlan() {
  const navigate = useNavigate()
  const create = useCreatePlanMutation()
  const submit = useCreateSubmit(create.mutate)

  return (
    <>
      <PageHeader title="New plan" crumbs={crumbs('New plan')} />
      <PlanForm
        pending={create.isPending}
        problem={create.isError ? problemOf(create.error) : undefined}
        onSave={(body, onError) =>
          submit(
            body,
            () => {
              toast.success('Plan created.')
              void navigate(LIST)
            },
            onError,
          )
        }
      />
    </>
  )
}

function EditPlan({ planId }: { planId: string }) {
  const navigate = useNavigate()
  // The form is built once from a fresh record, so its version is the one the user is looking at.
  const plan = usePlanQuery(planId, { refetchOnMount: 'always' })
  const update = useUpdatePlanMutation(planId)
  const [formKey, setFormKey] = useState(0)
  const title = plan.data ? `Edit ${plan.data.name}` : 'Edit plan'

  function content() {
    if (!plan.data || !plan.isFetchedAfterMount) {
      if (plan.isError) {
        return <ErrorWithRetry message={`The plan could not be loaded. ${writeMessage(problemOf(plan.error))}`} onRetry={() => void plan.refetch()} />
      }
      return <LoadingRows label="Loading plan" />
    }
    return (
      <div className="space-y-4">
        {plan.data.archived && <FormNotice>This plan is archived and cannot be assigned.</FormNotice>}
        <FormNotice>Running subscriptions keep their terms until they are renewed or the plan is changed.</FormNotice>
        <PlanForm
          key={formKey}
          plan={plan.data}
          pending={update.isPending}
          problem={update.isError ? problemOf(update.error) : undefined}
          onReload={() =>
            void plan.refetch().then(({ isSuccess }) => {
              if (!isSuccess) return
              update.reset()
              setFormKey((key) => key + 1)
            })
          }
          onSave={(body, onError, opened = plan.data) =>
            update.mutate(
              { ...body, version: opened.version },
              {
                onSuccess: () => {
                  toast.success('Changes saved.')
                  void navigate(LIST)
                },
                onError: (error) => onError(problemOf(error)),
              },
            )
          }
        />
      </div>
    )
  }

  return (
    <>
      <PageHeader title={title} crumbs={crumbs(title)} />
      {content()}
    </>
  )
}

export default function PlanFormPage() {
  const { planId } = useParams()
  return planId ? <EditPlan key={planId} planId={planId} /> : <CreatePlan />
}
