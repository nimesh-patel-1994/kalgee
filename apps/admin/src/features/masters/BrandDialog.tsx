// UI-037: create or rename a brand.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useRefusedFocus } from '@/shared/use-refused-focus'
import { useCreateBrandMutation, useFetchBrand, useUpdateBrandMutation, type Brand } from './api'
import { brandSchema, type BrandValues } from './schemas'

export function BrandDialog({
  brand,
  onClose,
  onCloseAutoFocus,
}: {
  /** Absent for a new one. */
  brand?: Brand
  onClose: () => void
  onCloseAutoFocus: (event: Event) => void
}) {
  /** The record the form was built from; a reload after a version conflict replaces it. */
  const [stored, setStored] = useState(brand)
  const create = useCreateBrandMutation()
  const update = useUpdateBrandMutation()
  const submit = useCreateSubmit(create.mutate)
  const fetchBrand = useFetchBrand()
  const form = useForm<BrandValues>({ resolver: zodResolver(brandSchema), mode: 'onTouched', defaultValues: { name: brand?.name ?? '' } })
  const { errors } = form.formState
  const pending = create.isPending || update.isPending
  const setRefused = useRefusedFocus(form.setFocus, pending)
  const error = create.error ?? update.error
  const failure = error ? problemOf(error) : undefined

  const onSubmit = form.handleSubmit((values) => {
    setRefused(undefined)
    const saved = () => {
      toast.success(brand ? 'Brand saved.' : 'Brand created.')
      onClose()
    }
    const refused = (problem: AppProblem) => {
      if (problem.code === 'brand-name-taken') {
        form.setError('name', { type: 'server', message: 'Another brand already has this name.' })
        setRefused('name')
      } else applyFieldErrors(form, problem)
    }
    if (stored) update.mutate({ brandId: stored.id, body: { ...values, version: stored.version } }, { onSuccess: saved, onError: (cause) => refused(problemOf(cause)) })
    else submit(values, saved, refused)
  })

  const reload = async () => {
    if (!stored) return
    const latest = await fetchBrand(stored.id).catch(() => undefined)
    if (!latest) return
    setStored(latest)
    form.reset({ name: latest.name })
    update.reset()
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>{brand ? 'Edit brand' : 'New brand'}</DialogTitle>
          <DialogDescription>Products can be given a brand.</DialogDescription>
        </DialogHeader>
        <form noValidate onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid gap-4">
          {failure && failure.code !== 'brand-name-taken' && <SaveProblem problem={failure} onReload={() => void reload()} />}
          <FormField label="Name" required error={errors.name?.message}>
            {(control) => <Input {...control} {...form.register('name')} maxLength={80} autoComplete="off" disabled={pending} />}
          </FormField>
          <DialogFooter>
            <Button type="submit" disabled={pending}>
              {brand ? 'Save brand' : 'Create brand'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
