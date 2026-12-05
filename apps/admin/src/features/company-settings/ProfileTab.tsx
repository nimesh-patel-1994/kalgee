// UI-033: the company profile. What the platform decides (GSTIN, PAN, currency, time zone, financial year) is text only.
import { useIsMutating } from '@tanstack/react-query'
import { Controller, type Path } from 'react-hook-form'
import { fileKeys } from '@/features/files/api'
import { PhotoField } from '@/features/files/PhotoField'
import { Details } from '@/features/platform-companies/Details'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useSaveProfileMutation, type CompanyProfile, type CompanyProfileUpdate } from './api'
import { profileSchema, type ProfileValues } from './schemas'
import { SectionShell } from './SectionShell'
import { useSectionForm } from './use-section-form'

const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December']

const toValues = (profile: CompanyProfile): ProfileValues => ({
  name: profile.name,
  logoFileId: profile.logoFileId ?? null,
  address: { ...profile.address, line2: profile.address.line2 ?? '' },
  contactEmail: profile.contactEmail,
  contactPhone: profile.contactPhone,
})

const toBody = ({ address, ...values }: ProfileValues) => ({
  ...values,
  address: { line1: address.line1, line2: address.line2 || null, city: address.city, pincode: address.pincode },
})

export function ProfileTab({ profile, refetch }: { profile: CompanyProfile; refetch: () => Promise<CompanyProfile | undefined> }) {
  const uploading = useIsMutating({ mutationKey: fileKeys.upload }) > 0
  const section = useSectionForm<CompanyProfile, ProfileValues, CompanyProfileUpdate>({
    record: profile,
    schema: profileSchema,
    toValues,
    toBody,
    mutation: useSaveProfileMutation(),
    refetch,
    saved: 'Profile saved.',
  })
  const { form, pending } = section
  const { errors, isDirty } = form.formState
  const text = (name: Path<ProfileValues>) => ({ ...form.register(name), disabled: pending })

  return (
    <div className="space-y-6">
      <section aria-label="Registration details" className="space-y-3">
        <Details
          items={[
            ['GSTIN', profile.gstin],
            ['PAN', profile.pan],
            ['State', profile.stateName],
            ['Currency', profile.currency],
            ['Time zone', profile.timezone],
            ['Financial year starts in', MONTHS[profile.fyStartMonth - 1]],
          ]}
        />
        <p className="text-sm text-muted-foreground">Changed by Kalagee support.</p>
      </section>
      <SectionShell label="Profile" section={section} dirty={isDirty} busy={uploading}>
        <Controller
          control={form.control}
          name="logoFileId"
          render={({ field }) => (
            <div className="flex flex-wrap items-start gap-3">
              <PhotoField purpose="company-logo" value={field.value} onChange={field.onChange} disabled={pending} error={errors.logoFileId?.message} />
              {field.value && (
                <Button type="button" variant="outline" disabled={pending} onClick={() => field.onChange(null)}>
                  Remove logo
                </Button>
              )}
            </div>
          )}
        />
        <div className="grid items-start gap-4 lg:grid-cols-2">
          <FormField label="Company name" required error={errors.name?.message} className="lg:col-span-2">
            {(control) => <Input {...control} {...text('name')} maxLength={200} />}
          </FormField>
          <FormField label="Address line 1" required error={errors.address?.line1?.message}>
            {(control) => <Input {...control} {...text('address.line1')} />}
          </FormField>
          <FormField label="Address line 2" hint="Optional." error={errors.address?.line2?.message}>
            {(control) => <Input {...control} {...text('address.line2')} />}
          </FormField>
          <FormField label="City" required error={errors.address?.city?.message}>
            {(control) => <Input {...control} {...text('address.city')} />}
          </FormField>
          <FormField label="Pincode" required error={errors.address?.pincode?.message}>
            {(control) => <Input {...control} {...text('address.pincode')} inputMode="numeric" maxLength={6} />}
          </FormField>
          <FormField label="Contact email" required error={errors.contactEmail?.message}>
            {(control) => <Input {...control} {...text('contactEmail')} type="email" />}
          </FormField>
          <FormField label="Contact phone" required error={errors.contactPhone?.message}>
            {(control) => <Input {...control} {...text('contactPhone')} type="tel" maxLength={16} />}
          </FormField>
        </div>
      </SectionShell>
    </div>
  )
}
