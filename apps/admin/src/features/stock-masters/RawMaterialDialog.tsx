// UI-050: create or change a raw material.
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import type { z } from 'zod'
import { usePermission } from '@/features/access/permissions'
import { useCategoriesQuery, useEveryUnitQuery, useSuppliersQuery } from '@/features/masters/api'
import { ChoiceField } from '@/shared/choice-field'
import { MAX_PAGE_SIZE } from '@/shared/paging'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { ActiveSwitch } from './ActiveSwitch'
import { fetchRawMaterial, useCreateRawMaterialMutation, useUpdateRawMaterialMutation, type RawMaterial } from './api'
import { MasterDialog } from './MasterDialog'
import type { DialogProps } from './MasterList'
import { choices, NONE, rawMaterialSchema, toId, toMoney, unitHint } from './schemas'
import { useMasterSave } from './use-master-save'

type Values = z.infer<typeof rawMaterialSchema>

const toValues = (record: RawMaterial | undefined): Values => ({
  code: record?.code ?? '',
  name: record?.name ?? '',
  unitId: record?.unitId ?? '',
  categoryId: record?.categoryId ?? NONE,
  defaultSupplierId: record?.defaultSupplierId ?? NONE,
  price: record?.standardPrice == null ? '' : String(record.standardPrice),
  active: record?.active ?? true,
})

export function RawMaterialDialog({ record, onClose, onCloseAutoFocus }: DialogProps<RawMaterial>) {
  const create = useCreateRawMaterialMutation()
  const update = useUpdateRawMaterialMutation()
  const { stored, setStored, save, pending } = useMasterSave({ record, create, update })
  const units = useEveryUnitQuery()
  const categories = useCategoriesQuery('own')
  // shortcut(UI-050): the first 100 active suppliers are offered; upgrade to a searchable picker when a company has more.
  const suppliers = useSuppliersQuery({ page: 1, pageSize: MAX_PAGE_SIZE, active: true }, usePermission('suppliers', 'view'))
  const form = useForm<Values>({ resolver: zodResolver(rawMaterialSchema), mode: 'onTouched', defaultValues: toValues(record) })
  const { errors } = form.formState
  const unitLocked = Boolean(stored?.unitLocked)

  return (
    <MasterDialog
      title={record ? 'Edit raw material' : 'New raw material'}
      description="What goes into your products. Its stock is kept in lots."
      submitLabel={record ? 'Save raw material' : 'Create raw material'}
      form={form}
      pending={pending}
      onClose={onClose}
      onCloseAutoFocus={onCloseAutoFocus}
      onReload={async () => {
        const latest = stored && (await fetchRawMaterial(stored.id).catch(() => undefined))
        if (!latest) return
        setStored(latest)
        form.reset(toValues(latest))
      }}
      onSubmit={async (values) => {
        const problem = await save({
          code: values.code,
          name: values.name,
          unitId: values.unitId,
          categoryId: toId(values.categoryId),
          defaultSupplierId: toId(values.defaultSupplierId),
          standardPrice: toMoney(values.price),
          active: values.active,
        })
        if (problem) {
          return {
            problem,
            refusals: {
              'code-taken': { field: 'code', message: 'Another raw material already uses this code.' },
              'unit-locked': { field: 'unitId', message: 'The unit cannot change once there is stock.' },
            },
          }
        }
        toast.success(record ? 'Raw material saved.' : 'Raw material created.')
        onClose()
      }}
    >
      <div className="grid items-start gap-4 sm:grid-cols-2">
        <FormField label="Code" required error={errors.code?.message}>
          {(control) => <Input {...control} {...form.register('code')} maxLength={30} autoComplete="off" disabled={pending} />}
        </FormField>
        <FormField label="Name" required error={errors.name?.message}>
          {(control) => <Input {...control} {...form.register('name')} maxLength={200} autoComplete="off" disabled={pending} />}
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
        <ChoiceField
          form={form}
          name="categoryId"
          label="Category"
          options={[
            [NONE, 'No category'],
            ...choices(categories.data, (category) => category.name, stored?.categoryId ? [stored.categoryId, stored.categoryName ?? ''] : undefined),
          ]}
          disabled={pending}
        />
        <ChoiceField
          form={form}
          name="defaultSupplierId"
          label="Default supplier"
          options={[
            [NONE, 'No supplier'],
            ...choices(suppliers.data?.items, (supplier) => supplier.name, stored?.defaultSupplierId ? [stored.defaultSupplierId, stored.defaultSupplierName ?? ''] : undefined),
          ]}
          disabled={pending}
        />
        <FormField label="Standard price (₹)" hint="Filled in as the unit cost of a stock-in." error={errors.price?.message}>
          {(control) => <Input {...control} {...form.register('price')} inputMode="decimal" maxLength={11} autoComplete="off" disabled={pending} />}
        </FormField>
      </div>
      <ActiveSwitch form={form} name="active" disabled={pending} />
    </MasterDialog>
  )
}
