// UI-064: put chosen products back on the company default rate (OQ-21). Company Admin only; the server decides.
import { useId, useState } from 'react'
import { toast } from 'sonner'
import type { AppProblem } from '@/api/problem'
import { useIdempotencyKey } from '@/api/idempotency'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { useApplyDefaultMutation, usePickerProductsQuery } from '@/features/products/api'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { Checkbox } from '@/shared/ui/checkbox'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle, DialogTrigger } from '@/shared/ui/dialog'
import { FormError, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { useDebounced } from '@/shared/use-debounced'
import type { TaxDefaults } from './api'
import { ratesText } from './tax-values'

/** The most products one request takes (the contract's `maxItems`). */
const MAX_SELECTED = 500
const PAGE_SIZE = 25

function Picker({ defaults, onDone, onNotSet }: { defaults: TaxDefaults; onDone: () => void; onNotSet: () => void }) {
  const searchId = useId()
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<string[]>([])
  const [confirming, setConfirming] = useState(false)
  const [notSet, setNotSet] = useState(false)
  const [refusal, setRefusal] = useState<AppProblem>()
  const q = useDebounced(search.trim())
  const list = usePickerProductsQuery({ page, pageSize: PAGE_SIZE, ...(q && { q }) }, true)
  const apply = useApplyDefaultMutation()
  const submission = useIdempotencyKey()
  const count = selected.length
  const noun = (n: number) => `${n} ${n === 1 ? 'product' : 'products'}`

  const toggle = (id: string, on: boolean) => setSelected((current) => (on ? [...current, id] : current.filter((entry) => entry !== id)))

  function send() {
    setRefusal(undefined)
    apply.mutate(
      { productIds: selected, idempotencyKey: submission.keyFor(selected) },
      {
        onSuccess: ({ productsUpdated }) => {
          toast.success(`${noun(productsUpdated)} updated`)
          onDone()
        },
        onError: (cause) => {
          const problem = problemOf(cause)
          // A refused request is finished: the next attempt is another submission.
          if (problem.status >= 400 && problem.status < 500 && problem.code !== 'idempotency-in-progress') submission.renew()
          setConfirming(false)
          if (problem.code === 'tax-defaults-not-set') {
            setNotSet(true)
            onNotSet()
          }
          else setRefusal(problem)
        },
      },
    )
  }

  if (confirming) {
    return (
      <>
        <DialogHeader>
          <DialogTitle>Apply the default to {noun(count)}?</DialogTitle>
          <DialogDescription>
            They will follow the company default, {ratesText(defaults)}, and change with it from now on. Their own rates are replaced.
          </DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <Button type="button" variant="outline" disabled={apply.isPending} onClick={() => setConfirming(false)}>
            Back
          </Button>
          <Button type="button" disabled={apply.isPending} onClick={send}>
            {apply.isPending ? 'Applying…' : `Apply to ${noun(count)}`}
          </Button>
        </DialogFooter>
      </>
    )
  }

  function rows() {
    if (list.isPending) return <LoadingRows label="Loading products" />
    if (!list.data) {
      return <ErrorWithRetry message={`The products could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (list.data.items.length === 0) return <p className="rounded-lg border border-dashed p-6 text-center text-muted-foreground">{q ? 'No products match the search.' : 'No products yet.'}</p>
    return (
      <ul aria-label="Products" className="max-h-72 divide-y overflow-auto rounded-lg border">
        {list.data.items.map((product) => {
          const on = selected.includes(product.id)
          const id = `apply-${product.id}`
          return (
            <li key={product.id} className="flex items-center gap-3 px-3 py-2">
              <Checkbox
                id={id}
                checked={on}
                disabled={!on && count >= MAX_SELECTED}
                onCheckedChange={(checked) => toggle(product.id, checked === true)}
              />
              <Label htmlFor={id} className="grid flex-1 gap-0.5 font-normal">
                <span className="font-medium">{product.name}</span>
                <span className="text-xs text-muted-foreground">
                  {product.sku} · {product.rates ? ratesText(product.rates) : 'No rates'}
                </span>
              </Label>
              {product.taxOnDefault && <Badge variant="secondary">On default</Badge>}
            </li>
          )
        })}
      </ul>
    )
  }

  const pages = Math.max(1, Math.ceil((list.data?.totalCount ?? 0) / PAGE_SIZE))
  return (
    <>
      <DialogHeader>
        <DialogTitle>Apply the default to products</DialogTitle>
        <DialogDescription>Choose the products that should follow the company default, {ratesText(defaults)}.</DialogDescription>
      </DialogHeader>
      {notSet && (
        <FormNotice>
          <span className="font-medium">Tax defaults not set.</span> Save a default rate first.
        </FormNotice>
      )}
      {refusal && <FormError>{writeMessage(refusal)}</FormError>}
      <div className="grid gap-1.5">
        <Label htmlFor={searchId}>Search products</Label>
        <Input
          id={searchId}
          type="search"
          value={search}
          maxLength={100}
          placeholder="Name, SKU or barcode"
          onChange={(event) => {
            setSearch(event.target.value)
            setPage(1)
          }}
        />
      </div>
      {rows()}
      <div className="flex flex-wrap items-center justify-between gap-2 text-sm">
        <span aria-live="polite">
          {noun(count)} selected{count >= MAX_SELECTED ? ` (the most for one request)` : ''}
        </span>
        <div className="flex items-center gap-2">
          <Button type="button" variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>
            Previous
          </Button>
          <span>
            Page {page} of {pages}
          </span>
          <Button type="button" variant="outline" size="sm" disabled={page >= pages} onClick={() => setPage(page + 1)}>
            Next
          </Button>
        </div>
      </div>
      <DialogFooter>
        <Button type="button" disabled={count === 0 || notSet} onClick={() => setConfirming(true)}>
          Continue
        </Button>
      </DialogFooter>
    </>
  )
}

/** The section of the tax settings page and the dialog it opens. */
export function ApplyDefaultDialog({ defaults }: { defaults: TaxDefaults }) {
  const [open, setOpen] = useState(false)
  // The server may know better than the page: the default was removed after the page was read.
  const [refused, setRefused] = useState(false)
  const configured = defaults.configured && !refused
  return (
    <section aria-labelledby="apply-default" className="grid max-w-3xl gap-3">
      <h2 id="apply-default" className="text-lg font-semibold">
        Products on their own rate
      </h2>
      <p className="text-sm text-muted-foreground">Put products that carry their own rate back on the company default. Products on the default already follow it.</p>
      {!configured && (
        <FormNotice>
          {refused && <span className="font-medium">Tax defaults not set. </span>}
          Save a default rate above first, then apply it to products.
        </FormNotice>
      )}
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogTrigger asChild>
          <Button type="button" variant="outline" disabled={!configured} className="justify-self-start">
            Apply default to products…
          </Button>
        </DialogTrigger>
        <DialogContent className="sm:max-w-2xl">
          <Picker defaults={defaults} onDone={() => setOpen(false)} onNotSet={() => setRefused(true)} />
        </DialogContent>
      </Dialog>
    </section>
  )
}
