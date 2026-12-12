import { useId } from 'react'
import { Controller, type FieldValues, type Path, type UseFormReturn } from 'react-hook-form'
import { Label } from '@/shared/ui/label'
import { Switch } from '@/shared/ui/switch'

export function ActiveSwitch<T extends FieldValues>({ form, name, disabled }: { form: UseFormReturn<T>; name: Path<T>; disabled?: boolean }) {
  const id = useId()
  return (
    <Controller
      control={form.control}
      name={name}
      render={({ field }) => (
        <div className="flex items-center gap-3">
          <Switch id={id} checked={Boolean(field.value)} onCheckedChange={field.onChange} disabled={disabled} />
          <Label htmlFor={id}>Active</Label>
        </div>
      )}
    />
  )
}
