// UI-051: create or change a packing item.
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import type { z } from 'zod'
import type { components } from '@/api/schema'
import { useEveryUnitQuery } from '@/features/masters/api'
import { ChoiceField } from '@/shared/choice-field'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { ActiveSwitch } from './ActiveSwitch'
import { fetchPackingItem, useCreatePackingItemMutation, useUpdatePackingItemMutation, type PackingItem } from './api'
import { MasterDialog } from './MasterDialog'
import type { DialogProps } from './MasterList'
import { choices, PACKING_KINDS, packingItemSchema, toMoney, unitHint } from './schemas'
import { useMasterSave } from './use-master-save'

type Values = z.infer<typeof packingItemSchema>

const toValues = (record: PackingItem | undefined): Values => ({
  name: record?.name ?? '',
  kind: record?.kind ?? '',
  unitId: record?.unitId ?? '',
  price: record?.price == null ? '' : String(record.price),
  active: record?.active ?? true,
})

export function PackingItemDialog({ record, onClose, onCloseAutoFocus }: DialogProps<PackingItem>) {
  const create = useCreatePackingItemMutation()
  const update = useUpdatePackingItemMutation()
  const { stored, setStored, save, pending } = useMasterSave({ record, create, update })
  const units = useEveryUnitQuery()
  const form = useForm<Values>({ resolver: zodResolver(packingItemSchema), mode: 'onTouched', defaultValues: toValues(record) })
  const { errors } = form.formState
  const unitLocked = Boolean(stored?.unitLocked)

  return (
    <MasterDialog
      title={record ? 'Edit packing item' : 'New packing item'}
      description="Boxes, pouches, bottles and other packing. Its stock is kept in lots."
      submitLabel={record ? 'Save packing item' : 'Create packing item'}
      form={form}
      pending={pending}
      onClose={onClose}
      onCloseAutoFocus={onCloseAutoFocus}
      onReload={async () => {
        const latest = stored && (await fetchPackingItem(stored.id).catch(() => undefined))
        if (!latest) return
        setStored(latest)
        form.reset(toValues(latest))
      }}
      onSubmit={async (values) => {
        const problem = await save({
          name: values.name,
          kind: values.kind as components['schemas']['PackingKind'],
          unitId: values.unitId,
          price: toMoney(values.price),
          active: values.active,
        })
        if (problem) {
          return {
            problem,
            refusals: {
              'name-taken': { field: 'name', message: 'Another packing item already has this name.' },
              'unit-locked': { field: 'unitId', message: 'The unit cannot change once there is stock.' },
            },
          }
        }
        toast.success(record ? 'Packing item saved.' : 'Packing item created.')
        onClose()
      }}
    >
      <div className="grid items-start gap-4 sm:grid-cols-2">
        <FormField label="Name" required error={errors.name?.message}>
          {(control) => <Input {...control} {...form.register('name')} maxLength={200} autoComplete="off" disabled={pending} />}
        </FormField>
        <ChoiceField form={form} name="kind" label="Kind" required placeholder="Choose a kind" options={PACKING_KINDS} error={errors.kind?.message} disabled={pending} />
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
      <ActiveSwitch form={form} name="active" disabled={pending} />
    </MasterDialog>
  )
}
