import { describe, expect, it } from 'vitest'
import { gs1Valid, productIssues, productSchema, toValues, type ComplianceField, type ProductValues } from './values'

const FOOD: ComplianceField[] = [
  { code: 'ingredients', label: 'Ingredients', type: 'long-text', required: true },
  { code: 'vegStatus', label: 'Vegetarian or non-vegetarian', type: 'choice', required: true, choices: ['Vegetarian', 'Non-vegetarian'] },
  { code: 'countryOfOrigin', label: 'Country of origin', type: 'text', required: false },
]

const valid = (): ProductValues => ({
  ...toValues(undefined, { configured: true }),
  name: 'Masala Mix',
  sku: 'MM-200',
  categoryId: 'c1',
  unitId: 'u1',
  mrp: '100',
  sellingPrice: '95',
  hsnCode: '2106',
  compliance: { ingredients: 'Coriander', vegStatus: 'Vegetarian' },
})

const paths = (values: ProductValues, fields = FOOD) => productIssues(values, fields).map(([path]) => path.join('.'))

describe('UI-T-046: product rules', () => {
  it('UI-T-046: a complete product has no issue', () => {
    expect(productIssues(valid(), FOOD)).toEqual([])
  })

  it('UI-T-046: selling and wholesale price above the MRP are refused, at the MRP they pass (OQ-42)', () => {
    expect(productIssues({ ...valid(), sellingPrice: '105' }, FOOD)).toEqual([[['sellingPrice'], 'Selling price cannot be above MRP.']])
    expect(paths({ ...valid(), wholesalePrice: '100.01' })).toEqual(['wholesalePrice'])
    expect(paths({ ...valid(), sellingPrice: '100', wholesalePrice: '100' })).toEqual([])
  })

  it('UI-T-046: an HSN code needs 4 to 8 digits', () => {
    expect(paths({ ...valid(), hsnCode: '' })).toEqual(['hsnCode'])
    expect(paths({ ...valid(), hsnCode: '123' })).toEqual(['hsnCode'])
    expect(paths({ ...valid(), hsnCode: '12ab' })).toEqual(['hsnCode'])
    expect(paths({ ...valid(), hsnCode: '12345678' })).toEqual([])
    expect(paths({ ...valid(), hsnCode: '123456789' })).toEqual(['hsnCode'])
  })

  it('UI-T-075: the required compliance fields of the profile are required, an optional one is not, a choice must be one of its options', () => {
    expect(paths({ ...valid(), compliance: {} })).toEqual(['compliance.ingredients', 'compliance.vegStatus'])
    expect(paths({ ...valid(), compliance: { ingredients: '  ', vegStatus: 'Vegetarian' } })).toEqual(['compliance.ingredients'])
    expect(paths({ ...valid(), compliance: { ingredients: 'x', vegStatus: 'Vegan' } })).toEqual(['compliance.vegStatus'])
    expect(paths({ ...valid(), compliance: {} }, [])).toEqual([])
  })

  it('UI-T-046: a taxable product with its own rate needs a rate; amounts have at most 2 decimals; the schema carries the issues', () => {
    expect(paths({ ...valid(), taxOnDefault: false, rate: '' })).toEqual(['rate'])
    expect(paths({ ...valid(), taxOnDefault: false, rate: '18' })).toEqual([])
    expect(paths({ ...valid(), taxType: 'exempt', taxOnDefault: false, rate: '' })).toEqual([])
    expect(paths({ ...valid(), mrp: '100.123' })).toEqual(['mrp'])
    const result = productSchema(() => FOOD).safeParse({ ...valid(), sellingPrice: '105' })
    expect(result.success).toBe(false)
    expect(result.error?.issues[0]).toMatchObject({ path: ['sellingPrice'], message: 'Selling price cannot be above MRP.' })
  })

  it('UI-T-046: barcodes of 8, 12, 13 and 14 digits need a valid check digit', () => {
    expect(gs1Valid('8901234567890')).toBe(true) // EAN-13
    expect(gs1Valid('8901234567891')).toBe(false)
    expect(gs1Valid('036000291452')).toBe(true) // UPC-A
    expect(gs1Valid('96385074')).toBe(true) // EAN-8
    expect(gs1Valid('ABC-123')).toBe(true) // no check digit for other forms
    expect(paths({ ...valid(), barcode: '8901234567891' })).toEqual(['barcode'])
  })
})
