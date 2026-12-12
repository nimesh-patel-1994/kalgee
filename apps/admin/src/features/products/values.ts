// UI-045: the form values of a product, the rules the server applies again (TS-016), and the request body.
import { z } from 'zod'
import type { components } from '@/api/schema'
import type { Category } from '@/features/masters/api'
import type { Product, ProductWrite } from './api'

type Schemas = components['schemas']
export type ComplianceField = Schemas['ComplianceField']
export type TaxType = Schemas['TaxType']

export const TAX_TYPES: [TaxType, string][] = [
  ['taxable', 'Taxable'],
  ['nil-rated', 'Nil-rated'],
  ['exempt', 'Exempt'],
  ['zero-rated', 'Zero-rated'],
]

export interface ProductValues {
  name: string
  sku: string
  barcode: string
  /** Own or global category id; `categories` tell which. */
  categoryId: string
  brandId: string
  unitId: string
  description: string
  visibleOnWebsite: boolean
  active: boolean
  mrp: string
  sellingPrice: string
  costPrice: string
  wholesalePrice: string
  hsnCode: string
  taxType: TaxType
  taxOnDefault: boolean
  /** The IGST rate of the chosen entry of the tax master; used only for a taxable product with its own rate. */
  rate: string
  compliance: Record<string, string>
}

export const MAX_TEXT = 200
export const MAX_LONG_TEXT = 2000

const MONEY = /^\d{1,8}(\.\d{1,2})?$/
const SKU = /^[A-Za-z0-9._/-]{1,40}$/
const HSN = /^\d{4,8}$/
const PRINTABLE = /^[\x20-\x7E]+$/

/** GS1 check digit of an 8, 12, 13 or 14 digit code (EAN, UPC, GTIN). */
export function gs1Valid(code: string) {
  if (!/^(\d{8}|\d{12,14})$/.test(code)) return true // other lengths carry no check digit
  const digits = [...code].map(Number)
  const check = digits.pop() ?? 0
  const sum = digits.reverse().reduce((total, digit, index) => total + digit * (index % 2 === 0 ? 3 : 1), 0)
  return (10 - (sum % 10)) % 10 === check
}

type Issue = [path: (string | number)[], message: string]

/** Every rule a product must meet before it is sent; `fields` are the compliance fields of its category's profile. */
export function productIssues(values: ProductValues, fields: ComplianceField[]): Issue[] {
  const issues: Issue[] = []
  const add = (path: string, message: string) => issues.push([path.split('.'), message])
  const text = (path: keyof ProductValues, value: string, label: string, max: number) => {
    if (value.trim() === '') add(path, `Enter the ${label}.`)
    else if (value.length > max) add(path, `Use up to ${max} characters.`)
  }

  text('name', values.name, 'name', MAX_TEXT)
  if (values.sku.trim() === '') add('sku', 'Enter the SKU.')
  else if (!SKU.test(values.sku.trim())) add('sku', 'Use letters, digits and . _ / - only, up to 40 characters.')
  const barcode = values.barcode.trim()
  if (barcode !== '') {
    if (barcode.length > 48 || !PRINTABLE.test(barcode)) add('barcode', 'Use up to 48 printable characters.')
    else if (!gs1Valid(barcode)) add('barcode', 'The check digit of this barcode is wrong.')
  }
  if (!values.categoryId) add('categoryId', 'Choose a category.')
  if (!values.unitId) add('unitId', 'Choose a unit.')
  if (values.description.length > 4000) add('description', 'Use up to 4,000 characters.')

  const price = (path: 'mrp' | 'sellingPrice' | 'costPrice' | 'wholesalePrice', label: string, required: boolean) => {
    const value = values[path].trim()
    if (value === '') {
      if (required) add(path, `Enter the ${label}.`)
    } else if (!MONEY.test(value)) add(path, 'Use an amount in rupees with up to 2 decimals.')
  }
  price('mrp', 'MRP', true)
  price('sellingPrice', 'selling price', true)
  price('costPrice', 'cost price', false)
  price('wholesalePrice', 'wholesale price', false)
  const amount = (value: string) => (MONEY.test(value.trim()) ? Number(value) : undefined)
  const mrp = amount(values.mrp)
  const selling = amount(values.sellingPrice)
  const wholesale = amount(values.wholesalePrice)
  if (mrp !== undefined && selling !== undefined && selling > mrp) add('sellingPrice', 'Selling price cannot be above MRP.')
  if (mrp !== undefined && wholesale !== undefined && wholesale > mrp) add('wholesalePrice', 'Wholesale price cannot be above MRP.')

  if (values.hsnCode.trim() === '') add('hsnCode', 'Enter the HSN code.')
  else if (!HSN.test(values.hsnCode.trim())) add('hsnCode', 'The HSN code must have 4 to 8 digits.')
  if (values.taxType === 'taxable' && !values.taxOnDefault && values.rate === '') add('rate', 'Choose a tax rate.')

  for (const field of fields) {
    const value = (values.compliance[field.code] ?? '').trim()
    const max = field.type === 'long-text' ? MAX_LONG_TEXT : MAX_TEXT
    if (value === '' && field.required) add(`compliance.${field.code}`, `Enter ${field.label.toLowerCase()}.`)
    else if (value.length > max) add(`compliance.${field.code}`, `Use up to ${max.toLocaleString('en-IN')} characters.`)
    else if (field.type === 'choice' && value !== '' && !field.choices?.includes(value)) add(`compliance.${field.code}`, 'Choose one of the options.')
  }
  return issues
}

/** Built from the fields of the chosen category's profile, which change with the category. */
export const productSchema = (fields: () => ComplianceField[]) =>
  z
    .object({
      name: z.string(),
      sku: z.string(),
      barcode: z.string(),
      categoryId: z.string(),
      brandId: z.string(),
      unitId: z.string(),
      description: z.string(),
      visibleOnWebsite: z.boolean(),
      active: z.boolean(),
      mrp: z.string(),
      sellingPrice: z.string(),
      costPrice: z.string(),
      wholesalePrice: z.string(),
      hsnCode: z.string(),
      taxType: z.enum(['taxable', 'nil-rated', 'exempt', 'zero-rated']),
      taxOnDefault: z.boolean(),
      rate: z.string(),
      compliance: z.custom<Record<string, string>>((value) => typeof value === 'object' && value !== null),
    })
    .superRefine((values, context) => {
      for (const [path, message] of productIssues(values, fields())) context.addIssue({ code: 'custom', path, message })
    })

/** What the form reads of a category. */
export type CategoryChoice = Pick<Category, 'id' | 'name' | 'parentName' | 'isGlobal' | 'profileCode'>

export const categoryLabel = (category: CategoryChoice) =>
  `${category.parentName ? `${category.parentName} > ` : ''}${category.name}${category.isGlobal ? ' (global)' : ''}`

const money = (value: number | null | undefined) => (value === null || value === undefined ? '' : String(value))

/** `fields` are all the compliance fields the form can show. */
export const toValues = (product: Product | undefined, defaults: { configured: boolean }, fields: ComplianceField[] = []): ProductValues => ({
  name: product?.name ?? '',
  sku: product?.sku ?? '',
  barcode: product?.barcode ?? '',
  categoryId: product?.categoryId ?? product?.globalCategoryId ?? '',
  brandId: product?.brandId ?? '',
  unitId: product?.unitId ?? '',
  description: product?.description ?? '',
  visibleOnWebsite: product?.visibleOnWebsite ?? true,
  active: product?.active ?? true,
  mrp: money(product?.mrp),
  sellingPrice: money(product?.sellingPrice),
  costPrice: money(product?.costPrice),
  wholesalePrice: money(product?.wholesalePrice),
  hsnCode: product?.hsnCode ?? '',
  taxType: product?.taxType ?? 'taxable',
  // Without a company default a new product has to carry its own rate.
  taxOnDefault: product ? product.taxOnDefault : defaults.configured,
  rate: product && !product.taxOnDefault && product.taxType === 'taxable' ? String(product.rates?.igstRate ?? '') : '',
  // An unfilled field is not stored, but its input holds '': without it here an untouched form counts as changed.
  compliance: { ...Object.fromEntries(fields.map((field) => [field.code, ''])), ...product?.compliance },
})

export function toBody(values: ProductValues, category: CategoryChoice, fields: ComplianceField[], rates: components['schemas']['GstRates'] | undefined): ProductWrite {
  const optional = (value: string) => (value.trim() === '' ? null : value.trim())
  const price = (value: string) => (value.trim() === '' ? null : Number(value))
  const taxable = values.taxType === 'taxable'
  const compliance = Object.fromEntries(fields.flatMap((field) => ((values.compliance[field.code] ?? '').trim() === '' ? [] : [[field.code, values.compliance[field.code]?.trim()]])))
  return {
    name: values.name.trim(),
    sku: values.sku.trim(),
    barcode: optional(values.barcode),
    categoryId: category.isGlobal ? null : category.id,
    globalCategoryId: category.isGlobal ? category.id : null,
    brandId: values.brandId || null,
    unitId: values.unitId,
    description: optional(values.description),
    visibleOnWebsite: values.visibleOnWebsite,
    active: values.active,
    mrp: Number(values.mrp),
    sellingPrice: Number(values.sellingPrice),
    costPrice: price(values.costPrice),
    wholesalePrice: price(values.wholesalePrice),
    hsnCode: values.hsnCode.trim(),
    taxType: values.taxType,
    taxOnDefault: taxable && values.taxOnDefault,
    rates: taxable && !values.taxOnDefault ? (rates ?? null) : null,
    compliance,
  }
}
