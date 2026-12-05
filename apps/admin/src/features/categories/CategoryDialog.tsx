// UI-028: create or change a global category; the fields of the chosen compliance profile are shown, not edited.
import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { useCreateCategoryMutation, useProfilesQuery, useUpdateCategoryMutation, type Category, type CategoryWrite, type ComplianceProfile } from './api'

const TOP = 'none'
const schema = z.object({
  name: z.string().trim().min(1, 'Enter a name.').max(80, 'Use at most 80 characters.'),
  parentId: z.string(),
  profileCode: z.enum(['food', 'packaged', 'other'], 'Choose a compliance profile.'),
})
type Values = z.infer<typeof schema>

const TYPES = { text: 'Text', 'long-text': 'Long text', choice: 'Choice' } as const

function ProfileFields({ profile }: { profile: ComplianceProfile }) {
  return (
    <section aria-label="Profile fields" className="space-y-1 rounded-md border bg-muted p-3 text-sm">
      <p className="font-medium">Products in this category ask for:</p>
      {profile.fields.length === 0 ? (
        <p>No extra fields.</p>
      ) : (
        <ul className="list-disc space-y-1 pl-5">
          {profile.fields.map((field) => (
            <li key={field.code}>
              {field.label} ({TYPES[field.type]}, {field.required ? 'required' : 'optional'})
              {field.type === 'choice' && field.choices && `: ${field.choices.join(', ')}`}
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

/** The server's refusals that belong to one field. */
const FIELD_OF: Record<string, keyof Values> = { 'category-name-taken': 'name', 'invalid-parent': 'parentId' }

export function CategoryDialog({
  category,
  categories,
  onClose,
  onCloseAutoFocus,
}: {
  /** Absent for a new one. */
  category?: Category
  categories: Category[]
  onClose: () => void
  onCloseAutoFocus: (event: Event) => void
}) {
  const profiles = useProfilesQuery()
  const create = useCreateCategoryMutation()
  const update = useUpdateCategoryMutation()
  const submit = useCreateSubmit(create.mutate)
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    mode: 'onTouched',
    defaultValues: { name: '', parentId: TOP, profileCode: '' as Values['profileCode'] },
    // A re-read (after a 409) updates untouched fields and keeps what the user typed.
    values: category && { name: category.name, parentId: category.parentId ?? TOP, profileCode: category.profileCode },
    resetOptions: { keepDirtyValues: true },
  })
  const { errors } = form.formState
  const profileCode = useWatch({ control: form.control, name: 'profileCode' })
  const profile = profiles.data?.items.find((item) => item.code === profileCode)
  const pending = create.isPending || update.isPending
  const error = create.error ?? update.error
  const hasChildren = categories.some((item) => category && item.parentId === category.id)
  const parents = categories.filter((item) => !item.parentId && item.id !== category?.id)

  const onSubmit = form.handleSubmit((values) => {
    // Without `parentId` the category is (or moves to) the top level.
    const body: CategoryWrite = { name: values.name, profileCode: values.profileCode, ...(values.parentId !== TOP && { parentId: values.parentId }) }
    const saved = () => {
      toast.success(category ? 'Category saved.' : 'Category created.')
      onClose()
    }
    const refused = (problem: AppProblem) => {
      const field = FIELD_OF[problem.code]
      if (field) form.setError(field, { type: 'server', message: writeMessage(problem) })
      else applyFieldErrors(form, problem)
    }
    if (category) {
      update.mutate({ id: category.id, body: { ...body, version: category.version } }, { onSuccess: saved, onError: (failure) => refused(problemOf(failure)) })
    } else submit(body, saved, refused)
  })

  const failure = error ? problemOf(error) : undefined

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>{category ? 'Edit category' : 'New category'}</DialogTitle>
          <DialogDescription>Global categories have two levels and are offered to every company.</DialogDescription>
        </DialogHeader>
        <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid gap-4">
          {failure && !FIELD_OF[failure.code] && <FormError>{writeMessage(failure)}</FormError>}
          <FormField label="Name" required error={errors.name?.message}>
            {(control) => <Input {...control} {...form.register('name')} maxLength={80} autoComplete="off" disabled={pending} />}
          </FormField>
          <Controller
            control={form.control}
            name="parentId"
            render={({ field }) => (
              <FormField label="Parent category" hint={hasChildren ? 'It has sub-categories, so it stays at the top level.' : undefined} error={errors.parentId?.message}>
                {(control) => (
                  <Select value={field.value} onValueChange={field.onChange} disabled={pending || hasChildren}>
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value={TOP}>None (top level)</SelectItem>
                      {parents.map((item) => (
                        <SelectItem key={item.id} value={item.id}>
                          {item.name}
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
          {profiles.data && (
            <Controller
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
          )}
          {profile && <ProfileFields profile={profile} />}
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
