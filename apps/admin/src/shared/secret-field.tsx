// UI-033, UI-034 / SEC-UI-008: a write-only secret. A saved value shows only its last characters until "Replace" is
// chosen; the input is never filled from the server.
import { useId } from 'react'
import type { UseFormRegisterReturn } from 'react-hook-form'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'

export function SecretField({
  label,
  rule,
  saved,
  replacing,
  onReplace,
  onKeep,
  disabled,
  error,
  field,
  maxLength,
  numeric,
}: {
  label: string
  /** The format of the value, added to the hint. */
  rule?: string
  saved: { configured: boolean; last4?: string | null }
  replacing: boolean
  onReplace: () => void
  /** Gives up the replacement: the caller empties the field. */
  onKeep: () => void
  disabled?: boolean
  error?: string
  field: UseFormRegisterReturn
  maxLength?: number
  numeric?: boolean
}) {
  const replaceId = useId()
  if (saved.configured && !replacing) {
    return (
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-md border p-3">
        <div>
          <p className="font-medium">{label}</p>
          <p className="text-sm text-muted-foreground">{saved.last4 ? `Saved, ends in ${saved.last4}` : 'Saved'}</p>
        </div>
        <Button id={replaceId} type="button" variant="outline" aria-label={`Replace ${label}`} disabled={disabled} onClick={onReplace}>
          Replace
        </Button>
      </div>
    )
  }
  return (
    <div className="flex flex-wrap items-start gap-3">
      <FormField className="min-w-0 flex-1" label={label} hint={[saved.configured ? 'Replaces the saved value.' : 'Not saved yet. It cannot be read back after saving.', rule].filter(Boolean).join(' ')} error={error}>
        {(control) => <Input {...control} {...field} type="password" autoComplete="off" inputMode={numeric ? 'numeric' : undefined} maxLength={maxLength} disabled={disabled} />}
      </FormField>
      {saved.configured && (
        <Button
          type="button"
          variant="ghost"
          className="mt-6"
          aria-label={`Keep saved value of ${label}`}
          disabled={disabled}
          onClick={() => {
            onKeep()
            // After the saved value is shown again.
            requestAnimationFrame(() => document.getElementById(replaceId)?.focus())
          }}
        >
          Keep saved value
        </Button>
      )}
    </div>
  )
}
