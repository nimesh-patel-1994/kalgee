// UI-050: the raw material master with stock view, stock-in and price history.
import { useRef, useState } from 'react'
import { Button } from '@/shared/ui/button'
import { useRawMaterialsQuery, type RawMaterial } from './api'
import { MasterList } from './MasterList'
import { PriceHistoryDialog } from './PriceHistoryDialog'
import { RawMaterialDialog } from './RawMaterialDialog'

export default function RawMaterialsPage() {
  const [history, setHistory] = useState<RawMaterial>()
  const opener = useRef<HTMLButtonElement>(null)

  return (
    <>
      <MasterList
        title="Raw materials"
        noun="raw material"
        module="raw_materials"
        searchHint="Name or code"
        useList={useRawMaterialsQuery}
        leading={[
          { id: 'code', header: 'Code', cell: ({ row }) => row.original.code },
          { id: 'name', header: 'Name', cell: ({ row }) => row.original.name },
        ]}
        price={(row) => row.standardPrice}
        priceHeader="Standard price"
        rowActions={(record) => (
          <Button
            type="button"
            variant="outline"
            aria-label={`Price history of ${record.name}`}
            onClick={(event) => {
              opener.current = event.currentTarget
              setHistory(record)
            }}
          >
            Price history
          </Button>
        )}
        FormDialog={RawMaterialDialog}
      />
      {history && (
        <PriceHistoryDialog
          material={history}
          onClose={() => setHistory(undefined)}
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            opener.current?.focus()
          }}
        />
      )}
    </>
  )
}
