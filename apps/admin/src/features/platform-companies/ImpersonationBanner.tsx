// UI-018 / UI-REV-015: shown on every page of the shell while acting as a company; it cannot be dismissed.
import { TriangleAlert } from 'lucide-react'
import { useMeQuery, useSession } from '@/features/auth/api'
import { Button } from '@/shared/ui/button'
import { useEndImpersonationMutation } from './api'

export function ImpersonationBanner() {
  const { impersonation } = useSession()
  const me = useMeQuery().data
  const end = useEndImpersonationMutation()
  if (!impersonation) return null
  const name = me?.impersonation?.companyName ?? impersonation.companyName
  const state = impersonation.companyDeleted ? 'deleted' : me?.company?.status === 'suspended' ? 'suspended' : null

  return (
    <section aria-label="Login as a company" className="flex flex-wrap items-center justify-between gap-2 bg-warning px-3 py-2 text-sm text-on-warning md:px-4">
      <p className="flex min-w-0 items-center gap-2">
        <TriangleAlert aria-hidden="true" className="size-4 shrink-0" />
        <span>
          You are acting as <strong>{name}</strong> (Super Admin). Every change is recorded.
          {state && ` This company is ${state}.`}
        </span>
      </p>
      <Button variant="outline" size="sm" className="text-foreground" disabled={end.isPending} onClick={() => end.mutate()}>
        End
      </Button>
    </section>
  )
}
