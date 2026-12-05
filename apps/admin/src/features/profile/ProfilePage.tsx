// UI-012: own name and photo; email and mobile are managed by whoever manages the user.
import { zodResolver } from '@hookform/resolvers/zod'
import { useIsMutating } from '@tanstack/react-query'
import { Controller, useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { applyFieldErrors } from '@/api/problem'
import type { components } from '@/api/schema'
import { writeMessage } from '@/features/access/messages'
import { useMeQuery } from '@/features/auth/api'
import { problemOf } from '@/features/auth/messages'
import { fileKeys } from '@/features/files/api'
import { PhotoField } from '@/features/files/PhotoField'
import { NotificationPreferences } from '@/features/notifications/NotificationPreferences'
import { fullNameSchema } from '@/features/staff/schemas'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { TextLink } from '@/shared/ui/text-link'
import { useUpdateMeMutation } from './api'

const profileSchema = z.object({ fullName: fullNameSchema, photoFileId: z.string().nullable() })
type ProfileValues = z.infer<typeof profileSchema>
type Me = components['schemas']['Me']

const toValues = (me: Me): ProfileValues => ({ fullName: me.fullName, photoFileId: me.photoFileId ?? null })
const MANAGED = 'Ask your administrator to change these.'

function ProfileForm({ me }: { me: Me }) {
  const update = useUpdateMeMutation()
  const uploading = useIsMutating({ mutationKey: fileKeys.upload }) > 0
  const form = useForm<ProfileValues>({ resolver: zodResolver(profileSchema), mode: 'onTouched', values: toValues(me), resetOptions: { keepDirtyValues: true } })
  const { errors } = form.formState
  const pending = update.isPending

  const onSubmit = form.handleSubmit(({ fullName, photoFileId }) =>
    update.mutate(
      {
        version: me.version ?? 0,
        // Only what differs: a field left out stays as it is.
        ...(fullName !== me.fullName && { fullName }),
        ...(photoFileId !== (me.photoFileId ?? null) && { photoFileId }),
      },
      {
        onSuccess: (saved) => {
          form.reset(toValues(saved))
          toast.success('Profile saved.')
        },
        onError: (error) => applyFieldErrors(form, problemOf(error)),
      },
    ),
  )

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid max-w-md gap-4">
      {update.isError && <FormError>{writeMessage(problemOf(update.error))}</FormError>}
      <Controller
        control={form.control}
        name="photoFileId"
        render={({ field }) => <PhotoField value={field.value} onChange={field.onChange} disabled={pending} error={errors.photoFileId?.message} />}
      />
      <FormField label="Full name" required error={errors.fullName?.message}>
        {(control) => <Input {...control} {...form.register('fullName')} autoComplete="name" disabled={pending} />}
      </FormField>
      <FormField label="Email" hint={MANAGED}>
        {(control) => <Input {...control} value={me.email} readOnly />}
      </FormField>
      <FormField label="Mobile number" hint={MANAGED}>
        {(control) => <Input {...control} value={me.mobile ?? 'Not set'} readOnly />}
      </FormField>
      <Button type="submit" size="lg" disabled={pending || uploading} className="justify-self-start">
        {pending ? 'Saving…' : 'Save profile'}
      </Button>
    </form>
  )
}

export default function ProfilePage() {
  const me = useMeQuery()
  return (
    <>
      <PageHeader title="Profile" crumbs={[{ label: 'Home', to: '/' }, { label: 'Profile' }]} />
      {me.isPending && <LoadingRows label="Loading profile" />}
      {me.isError && !me.data && <ErrorWithRetry message={`Your profile could not be loaded. ${writeMessage(problemOf(me.error))}`} onRetry={() => void me.refetch()} />}
      {me.data && <ProfileForm me={me.data} />}
      {/* The Super Admin gets no notifications; during login-as this page is closed. */}
      {me.data && me.data.roleKind !== 'super_admin' && <NotificationPreferences />}
      <nav aria-label="Account security" className="mt-6 flex flex-wrap gap-4">
        <TextLink to="/profile/password">Change password</TextLink>
        <TextLink to="/profile/sessions">Active sessions</TextLink>
      </nav>
    </>
  )
}
