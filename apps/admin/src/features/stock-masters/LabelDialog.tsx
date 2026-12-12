// UI-052: create or change a label: one per product, size and language.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import type { z } from 'zod'
import { useEveryUnitQuery } from '@/features/masters/api'
import { ChoiceField } from '@/shared/choice-field'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { ActiveSwitch } from './ActiveSwitch'
import { fetchLabel, useCreateLabelMutation, useProductChoicesQuery, useUpdateLabelMutation, type Label } from './api'
import { DesignField } from './DesignFile'
import { MasterDialog } from './MasterDialog'
import type { DialogProps } from './MasterList'
import { choices, labelSchema, toMoney, unitHint } from './schemas'
import { useMasterSave } from './use-master-save'

type Values = z.infer<typeof labelSchema>

const toValues = (record: Label | undefined): Values => ({
  name: record?.name ?? '',
  productId: record?.productId ?? '',
  size: record?.size ?? '',
  language: record?.language ?? '',
  unitId: record?.unitId ?? '',
  price: record?.price == null ? '' : String(record.price),
  active: record?.active ?? true,
})

export function LabelDialog({ record, onClose, onCloseAutoFocus }: DialogProps<Label>) {
  const create = useCreateLabelMutation()
  const update = useUpdateLabelMutation()
  const { stored, setStored, save, pending } = useMasterSave({ record, create, update })
  const [design, setDesign] = useState(record?.designFile ?? null)
  const units = useEveryUnitQuery()
  const products = useProductChoicesQuery()
  const form = useForm<Values>({ resolver: zodResolver(labelSchema), mode: 'onTouched', defaultValues: toValues(record) })
  const { errors } = form.formState
  const unitLocked = Boolean(stored?.unitLocked)

  return (
    <MasterDialog
      title={record ? 'Edit label' : 'New label'}
      description="One label per product, size and language. Its stock is kept in lots."
      submitLabel={record ? 'Save label' : 'Create label'}
      form={form}
      pending={pending}
      onClose={onClose}
      onCloseAutoFocus={onCloseAutoFocus}
      onReload={async () => {
        const latest = stored && (await fetchLabel(stored.id).catch(() => undefined))
        if (!latest) return
        setStored(latest)
        setDesign(latest.designFile ?? null)
        form.reset(toValues(latest))
      }}
      onSubmit={async (values) => {
        const problem = await save({
          name: values.name,
          productId: values.productId,
          size: values.size,
          language: values.language,
          unitId: values.unitId,
          price: toMoney(values.price),
          designFileId: design?.id ?? null,
          active: values.active,
        })
        if (problem) {
          return {
            problem,
            refusals: {
              'label-exists': { message: 'A label for this product, size and language exists already.' },
              'unit-locked': { field: 'unitId', message: 'The unit cannot change once there is stock.' },
            },
          }
        }
        toast.success(record ? 'Label saved.' : 'Label created.')
        onClose()
      }}
    >
      <div className="grid items-start gap-4 sm:grid-cols-2">
        <FormField label="Name" required error={errors.name?.message}>
          {(control) => <Input {...control} {...form.register('name')} maxLength={200} autoComplete="off" disabled={pending} />}
        </FormField>
        <ChoiceField
          form={form}
          name="productId"
          label="Product"
          required
          placeholder="Choose a product"
          options={choices(
            products.data?.map(({ id, name }) => ({ id, name: name ?? '' })),
            (product) => product.name,
            stored && [stored.productId, stored.productName],
          )}
          hint={products.isError ? 'The products could not be loaded.' : undefined}
          error={errors.productId?.message}
          disabled={pending}
        />
        <FormField label="Size" required hint="For example 50 x 25 mm." error={errors.size?.message}>
          {(control) => <Input {...control} {...form.register('size')} maxLength={40} autoComplete="off" disabled={pending} />}
        </FormField>
        <FormField label="Language" required error={errors.language?.message}>
          {(control) => <Input {...control} {...form.register('language')} maxLength={30} autoComplete="off" disabled={pending} />}
        </FormField>
        <ChoiceField
          form={form}
          name="unitId"
          label="Unit"
          required
          placeholder="Choose a unit"
          options={choices(units.data, (unit) => `${unit.name} (${unit.code})`, stored && [stored.unitId, stored.unitCode])}
          hint={unitHint(unitLocked, units.isError)}
          error={errors.unitId?.message}
          disabled={pending || unitLocked}
        />
        <FormField label="Price (₹)" hint="Filled in as the unit cost of a stock-in." error={errors.price?.message}>
          {(control) => <Input {...control} {...form.register('price')} inputMode="decimal" maxLength={11} autoComplete="off" disabled={pending} />}
        </FormField>
      </div>
      <DesignField value={design} onChange={setDesign} disabled={pending} />
      <ActiveSwitch form={form} name="active" disabled={pending} />
    </MasterDialog>
  )
}
