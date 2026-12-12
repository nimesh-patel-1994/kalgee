// UI-049, UI-052: the "From" and "To" days of a log.
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'

export function DateRangeFields({ from, to, error, onFrom, onTo }: { from: string; to: string; error?: string; onFrom: (value: string) => void; onTo: (value: string) => void }) {
  return (
    <>
      <FormField label="From" required>
        {(control) => <Input {...control} type="date" value={from} onChange={(event) => onFrom(event.target.value)} />}
      </FormField>
      <FormField label="To" required error={error}>
        {(control) => <Input {...control} type="date" value={to} onChange={(event) => onTo(event.target.value)} />}
      </FormField>
    </>
  )
}
