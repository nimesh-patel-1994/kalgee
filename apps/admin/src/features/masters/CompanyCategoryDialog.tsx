// UI-036: create or change an own category. A sub-category takes its parent's compliance profile when it is put under it.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { SaveProblem } from '@/shared/save-problem'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { useRefusedFocus } from '@/shared/use-refused-focus'
import { useCreateCategoryMutation, useFetchCategory, useReferenceProfilesQuery, useUpdateCategoryMutation, type Category, type CategoryWrite } from './api'
import { categorySchema, NO_PARENT, type CategoryValues } from './schemas'

const toValues = (category: Category | undefined): CategoryValues => ({
  name: category?.name ?? '',
  parentId: category?.parentId ?? NO_PARENT,
  profileCode: category?.profileCode ?? ('' as CategoryValues['profileCode']),
})

export function CompanyCategoryDialog({
  category,
  categories,
  onClose,
  onCloseAutoFocus,
}: {
  /** Absent for a new one. */
  category?: Category
  /** Own and global, both levels. */
  categories: Category[]
  onClose: () => void
  onCloseAutoFocus: (event: Event) => void
}) {
  /** The record the form was built from; a reload after a version conflict replaces it. */
  const [stored, setStored] = useState(category)
  const profiles = useReferenceProfilesQuery()
  const create = useCreateCategoryMutation()
  const update = useUpdateCategoryMutation()
  const submit = useCreateSubmit(create.mutate)
  const fetchCategory = useFetchCategory()
  const form = useForm<CategoryValues>({ resolver: zodResolver(categorySchema), mode: 'onTouched', defaultValues: toValues(category) })
  const { errors } = form.formState
  const parentId = useWatch({ control: form.control, name: 'parentId' })
  const pending = create.isPending || update.isPending
  const setRefused = useRefusedFocus(form.setFocus, pending)
  const error = create.error ?? update.error
  const failure = error ? problemOf(error) : undefined

  const hasChildren = categories.some((item) => stored && item.parentId === stored.id)
  const parents = categories.filter((item) => !item.parentId && item.id !== stored?.id)
  const parent = categories.find((item) => item.id === parentId)
  // A saved sub-category keeps its own profile until it moves: the parent's profile may have changed since.
  const inheritedCode = parent && (stored?.parentId === parent.id ? stored.profileCode : parent.profileCode)
  const profileName = (code: string) => profiles.data?.items.find((item) => item.code === code)?.name ?? code

  const onSubmit = form.handleSubmit((values) => {
    setRefused(undefined)
    // Without `parentId` the category is (or moves to) the top level.
    const body: CategoryWrite = {
      name: values.name,
      profileCode: inheritedCode ?? values.profileCode,
      ...(values.parentId !== NO_PARENT && { parentId: values.parentId }),
    }
    const saved = () => {
      toast.success(category ? 'Category saved.' : 'Category created.')
      onClose()
    }
    const refused = (problem: AppProblem) => {
      if (problem.code === 'category-name-taken') {
        form.setError('name', { type: 'server', message: 'Another category at this level already has this name.' })
        setRefused('name')
      } else applyFieldErrors(form, problem)
    }
    if (stored) {
      update.mutate({ categoryId: stored.id, body: { ...body, version: stored.version ?? 0 } }, { onSuccess: saved, onError: (cause) => refused(problemOf(cause)) })
    } else submit(body, saved, refused)
  })

  const reload = async () => {
    if (!stored) return
    const latest = await fetchCategory(stored.id).catch(() => undefined)
    if (!latest) return
    setStored(latest)
    form.reset(toValues(latest))
    update.reset()
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>{category ? 'Edit category' : 'New category'}</DialogTitle>
          <DialogDescription>Categories have two levels: a category and its sub-categories.</DialogDescription>
        </DialogHeader>
        <form noValidate onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid gap-4">
          {failure && failure.code !== 'category-name-taken' && <SaveProblem problem={failure} onReload={() => void reload()} />}
          <FormField label="Name" required error={errors.name?.message}>
            {(control) => <Input {...control} {...form.register('name')} maxLength={80} autoComplete="off" disabled={pending} />}
          </FormField>
          <Controller
            control={form.control}
            name="parentId"
            render={({ field }) => (
              <FormField label="Parent category" hint={hasChildren ? 'It has sub-categories, so it stays at the top level.' : 'Optional.'} error={errors.parentId?.message}>
                {(control) => (
                  <Select
                    value={field.value}
                    disabled={pending || hasChildren}
                    onValueChange={(next) => {
                      field.onChange(next)
                      const chosen = categories.find((item) => item.id === next)
                      if (chosen) form.setValue('profileCode', chosen.profileCode, { shouldDirty: true, shouldValidate: form.formState.isSubmitted })
                    }}
                  >
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value={NO_PARENT}>None (top level)</SelectItem>
                      {parents.map((item) => (
                        <SelectItem key={item.id} value={item.id}>
                          {item.name}
                          {item.isGlobal && ' (global)'}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              </FormField>
            )}
          />
          {profiles.isPending && <LoadingRows label="Loading compliance profiles" />}
          {profiles.isError && !profiles.data && (
            <ErrorWithRetry message={`The compliance profiles could not be loaded. ${writeMessage(problemOf(profiles.error))}`} onRetry={() => void profiles.refetch()} />
          )}
          {profiles.data &&
            (parent ? (
              <FormField key="inherited" label="Compliance profile" hint={inheritedCode === parent.profileCode ? 'Inherited from the parent category.' : "Kept as saved; the parent category now has another profile."}>
                {(control) => <Input {...control} readOnly value={profileName(inheritedCode ?? parent.profileCode)} />}
              </FormField>
            ) : (
              <Controller
                key="chosen"
                control={form.control}
                name="profileCode"
                render={({ field }) => (
                  <FormField label="Compliance profile" required error={errors.profileCode?.message}>
                    {(control) => (
                      <Select value={field.value} onValueChange={field.onChange} disabled={pending}>
                        <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                          <SelectValue placeholder="Choose a profile" />
                        </SelectTrigger>
                        <SelectContent>
                          {profiles.data.items.map((item) => (
                            <SelectItem key={item.code} value={item.code}>
                              {item.name}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    )}
                  </FormField>
                )}
              />
            ))}
          <DialogFooter>
            <Button type="submit" disabled={pending}>
              {category ? 'Save category' : 'Create category'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
