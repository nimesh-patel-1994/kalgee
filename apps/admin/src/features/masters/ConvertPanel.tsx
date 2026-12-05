// UI-038: "Check a conversion": the server converts, so the check shows exactly what the system will do.
import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { Controller, useForm } from 'react-hook-form'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { formatQuantity } from '@/shared/lib/format'
import { ErrorWithRetry } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { useConvertQuery, type ConvertInput, type Unit } from './api'
import { convertSchema, type ConvertValues } from './schemas'

export function ConvertPanel({ units }: { units: Unit[] }) {
  const [asked, setAsked] = useState<ConvertInput>()
  const form = useForm<ConvertValues>({ resolver: zodResolver(convertSchema), mode: 'onTouched', defaultValues: { quantity: '', fromUnitId: '', toUnitId: '' } })
  const { errors } = form.formState
  const query = useConvertQuery(asked)

  const onSubmit = form.handleSubmit((values) => setAsked({ ...values, quantity: Number(values.quantity) }))

  const choice = (name: 'fromUnitId' | 'toUnitId', label: string) => (
    <Controller
      control={form.control}
      name={name}
      render={({ field }) => (
        <FormField label={label} required error={errors[name]?.message}>
          {(control) => (
            <Select value={field.value} onValueChange={field.onChange}>
              <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                <SelectValue placeholder="Choose a unit" />
              </SelectTrigger>
              <SelectContent>
                {units.map((unit) => (
                  <SelectItem key={unit.id} value={unit.id}>
                    {unit.name} ({unit.code})
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          )}
        </FormField>
      )}
    />
  )

  function result() {
    if (!asked) return null
    if (query.isError) {
      const failure = problemOf(query.error)
      if (failure.code === 'no-conversion') return <FormNotice>No conversion between these units</FormNotice>
      return <ErrorWithRetry message={`The conversion could not be checked. ${writeMessage(failure)}`} onRetry={() => void query.refetch()} />
    }
    if (!query.data) return <FormNotice>Converting…</FormNotice>
    const { quantity, fromUnitCode, toUnitCode, result: value, rounded } = query.data
    return (
      <FormNotice>
        {formatQuantity(quantity)} {fromUnitCode} = {formatQuantity(value)} {toUnitCode}
        {rounded && ' (rounded)'}
      </FormNotice>
    )
  }

  return (
    <section aria-labelledby="convert-title" className="space-y-3 rounded-lg border bg-card p-4">
      <h2 id="convert-title" className="text-lg font-semibold">
        Check a conversion
      </h2>
      <form noValidate onSubmit={onSubmit} className="grid items-start gap-3 sm:grid-cols-3">
        <FormField label="Quantity" required error={errors.quantity?.message}>
          {(control) => <Input {...control} {...form.register('quantity')} inputMode="decimal" maxLength={20} autoComplete="off" />}
        </FormField>
        {choice('fromUnitId', 'From unit')}
        {choice('toUnitId', 'To unit')}
        <Button type="submit" className="justify-self-start">
          Convert
        </Button>
      </form>
      {result()}
    </section>
  )
}
