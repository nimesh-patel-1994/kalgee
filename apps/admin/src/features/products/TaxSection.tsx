// UI-045: HSN, tax type and the product's rates. A taxable product follows the company default unless it carries its own rate.
import { useId } from 'react'
import { Controller, useWatch, type Control, type FieldErrors, type UseFormRegister } from 'react-hook-form'
import { usePermission } from '@/features/access/permissions'
import { splitOf } from '@/features/tax/tax-values'
import { useHsnCodesQuery, type TaxRate } from '@/features/tax/api'
import { FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Switch } from '@/shared/ui/switch'
import { useDebounced } from '@/shared/use-debounced'
import type { ProductDefaults } from './api'
import { TAX_TYPES, type ProductValues } from './values'

export function TaxSection({
  control,
  register,
  errors,
  defaults,
  rates,
  ratesNote,
  disabled,
  required,
}: {
  control: Control<ProductValues>
  register: UseFormRegister<ProductValues>
  errors: FieldErrors<ProductValues>
  defaults: ProductDefaults
  /** The tax master's rates; undefined while they are not available. */
  rates: TaxRate[] | undefined
  /** Why the rates are not available. */
  ratesNote?: string
  disabled: boolean
  required: boolean
}) {
  const switchId = useId()
  const listId = useId()
  const [hsnCode, taxType, taxOnDefault, rate] = useWatch({ control, name: ['hsnCode', 'taxType', 'taxOnDefault', 'rate'] })
  const lookup = useDebounced(hsnCode.trim())
  const canLookup = usePermission('tax', 'view')
  const hits = useHsnCodesQuery({ page: 1, pageSize: 10, q: lookup }, canLookup && lookup.length >= 2)
  const match = hits.data?.items.find((item) => item.code === lookup)
  const chosen = rates?.find((entry) => String(entry.ratePercent) === rate)
  const shown = taxOnDefault ? defaults.defaultRates : chosen && splitOf(chosen)
  const part = (label: string, value: number | undefined) => (
    <FormField label={label}>{(control) => <Input {...control} readOnly value={value ?? ''} />}</FormField>
  )

  return (
    <section aria-labelledby="product-tax" className="grid gap-4">
      <h2 id="product-tax" className="text-lg font-semibold">
        Tax
      </h2>
      <div className="grid items-start gap-4 lg:grid-cols-2">
        <FormField label="HSN code" required={required} hint={match?.description ?? 'Four to eight digits.'} error={errors.hsnCode?.message}>
          {(props) => (
            <>
              <Input {...props} {...register('hsnCode')} list={listId} disabled={disabled} inputMode="numeric" maxLength={8} autoComplete="off" />
              <datalist id={listId}>
                {(hits.data?.items ?? []).map((item) => (
                  <option key={item.code} value={item.code}>
                    {item.description}
                  </option>
                ))}
              </datalist>
            </>
          )}
        </FormField>
        <Controller
          control={control}
          name="taxType"
          render={({ field }) => (
            <FormField label="Tax type" required={required}>
              {(props) => (
                <Select value={field.value} onValueChange={field.onChange} disabled={disabled}>
                  <SelectTrigger {...props} ref={field.ref} onBlur={field.onBlur} className="w-full">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {TAX_TYPES.map(([value, label]) => (
                      <SelectItem key={value} value={value}>
                        {label}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              )}
            </FormField>
          )}
        />
      </div>
      {taxType !== 'taxable' ? (
        <p className="text-sm text-muted-foreground">No tax is charged on this product, so it has no rates.</p>
      ) : (
        <>
          {!defaults.taxDefaultsConfigured && (
            <FormNotice>
              <span className="font-medium">Tax defaults not set.</span> Choose a rate for this product, or ask the Company Admin to set the company default.
            </FormNotice>
          )}
          <Controller
            control={control}
            name="taxOnDefault"
            render={({ field }) => (
              <div className="flex flex-wrap items-center gap-3">
                <Switch
                  id={switchId}
                  ref={field.ref}
                  checked={field.value}
                  onCheckedChange={field.onChange}
                  onBlur={field.onBlur}
                  disabled={disabled || !defaults.taxDefaultsConfigured}
                />
                <Label htmlFor={switchId}>Use company default</Label>
                <span className="text-sm text-muted-foreground">The product follows the company's default rate when it changes.</span>
              </div>
            )}
          />
          {!taxOnDefault && (
            <Controller
              control={control}
              name="rate"
              render={({ field }) => (
                <FormField label="Tax rate" required={required} hint={ratesNote} error={errors.rate?.message} className="max-w-sm">
                  {(props) => (
                    <Select value={field.value} onValueChange={field.onChange} disabled={disabled || !rates}>
                      <SelectTrigger {...props} ref={field.ref} onBlur={field.onBlur} className="w-full">
                        <SelectValue placeholder={rates ? 'Choose a rate' : 'Rates not available'} />
                      </SelectTrigger>
                      <SelectContent>
                        {(rates ?? []).map((entry) => (
                          <SelectItem key={entry.id} value={String(entry.ratePercent)}>
                            {entry.name}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  )}
                </FormField>
              )}
            />
          )}
          <div className="grid items-start gap-4 sm:grid-cols-3">
            {part('CGST (%)', shown?.cgstRate)}
            {part('SGST (%)', shown?.sgstRate)}
            {part('IGST (%)', shown?.igstRate)}
          </div>
        </>
      )}
    </section>
  )
}
