// A labelled select of a React Hook Form form.
import { Controller, type FieldValues, type Path, type UseFormReturn } from 'react-hook-form'
import { FormField } from '@/shared/ui/form'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'

export function ChoiceField<T extends FieldValues>({
  form,
  name,
  label,
  required,
  options,
  placeholder,
  hint,
  error,
  disabled,
}: {
  form: UseFormReturn<T>
  name: Path<T>
  label: string
  required?: boolean
  options: [string, string][]
  placeholder?: string
  hint?: string
  error?: string
  disabled?: boolean
}) {
  return (
    <Controller
      control={form.control}
      name={name}
      render={({ field }) => (
        <FormField label={label} required={required} hint={hint} error={error}>
          {(control) => (
            <Select value={(field.value as string) || undefined} onValueChange={field.onChange} disabled={disabled}>
              <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                <SelectValue placeholder={placeholder} />
              </SelectTrigger>
              <SelectContent>
                {options.map(([value, text]) => (
                  <SelectItem key={value} value={value}>
                    {text}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          )}
        </FormField>
      )}
    />
  )
}
