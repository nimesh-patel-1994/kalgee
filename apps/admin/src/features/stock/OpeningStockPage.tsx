// UI-046: opening stock of one item, as 1 to 50 new batches (finished goods) or lots (others).
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useState } from 'react'
import { useFieldArray, useForm, type Path } from 'react-hook-form'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { toast } from 'sonner'
import type { AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { TextLink } from '@/shared/ui/text-link'
import { UnsavedGuard } from '@/shared/unsaved-guard'
import { useOpeningStockMutation, useStockItemQuery, useSupplierChoices, type StockItemDetail } from './api'
import { LineFields } from './LineFields'
import { emptyLine, MAX_LINES, openingSchema, toHoldingInput, type HoldingKind, type OpeningValues } from './values'

/** `lines[0].quantity` of a server field error as the form path `lines.0.quantity`. */
const formPath = (path: string) => path.replace(/\[(\d+)\]/g, '.$1') as Path<OpeningValues>

function OpeningStockForm({ item }: { item: StockItemDetail }) {
  const navigate = useNavigate()
  const kind: HoldingKind = item.holdingKind ?? 'lot'
  const unit = { code: item.unitCode ?? '', decimals: item.unitDecimals ?? 0 }
  const opening = useOpeningStockMutation()
  const submit = useCreateSubmit(opening.mutate)
  const suppliers = useSupplierChoices(kind)
  const [failure, setFailure] = useState<AppProblem>()
  const [leaveTo, setLeaveTo] = useState<string>()
  const form = useForm<OpeningValues>({ resolver: zodResolver(openingSchema(kind, unit)), mode: 'onTouched', defaultValues: { lines: [emptyLine()] } })
  const lines = useFieldArray({ control: form.control, name: 'lines' })
  const { errors, isDirty } = form.formState
  const pending = opening.isPending
  const disabled = pending || Boolean(leaveTo)
  const detailPath = `/stock/${item.id}`
  const holding = kind === 'batch' ? 'batch' : 'lot'

  useEffect(() => {
    if (leaveTo) void navigate(leaveTo)
  }, [leaveTo, navigate])

  const onSubmit = form.handleSubmit((values) => {
    setFailure(undefined)
    const body = { stockItemId: item.id, lines: values.lines.map((line) => toHoldingInput(line, kind)) }
    submit(
      body,
      (result) => {
        toast.success(`Opening stock saved. On hand: ${formatQuantity(result.onHandQty)} ${unit.code}.`)
        setLeaveTo(detailPath)
      },
      (problem) => {
        const fields = Object.entries(problem.fieldErrors)
        for (const [path, messages] of fields) form.setError(formPath(path), { type: 'server', message: messages.join(' ') })
        if (fields.length === 0) setFailure(problem)
      },
    )
  })

  return (
    <form noValidate aria-label="Opening stock" onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid max-w-5xl gap-6">
      <p className="text-muted-foreground">
        {item.name}: on hand {formatQuantity(item.onHandQty ?? 0)} {unit.code}. Each line becomes a new {holding}.
      </p>
      {failure?.code === 'opening-stock-closed' ? (
        <FormError>
          Opening stock is closed for this item; <TextLink to={detailPath}>use an adjustment</TextLink>.
        </FormError>
      ) : (
        failure && <FormError>{writeMessage(failure)}</FormError>
      )}
      {lines.fields.map((line, index) => (
        <fieldset key={line.id} className="grid gap-3 rounded-lg border p-4" disabled={disabled}>
          <legend className="px-1 font-medium">Line {index + 1}</legend>
          <LineFields
            form={form}
            name={(field) => `lines.${index}.${field}`}
            errors={errors.lines?.[index]}
            kind={kind}
            unitCode={unit.code}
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
        <Button type="button" variant="outline" disabled={disabled || lines.fields.length >= MAX_LINES} onClick={() => lines.append(emptyLine())}>
          Add line
        </Button>
        {lines.fields.length >= MAX_LINES && <p className="self-center text-sm text-muted-foreground">At most {MAX_LINES} lines at a time.</p>}
      </div>
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="lg" disabled={disabled}>
          {pending ? 'Saving…' : 'Save opening stock'}
        </Button>
        <Button asChild variant="outline" size="lg">
          <Link to={detailPath}>Cancel</Link>
        </Button>
      </div>
      <UnsavedGuard when={isDirty && !leaveTo} />
    </form>
  )
}

export default function OpeningStockPage() {
  const stockItemId = useSearchParams()[0].get('stockItemId') ?? undefined
  const item = useStockItemQuery(stockItemId)
  const title = item.data ? `Opening stock: ${item.data.name}` : 'Opening stock'

  function content() {
    if (!stockItemId) {
      return (
        <p className="text-muted-foreground">
          Choose an item on <TextLink to="/stock">Stock on hand</TextLink> first.
        </p>
      )
    }
    if (item.isPending) return <LoadingRows label="Loading item" />
    if (!item.data) return <ErrorWithRetry message={`The item could not be loaded. ${writeMessage(problemOf(item.error))}`} onRetry={() => void item.refetch()} />
    return <OpeningStockForm key={item.data.id} item={item.data} />
  }

  return (
    <>
      <PageHeader
        title={title}
        crumbs={[{ label: 'Home', to: '/' }, { label: 'Stock on hand', to: '/stock' }, ...(item.data ? [{ label: item.data.name ?? 'Item', to: `/stock/${item.data.id}` }] : []), { label: 'Opening stock' }]}
      />
      {content()}
    </>
  )
}
