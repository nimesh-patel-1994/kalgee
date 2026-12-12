// UI-052: the label master (per product, size and language) with its design file, stock view and stock-in.
import { useLabelsQuery } from './api'
import { DesignDownload } from './DesignFile'
import { LabelDialog } from './LabelDialog'
import { MasterList } from './MasterList'

export default function LabelsPage() {
  return (
    <MasterList
      title="Labels"
      noun="label"
      module="labels"
      searchHint="Name"
      useList={useLabelsQuery}
      leading={[
        { id: 'name', header: 'Name', cell: ({ row }) => row.original.name },
        { id: 'product', header: 'Product', cell: ({ row }) => row.original.productName },
        { id: 'size', header: 'Size', cell: ({ row }) => row.original.size },
        { id: 'language', header: 'Language', cell: ({ row }) => row.original.language },
      ]}
      details={[
        {
          id: 'design',
          header: 'Design',
          cell: ({ row: { original } }) => (original.designFile ? <DesignDownload file={original.designFile} of={original.name} /> : 'None'),
        },
      ]}
      price={(row) => row.price}
      priceHeader="Price"
      FormDialog={LabelDialog}
    />
  )
}
