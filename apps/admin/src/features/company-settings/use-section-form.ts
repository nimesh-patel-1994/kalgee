// UI-033: one settings section saves itself: only what changed, with the record's version.
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useState } from 'react'
import { useForm, type DefaultValues, type FieldValues, type Path, type Resolver } from 'react-hook-form'
import { toast } from 'sonner'
import type { z } from 'zod'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { problemOf } from '@/features/auth/messages'

interface Options<Record_ extends { version: number }, Values extends FieldValues, Body extends { version: number }> {
  record: Record_
  schema: z.ZodType<Values, Values>
  toValues: (record: Record_) => Values
  /** The request fields of the form values; `undefined` leaves a field out. */
  toBody: (values: Values) => Omit<Body, 'version'>
  mutation: { mutateAsync: (body: Body) => Promise<Record_>; reset: () => void }
  refetch: () => Promise<Record_ | undefined>
  saved: string
  /** Write-only fields: emptied after every request, whatever its outcome (SEC-UI-008). */
  secrets?: Path<Values>[]
  onSaved?: () => void
}

export function useSectionForm<Record_ extends { version: number }, Values extends FieldValues, Body extends { version: number }>(
  options: Options<Record_, Values, Body>,
) {
  const { record, schema, toValues, toBody, mutation, refetch, saved, secrets = [], onSaved } = options
  const [problem, setProblem] = useState<AppProblem>()
  const [unchanged, setUnchanged] = useState(false)
  const [refused, setRefused] = useState<Path<Values>>()
  const form = useForm<Values>({
    resolver: zodResolver(schema) as Resolver<Values>,
    mode: 'onTouched',
    defaultValues: toValues(record) as DefaultValues<Values>,
    // A newer record updates the fields that were not touched, so a save never sends back an old value.
    values: toValues(record),
    resetOptions: { keepDirtyValues: true },
  })
  const pending = form.formState.isSubmitting

  // The fields are disabled while the request runs, so the focus moves to the first refused field when it ends.
  const { setFocus } = form
  useEffect(() => {
    if (refused && !pending) setFocus(refused)
  }, [refused, pending, setFocus])

  const onSubmit = form.handleSubmit(async (values) => {
    setProblem(undefined)
    setRefused(undefined)
    const before: Record<string, unknown> = toBody(toValues(record))
    const changed = Object.entries(toBody(values)).filter(([key, value]) => value !== undefined && JSON.stringify(value) !== JSON.stringify(before[key]))
    setUnchanged(changed.length === 0)
    if (changed.length === 0) {
      // Edits that normalise away (a trailing space, another order) go back to the saved values, so the notice shows.
      form.reset(toValues(record), { keepDirtyValues: false })
      return
    }
    try {
      const next = await mutation.mutateAsync({ ...Object.fromEntries(changed), version: record.version } as Body)
      // `keepDirtyValues` off: otherwise a typed secret would survive the reset.
      form.reset(toValues(next), { keepDirtyValues: false })
      onSaved?.()
      toast.success(saved)
    } catch (error) {
      const failure = problemOf(error)
      for (const name of secrets) form.resetField(name)
      setProblem(failure)
      applyFieldErrors(form, failure)
      setRefused(Object.keys(failure.fieldErrors)[0] as Path<Values> | undefined)
    } finally {
      mutation.reset()
    }
  })

  /** After a version conflict: the latest record replaces the form. */
  const reload = async () => {
    const latest = await refetch()
    if (!latest) return
    form.reset(toValues(latest), { keepDirtyValues: false })
    setProblem(undefined)
    onSaved?.()
  }

  return { form, onSubmit, pending, problem, unchanged, reload }
}
