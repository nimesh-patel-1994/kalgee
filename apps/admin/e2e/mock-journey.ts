// What J-8 (UI-056) needs beyond the single mocks: the product import of `data/ph1-products.csv` and the link between a new
// product and its stock item, which the server makes and the separate mocks cannot.
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import type { components } from '../src/api/schema.ts'
import { productId } from '../src/test/products-fixtures.ts'
import type { stockMock } from './mock-stock.ts'
import type { ImportSource } from './mock-imports.ts'

type Product = components['schemas']['Product']

export const PRODUCTS_CSV = fileURLToPath(new URL('./data/ph1-products.csv', import.meta.url))

/** The rows of the file; it holds no quoted value. */
function csvRows() {
  const [header = '', ...lines] = readFileSync(PRODUCTS_CSV, 'utf8').trim().split(/\r?\n/)
  const keys = header.split(',')
  return lines.map((line) => Object.fromEntries(line.split(',').map((value, index) => [keys[index] ?? '', value])))
}

export const productImport = (products: () => Product[]): ImportSource => ({
  rows: csvRows,
  imported: (_, rows) => {
    const list = products()
    for (const row of rows) {
      // A product with no compliance fields to fill, so it can be saved again from the form.
      const template = list.find((item) => item.profileCode === 'other')!
      list.push({
        ...structuredClone(template),
        id: productId(70 + list.length),
        stockItemId: `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f53${String(list.length).padStart(2, '0')}`,
        name: row.name ?? '',
        sku: row.sku ?? '',
        barcode: null,
        categoryName: row.category ?? '',
        hsnCode: row.hsnCode ?? '',
        mrp: Number(row.mrp),
        sellingPrice: Number(row.sellingPrice),
        active: true,
        compliance: {},
        images: [],
        onHandQty: 0,
        unitLocked: false,
        version: 1,
      })
    }
  },
  exported: () => '',
})

type StockItem = ReturnType<typeof stockMock>['state']['items'][number]

export function stockOfNewProducts(products: Product[], items: StockItem[]) {
  for (const product of products) {
    if (items.some((item) => item.id === product.stockItemId)) continue
    items.push({
      id: product.stockItemId,
      itemType: 'finished-good',
      refId: product.id,
      name: product.name,
      code: product.sku,
      unitCode: product.unitCode ?? 'pcs',
      unitDecimals: product.unitDecimals ?? 0,
      holdingKind: 'batch',
      onHandQty: 0,
      minStockQty: 0,
      reorderQty: 0,
      belowMinimum: false,
      nearestExpiry: null,
      holdingCount: 0,
      version: 1,
      holdings: [],
    })
  }
}
