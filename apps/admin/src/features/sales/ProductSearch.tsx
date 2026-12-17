// UI-076: "Scan or search product". A USB scanner types the barcode and Enter; typed text lists the matches.
import { useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { formatQuantity } from '@/shared/lib/format'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useDebounced } from '@/shared/use-debounced'
import { sellableProductsOptions, useSellableProductsQuery, type SellableProduct } from './api'
import { batchLabel } from './invoice-values'

export function ProductSearch({ disabled, error, onPick }: { disabled: boolean; error?: string; onPick: (product: SellableProduct) => void }) {
  const queryClient = useQueryClient()
  const [text, setText] = useState('')
  /** The matches of an entered term that is no barcode. */
  const [entered, setEntered] = useState<SellableProduct[]>()
  const [message, setMessage] = useState('')
  const typed = useDebounced(text.trim())
  const search = useSellableProductsQuery(typed.length >= 2 && text ? typed : '')
  const found = text.trim() ? search.data?.items : entered

  /** A click on a match; a scan's answer leaves the box alone, as the next one may be in it already. */
  const pick = (product: SellableProduct) => {
    setText('')
    setEntered(undefined)
    setMessage('')
    onPick(product)
  }

  const enter = async () => {
    const q = text.trim()
    if (!q) return
    // Cleared at once, so the next scan starts in an empty box.
    setText('')
    setEntered(undefined)
    setMessage('')
    try {
      const { items } = await queryClient.fetchQuery(sellableProductsOptions(q))
      const exact = items.find((product) => product.barcode === q)
      if (exact) onPick(exact)
      else if (items.length > 0) setEntered(items)
      else setMessage(`No product matches "${q}".`)
    } catch {
      setMessage(`The search for "${q}" failed. Try again.`)
    }
  }

  return (
    <div className="grid gap-2">
      <FormField label="Scan or search product" hint="Scan a barcode, or type a name or SKU and press Enter." error={error}>
        {(control) => (
          <Input
            {...control}
            type="search"
            value={text}
            maxLength={100}
            autoComplete="off"
            disabled={disabled}
            onChange={(event) => {
              setText(event.target.value)
              setEntered(undefined)
              setMessage('')
            }}
            onKeyDown={(event) => {
              if (event.key !== 'Enter') return
              event.preventDefault()
              void enter()
            }}
          />
        )}
      </FormField>
      {message && <p role="status">{message}</p>}
      {!entered && text && search.isError && (
        <p role="alert" className="text-sm text-destructive">
          The products could not be searched.
        </p>
      )}
      {found && (
        <ul aria-label="Matching products" className="grid gap-1">
          {found.map((product) => (
            <li key={product.productId}>
              <Button type="button" variant="outline" className="h-auto w-full flex-col items-start py-2 text-left whitespace-normal" disabled={disabled} onClick={() => pick(product)}>
                <span>{product.name}</span>
                <span className="text-muted-foreground">
                  {formatQuantity(product.sellableQty)} {product.unitCode} to sell{product.firstBatch && `. ${batchLabel(product.firstBatch)}`}
                </span>
              </Button>
            </li>
          ))}
          {found.length === 0 && <li className="text-sm text-muted-foreground">No product found.</li>}
        </ul>
      )}
    </div>
  )
}
