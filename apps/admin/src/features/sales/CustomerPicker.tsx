// UI-076: finds the customer of an invoice, or adds one without leaving the form (UI-074 quick add).
import { useState } from 'react'
import { usePermission } from '@/features/access/permissions'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useDebounced } from '@/shared/use-debounced'
import { useCustomersQuery, type Customer } from './api'
import { CustomerForm } from './CustomerForm'

export function CustomerPicker({
  customer,
  required,
  error,
  disabled,
  onPick,
}: {
  customer: Customer | undefined
  required: boolean
  error?: string
  disabled: boolean
  onPick: (customer: Customer | undefined) => void
}) {
  const canCreate = usePermission('customers', 'create')
  const [search, setSearch] = useState('')
  const q = useDebounced(search.trim())
  const [adding, setAdding] = useState(false)
  const found = useCustomersQuery({ page: 1, pageSize: 10, active: true, q }, !customer && q.length > 0)

  if (customer) {
    return (
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg border p-3">
        <p className="min-w-0 break-words">
          Customer: <span className="font-medium">{customer.name}</span>
          {customer.mobile && <span className="text-muted-foreground">, {customer.mobile}</span>}
        </p>
        <Button type="button" variant="outline" disabled={disabled} onClick={() => onPick(undefined)}>
          Change customer
        </Button>
      </div>
    )
  }
  return (
    <div className="grid gap-2">
      <FormField label="Customer" required={required} error={error} hint="Search by name or mobile.">
        {(control) => (
          <Input
            {...control}
            type="search"
            value={search}
            maxLength={100}
            autoComplete="off"
            disabled={disabled}
            onChange={(event) => setSearch(event.target.value)}
            // Enter searches; it must not save the invoice.
            onKeyDown={(event) => event.key === 'Enter' && event.preventDefault()}
          />
        )}
      </FormField>
      {q && found.isError && (
        <p role="alert" className="text-sm text-destructive">
          The customers could not be searched.
        </p>
      )}
      {q && found.data && (
        <ul aria-label="Matching customers" className="grid gap-1">
          {found.data.items.map((item) => (
            <li key={item.id}>
              <Button
                type="button"
                variant="outline"
                className="h-auto w-full flex-wrap justify-start py-2 text-left whitespace-normal"
                onClick={() => {
                  setSearch('')
                  onPick(item)
                }}
              >
                <span>{item.name}</span>
                {item.mobile && <span className="text-muted-foreground">{item.mobile}</span>}
              </Button>
            </li>
          ))}
          {found.data.items.length === 0 && <li className="text-sm text-muted-foreground">No customer found.</li>}
        </ul>
      )}
      {canCreate && (
        <Button type="button" variant="outline" className="justify-self-start" disabled={disabled} onClick={() => setAdding(true)}>
          New customer
        </Button>
      )}
      <Dialog open={adding} onOpenChange={setAdding}>
        {/* The dialog is a portal, but its events still reach the invoice form: saving a customer must not save the invoice. */}
        <DialogContent className="max-h-screen overflow-y-auto sm:max-w-2xl" onSubmit={(event) => event.stopPropagation()}>
          <DialogHeader>
            <DialogTitle>New customer</DialogTitle>
            <DialogDescription>The customer is saved and chosen for this invoice.</DialogDescription>
          </DialogHeader>
          <CustomerForm
            onCancel={() => setAdding(false)}
            onSaved={(added) => {
              setAdding(false)
              onPick(added)
            }}
          />
        </DialogContent>
      </Dialog>
    </div>
  )
}
