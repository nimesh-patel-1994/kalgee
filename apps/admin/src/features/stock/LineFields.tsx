// UI-046, UI-047, UI-050: the fields of one new batch (finished goods) or lot (others), and the list of 1 to 50 of them.
import { Controller, useFieldArray, type FieldValues, type Path, type UseFormReturn } from 'react-hook-form'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { MAX_LINES, type HoldingKind, type LineValues, type OpeningValues } from './values'

const NONE = 'none'
type LineErrors = Partial<Record<keyof LineValues, { message?: string }>> | undefined

export function LineList({
  form,
  newLine,
  kind,
  unitCode,
  disabled,
  suppliers,
}: {
  form: UseFormReturn<OpeningValues>
  newLine: () => LineValues
  kind: HoldingKind
  unitCode: string
  disabled: boolean
  suppliers: { id: string; name: string }[] | undefined
}) {
  const lines = useFieldArray({ control: form.control, name: 'lines' })
  const { errors } = form.formState
  return (
    <>
      {lines.fields.map((line, index) => (
        <fieldset key={line.id} className="grid gap-3 rounded-lg border p-4" disabled={disabled}>
          <legend className="px-1 font-medium">Line {index + 1}</legend>
          <LineFields
            form={form}
            name={(field) => `lines.${index}.${field}`}
            errors={errors.lines?.[index]}
            kind={kind}
            unitCode={unitCode}
            disabled={disabled}
            suppliers={suppliers}
          />
          {lines.fields.length > 1 && (
            <div>
              <Button type="button" variant="outline" onClick={() => lines.remove(index)} aria-label={`Remove line ${index + 1}`}>
                Remove line
              </Button>
            </div>
          )}
        </fieldset>
      ))}
      <div className="flex flex-wrap gap-2">
        <Button type="button" variant="outline" disabled={disabled || lines.fields.length >= MAX_LINES} onClick={() => lines.append(newLine())}>
          Add line
        </Button>
        {lines.fields.length >= MAX_LINES && <p className="self-center text-sm text-muted-foreground">At most {MAX_LINES} lines at a time.</p>}
      </div>
    </>
  )
}

export function LineFields<T extends FieldValues>({
  form,
  name,
  errors,
  kind,
  unitCode,
  disabled,
  suppliers,
  withQuantity = true,
}: {
  form: UseFormReturn<T>
  /** The form path of a field of this line. */
  name: (field: keyof LineValues) => Path<T>
  errors: LineErrors
  kind: HoldingKind
  unitCode: string
  disabled: boolean
  suppliers: { id: string; name: string }[] | undefined
  /** False when the quantity is entered elsewhere (an adjustment). */
  withQuantity?: boolean
}) {
  const text = (field: keyof LineValues) => ({ ...form.register(name(field)), disabled })
  const error = (field: keyof LineValues) => errors?.[field]?.message
  const holding = kind === 'batch' ? 'Batch' : 'Lot'
  return (
    <div className="grid items-start gap-4 sm:grid-cols-2 lg:grid-cols-4">
      <FormField label={`${holding} number`} hint="Leave empty for an automatic number." error={error('number')}>
        {(control) => <Input {...control} {...text('number')} maxLength={30} autoComplete="off" />}
      </FormField>
      {withQuantity && (
        <FormField label={`Quantity (${unitCode})`} required error={error('quantity')}>
          {(control) => <Input {...control} {...text('quantity')} inputMode="decimal" maxLength={13} autoComplete="off" />}
        </FormField>
      )}
      <FormField label="Unit cost (₹)" required error={error('unitCost')}>
        {(control) => <Input {...control} {...text('unitCost')} inputMode="decimal" maxLength={13} autoComplete="off" />}
      </FormField>
      {kind === 'batch' && (
        <FormField label="Manufactured on" error={error('manufacturedOn')}>
          {(control) => <Input {...control} {...text('manufacturedOn')} type="date" />}
        </FormField>
      )}
      <FormField label="Expiry date" required={kind === 'batch'} error={error('expiryDate')}>
        {(control) => <Input {...control} {...text('expiryDate')} type="date" />}
      </FormField>
      {kind === 'batch' && (
        <>
          <FormField label="Selling price (₹)" hint="Not above the MRP." error={error('sellingPrice')}>
            {(control) => <Input {...control} {...text('sellingPrice')} inputMode="decimal" maxLength={11} autoComplete="off" />}
          </FormField>
          <FormField label="MRP (₹)" hint="Leave empty for the product's MRP." error={error('mrp')}>
            {(control) => <Input {...control} {...text('mrp')} inputMode="decimal" maxLength={11} autoComplete="off" />}
          </FormField>
        </>
      )}
      {kind === 'lot' && (
        <Controller
          control={form.control}
          name={name('supplierId')}
          render={({ field }) => (
            <FormField label="Supplier" hint={suppliers ? undefined : 'Suppliers are shown to users who may see them.'}>
              {(control) => (
                <Select key={suppliers ? 'ready' : 'none'} value={(field.value as string) || NONE} onValueChange={(value) => field.onChange(value === NONE ? '' : value)} disabled={disabled || !suppliers}>
                  <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value={NONE}>No supplier</SelectItem>
                    {(suppliers ?? []).map((supplier) => (
                      <SelectItem key={supplier.id} value={supplier.id}>
                        {supplier.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              )}
            </FormField>
          )}
        />
      )}
    </div>
  )
}
