// UI-051: the packing item master with stock view and stock-in.
import { usePackingItemsQuery } from './api'
import { MasterList } from './MasterList'
import { PackingItemDialog } from './PackingItemDialog'
import { PACKING_KINDS } from './schemas'

export default function PackingItemsPage() {
  return (
    <MasterList
      title="Packing items"
      noun="packing item"
      module="packing_items"
      searchHint="Name"
      useList={usePackingItemsQuery}
      leading={[
        { id: 'name', header: 'Name', cell: ({ row }) => row.original.name },
        { id: 'kind', header: 'Kind', cell: ({ row }) => PACKING_KINDS.find(([code]) => code === row.original.kind)?.[1] },
      ]}
      price={(row) => row.price}
      priceHeader="Price"
      FormDialog={PackingItemDialog}
    />
  )
}
