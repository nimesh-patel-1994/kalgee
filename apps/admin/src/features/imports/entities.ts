// UI-041, UI-042: the masters that can be imported and exported. Products join in WB-1.4.1.
import type { components } from '@/api/schema'

export type ImportEntity = Exclude<components['schemas']['ImportJob']['entity'], 'products'>
export type FileFormat = components['schemas']['ImportJob']['format']

export const ENTITIES: Record<ImportEntity, { title: string; path: string; queryKey: string }> = {
  categories: { title: 'Categories', path: '/masters/categories', queryKey: 'company-categories' },
  brands: { title: 'Brands', path: '/masters/brands', queryKey: 'brands' },
  units: { title: 'Units', path: '/masters/units', queryKey: 'units' },
  suppliers: { title: 'Suppliers', path: '/masters/suppliers', queryKey: 'suppliers' },
}

export const isImportEntity = (value: unknown): value is ImportEntity => typeof value === 'string' && Object.hasOwn(ENTITIES, value)

export const FORMATS: [FileFormat, string][] = [
  ['xlsx', 'Excel (.xlsx)'],
  ['csv', 'CSV'],
]
