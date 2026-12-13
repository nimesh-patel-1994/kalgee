// UI-067: "Create PO" on a low-stock alert; asks for a supplier when the item has none.
import { useId, useState } from 'react'
import { useNavigate } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import type { StockAlert } from '@/features/alerts/api'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { Label } from '@/shared/ui/label'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { useEverySupplierQuery, useOrderFromAlertMutation, type PurchaseOrder } from './api'

export function CreatePoButton({ alert }: { alert: StockAlert }) {
  const canCreate = usePermission('purchase_orders', 'create')
  const navigate = useNavigate()
  const create = useOrderFromAlertMutation()
  const submit = useCreateSubmit<{ alertId: string; supplierId?: string }, PurchaseOrder>(create.mutate)
  const [choosing, setChoosing] = useState(false)
  const [supplierId, setSupplierId] = useState('')
  const suppliers = useEverySupplierQuery(choosing)
  const selectId = useId()
  if (!canCreate || alert.kind !== 'low-stock' || alert.status === 'resolved') return null

  const send = (chosen?: string) =>
    submit(
      { alertId: alert.id, ...(chosen && { supplierId: chosen }) },
      (order) => void navigate(`/purchasing/orders/${order.id}`),
      (problem) => {
        if (problem.code === 'supplier-required') setChoosing(true)
        else toast.error(writeMessage(problem))
      },
    )

  return (
    <>
      <Button type="button" variant="outline" aria-label={`Create PO for ${alert.itemName}`} disabled={create.isPending} onClick={() => send()}>
        Create PO
      </Button>
      {choosing && (
        <Dialog open onOpenChange={(open) => !open && setChoosing(false)}>
          <DialogContent>
            <DialogHeader>
              <DialogTitle>Choose a supplier</DialogTitle>
              <DialogDescription>{alert.itemName} has no default supplier.</DialogDescription>
            </DialogHeader>
            <div className="grid gap-1.5">
              <Label htmlFor={selectId}>Supplier</Label>
              <Select value={supplierId} onValueChange={setSupplierId}>
                <SelectTrigger id={selectId} className="w-full">
                  <SelectValue placeholder={suppliers.data ? 'Choose a supplier' : 'Loading suppliers'} />
                </SelectTrigger>
                <SelectContent>
                  {(suppliers.data ?? [])
                    .filter((s) => s.active)
                    .map((s) => (
                      <SelectItem key={s.id} value={s.id}>
                        {s.name}
                      </SelectItem>
                    ))}
                </SelectContent>
              </Select>
              {suppliers.isError && (
                <p role="alert" className="text-sm text-destructive">
                  The suppliers could not be loaded.
                </p>
              )}
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setChoosing(false)}>
                Cancel
              </Button>
              <Button type="button" disabled={!supplierId || create.isPending} onClick={() => send(supplierId)}>
                Create draft
              </Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
      )}
    </>
  )
}
