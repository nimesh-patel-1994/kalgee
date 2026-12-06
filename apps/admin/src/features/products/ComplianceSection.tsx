// UI-045: the compliance fields of the category's profile (REQ-083). The profile decides the fields and which are required.
import { Controller, type Control, type FieldErrors, type UseFormRegister } from 'react-hook-form'
import { Link } from 'react-router'
import { FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Textarea } from '@/shared/ui/textarea'
import { MAX_LONG_TEXT, MAX_TEXT, type ComplianceField, type ProductValues } from './values'

/** The Legal Metrology fields of the seeded profiles; the contract carries no group, so the screen groups by code. */
const LEGAL_METROLOGY = new Set(['manufacturer', 'genericName', 'netQuantity', 'consumerCare', 'countryOfOrigin'])

export function ComplianceSection({
  profileCode,
  fields,
  control,
  register,
  errors,
  disabled,
  fssaiMissing,
  canSetLicence,
}: {
  /** Undefined until a category is chosen. */
  profileCode: 'food' | 'packaged' | 'other' | undefined
  fields: ComplianceField[]
  control: Control<ProductValues>
  register: UseFormRegister<ProductValues>
  errors: FieldErrors<ProductValues>
  disabled: boolean
  /** Food without the company's FSSAI licence number. */
  fssaiMissing: boolean
  canSetLicence: boolean
}) {
  const groups = [
    { title: 'Legal Metrology', fields: fields.filter((field) => LEGAL_METROLOGY.has(field.code)) },
    { title: 'Food safety (FSSAI)', fields: fields.filter((field) => !LEGAL_METROLOGY.has(field.code)) },
  ].filter((group) => group.fields.length > 0)

  function input(field: ComplianceField) {
    const name = `compliance.${field.code}` as const
    const error = errors.compliance?.[field.code]?.message
    return (
      <FormField key={field.code} label={field.label} required={field.required} error={error} className={field.type === 'long-text' ? 'lg:col-span-2' : undefined}>
        {(props) => {
          if (field.type === 'choice') {
            return (
              <Controller
                control={control}
                name={name}
                render={({ field: bound }) => (
                  <Select value={bound.value ?? ''} onValueChange={bound.onChange} disabled={disabled}>
                    <SelectTrigger {...props} ref={bound.ref} onBlur={bound.onBlur} className="w-full">
                      <SelectValue placeholder="Choose" />
                    </SelectTrigger>
                    <SelectContent>
                      {(field.choices ?? []).map((choice) => (
                        <SelectItem key={choice} value={choice}>
                          {choice}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              />
            )
          }
          return field.type === 'long-text' ? (
            <Textarea {...props} {...register(name)} disabled={disabled} rows={3} maxLength={MAX_LONG_TEXT} />
          ) : (
            <Input {...props} {...register(name)} disabled={disabled} maxLength={MAX_TEXT} autoComplete="off" />
          )
        }}
      </FormField>
    )
  }

  return (
    <section aria-labelledby="product-compliance" className="grid gap-4">
      <h2 id="product-compliance" className="text-lg font-semibold">
        Compliance
      </h2>
      {profileCode === undefined && <p className="text-sm text-muted-foreground">Choose a category to see the compliance fields it needs.</p>}
      {profileCode !== undefined && fields.length === 0 && <p className="text-sm text-muted-foreground">No compliance fields for this category.</p>}
      {profileCode === 'food' && fssaiMissing && (
        <FormNotice>
          <span className="font-medium">FSSAI licence number not set.</span> You can save this product, but food needs the company's licence number on its labels.{' '}
          {canSetLicence ? (
            <Link to="/settings/company" className="underline underline-offset-4">
              Add it in the company settings
            </Link>
          ) : (
            'Ask the Company Admin to add it.'
          )}
        </FormNotice>
      )}
      {groups.map((group) => (
        <fieldset key={group.title} className="grid gap-4 rounded-lg border p-4">
          <legend className="px-1 text-sm font-medium">{group.title}</legend>
          <div className="grid items-start gap-4 lg:grid-cols-2">{group.fields.map(input)}</div>
        </fieldset>
      ))}
    </section>
  )
}
