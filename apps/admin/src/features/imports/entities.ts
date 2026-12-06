// UI-041, UI-042, UI-059: the masters and the products that can be imported and exported.
import type { components } from '@/api/schema'

export type ImportEntity = components['schemas']['ImportJob']['entity']
export type FileFormat = components['schemas']['ImportJob']['format']

export const ENTITIES: Record<ImportEntity, { title: string; path: string; queryKey: string }> = {
  categories: { title: 'Categories', path: '/masters/categories', queryKey: 'company-categories' },
  brands: { title: 'Brands', path: '/masters/brands', queryKey: 'brands' },
  units: { title: 'Units', path: '/masters/units', queryKey: 'units' },
  suppliers: { title: 'Suppliers', path: '/masters/suppliers', queryKey: 'suppliers' },
  products: { title: 'Products', path: '/products', queryKey: 'products' },
}

export const isImportEntity = (value: unknown): value is ImportEntity => typeof value === 'string' && Object.hasOwn(ENTITIES, value)

export const FORMATS: [FileFormat, string][] = [
  ['xlsx', 'Excel (.xlsx)'],
  ['csv', 'CSV'],
]
