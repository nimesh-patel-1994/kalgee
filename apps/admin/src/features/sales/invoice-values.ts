// UI-076: the invoice form's values, rules and request body. Tax and totals are the server's (preview and create).
import { z } from 'zod'
import { formatDay, formatMoney, formatQuantity } from '@/shared/lib/format'
import { gstinError } from '@/shared/lib/gstin'
import type { BillType, InvoiceType, SalesInvoiceCreate, SellableProduct } from './api'
import type { PaymentMode } from './receipts-api'
import { GSTIN_MESSAGE, MOBILE, MOBILE_MESSAGE } from './customer-values'

export const BILL_TYPES: [BillType, string][] = [
  ['cash', 'Cash'],
  ['credit', 'Credit'],
  ['wholesale', 'Wholesale'],
  ['retail', 'Retail'],
  ['exhibition-sale', 'Exhibition sale'],
  ['online-order', 'Online order'],
]
export const billTypeLabel = (code: string) => BILL_TYPES.find(([value]) => value === code)?.[1] ?? code

/** A walk-in buyer needs no customer record on these only (TS-030 step 5a). */
export const allowsWalkIn = (billType: string) => ['cash', 'retail', 'exhibition-sale'].includes(billType)

export const MAX_LINES = 100
export const MAX_CHARGES = 3
/** GST began on this day; the server refuses an earlier invoice date. */
export const FIRST_DATE = '2017-07-01'

const optionalNumber = (pattern: RegExp, message: string) =>
  z
    .string()
    .trim()
    .refine((value) => !value || pattern.test(value), message)

const RATE = /^[0-9]{1,8}(\.[0-9]{1,4})?$/
const MONEY = /^[0-9]{1,8}(\.[0-9]{1,2})?$/

/** A quantity above 0 with no more decimals than the unit has. */
export const isQuantity = (value: string, decimals: number) =>
  new RegExp(decimals > 0 ? `^[0-9]{1,7}(\\.[0-9]{1,${decimals}})?$` : '^[0-9]{1,7}$').test(value.trim()) && Number(value) > 0

const lineSchema = z
  .object({
    productId: z.string(),
    stockItemId: z.string(),
    name: z.string(),
    unitCode: z.string(),
    unitDecimals: z.number(),
    hsnCode: z.string(),
    igstRate: z.number(),
    taxType: z.string(),
    quantity: z.string().trim(),
    rate: optionalNumber(RATE, 'Enter a rate with at most 4 decimals.'),
    rateEdited: z.boolean(),
    discount: optionalNumber(MONEY, 'Enter an amount with at most 2 decimals.'),
    batchId: z.string(),
  })
  .superRefine(({ quantity, unitDecimals }, context) => {
    if (!isQuantity(quantity, unitDecimals)) {
      context.addIssue({ code: 'custom', path: ['quantity'], message: unitDecimals > 0 ? `Enter a quantity above 0 with at most ${unitDecimals} decimals.` : 'Enter a whole quantity above 0.' })
    }
  })

const chargeSchema = z.object({
  label: z.string().trim().min(1, 'Enter a label.').max(40, 'Use up to 40 characters.'),
  amount: z.string().trim().refine((value) => MONEY.test(value) && Number(value) > 0, 'Enter an amount above 0.'),
  igstRate: z.string().min(1, 'Choose the GST rate.'),
})

export const invoiceSchema = (today: string) =>
  z
    .object({
      billType: z.string(),
      // Cash bills only: the mode and reference of the automatic receipt (WB-2.2.3).
      payMode: z.string(),
      payReference: z.string().trim().max(40, 'Use up to 40 characters.'),
      invoiceDate: z.string().min(1, 'Enter the date.').refine((value) => !value || value >= FIRST_DATE, 'The date cannot be before 1 July 2017.').refine((value) => value <= today, 'The date cannot be in the future.'),
      customerId: z.string(),
      walkInName: z.string().trim().max(120, 'Use up to 120 characters.'),
      walkInMobile: z.string().trim().refine((value) => !value || MOBILE.test(value), MOBILE_MESSAGE),
      buyerGstin: z.string().trim().refine((value) => !value || gstinError(value) === null, GSTIN_MESSAGE),
      shipDifferent: z.boolean(),
      shipAddress: z.string().trim().max(400, 'Use up to 400 characters.'),
      shipStateCode: z.string(),
      placeOfSupply: z.string(),
      invoiceType: z.string(),
      lines: z.array(lineSchema).min(1, 'Add at least one product.').max(MAX_LINES),
      charges: z.array(chargeSchema).max(MAX_CHARGES),
      transporterName: z.string().max(100),
      transporterId: z.string().max(15),
      vehicleNumber: z.string().max(15),
      ewayBillNumber: z.string().max(12),
    })
    .superRefine((values, context) => {
      const issue = (path: string, message: string) => context.addIssue({ code: 'custom', path: [path], message })
      if (!allowsWalkIn(values.billType) && !values.customerId) issue('customerId', `Choose a customer for this bill type (${billTypeLabel(values.billType)}).`)
      if (values.shipDifferent && !values.shipAddress) issue('shipAddress', 'Enter the shipping address.')
      if (values.shipDifferent && !values.shipStateCode) issue('shipStateCode', 'Choose the state of the shipping address.')
    })
export type InvoiceValues = z.infer<ReturnType<typeof invoiceSchema>>
export type LineValues = InvoiceValues['lines'][number]

export const emptyInvoice = (today: string): InvoiceValues => ({
  billType: 'cash',
  payMode: 'cash',
  payReference: '',
  invoiceDate: today,
  customerId: '',
  walkInName: '',
  walkInMobile: '',
  buyerGstin: '',
  shipDifferent: false,
  shipAddress: '',
  shipStateCode: '',
  placeOfSupply: '',
  invoiceType: '',
  lines: [],
  charges: [],
  transporterName: '',
  transporterId: '',
  vehicleNumber: '',
  ewayBillNumber: '',
})

export const lineOf = (product: SellableProduct): LineValues => ({
  productId: product.productId,
  stockItemId: product.stockItemId,
  name: product.name,
  unitCode: product.unitCode,
  unitDecimals: product.unitDecimals,
  hsnCode: product.hsnCode,
  igstRate: product.igstRate,
  taxType: product.taxType,
  quantity: '1',
  rate: '',
  rateEdited: false,
  discount: '',
  batchId: '',
})

/** `gstin` is the buyer's GSTIN, typed or of the customer: without one the invoice cannot be B2B (OQ-76). */
export function toInvoiceBody(values: InvoiceValues, gstin: string, dateChosen: boolean): SalesInvoiceCreate {
  const transport = {
    transporterName: values.transporterName.trim() || null,
    transporterId: values.transporterId.trim() || null,
    vehicleNumber: values.vehicleNumber.trim() || null,
    ewayBillNumber: values.ewayBillNumber.trim() || null,
  }
  const walkInName = values.walkInName.trim()
  const walkInMobile = values.walkInMobile.trim()
  const buyerGstin = values.buyerGstin.trim()
  const invoiceType = values.invoiceType === 'b2b' && !gstin ? '' : values.invoiceType
  return {
    billType: values.billType as BillType,
    // Not chosen: the server dates the invoice with the company's today.
    invoiceDate: (dateChosen && values.invoiceDate) || null,
    ...(values.customerId
      ? { customerId: values.customerId, ...(buyerGstin && { buyerGstin }) }
      : (walkInName || walkInMobile) && { walkIn: { name: walkInName || null, mobile: walkInMobile || null } }),
    ...(values.shipDifferent && { shipTo: { address: values.shipAddress.trim(), stateCode: values.shipStateCode } }),
    ...(values.placeOfSupply && { placeOfSupplyStateCode: values.placeOfSupply }),
    ...(invoiceType && { invoiceType: invoiceType as InvoiceType }),
    lines: values.lines.map((line) => ({
      productId: line.productId,
      quantity: Number(line.quantity),
      // Left empty, the server takes each batch's own price (OQ-72).
      rate: line.rateEdited && line.rate.trim() ? Number(line.rate) : null,
      discount: Number(line.discount) || 0,
      ...(line.batchId && { batchId: line.batchId }),
    })),
    ...(values.charges.length > 0 && { charges: values.charges.map((charge) => ({ label: charge.label.trim(), amount: Number(charge.amount), igstRate: Number(charge.igstRate) })) }),
    ...(Object.values(transport).some(Boolean) && { transport }),
    // Sent only when it is not the default (cash, no reference): the server then takes cash.
    ...(values.billType === 'cash' && (values.payMode !== 'cash' || values.payReference.trim()) && { payment: { mode: values.payMode as PaymentMode, reference: values.payReference.trim() || null } }),
  }
}

/** The body the preview is asked for, once the lines can be computed; unfinished charges are left out. */
export function previewBody(values: InvoiceValues, gstin: string, today: string, dateChosen: boolean): SalesInvoiceCreate | undefined {
  const linesReady =
    values.lines.length > 0 &&
    values.lines.every(
      (line) => isQuantity(line.quantity, line.unitDecimals) && (!line.rateEdited || !line.rate || RATE.test(line.rate.trim())) && (!line.discount || MONEY.test(line.discount.trim())),
    )
  const buyerReady = allowsWalkIn(values.billType) || Boolean(values.customerId)
  if (!linesReady || !buyerReady || !values.invoiceDate || values.invoiceDate < FIRST_DATE || values.invoiceDate > today) return undefined
  // What the figures do not depend on is left out, so typing it asks nothing of the server.
  return toInvoiceBody(
    {
      ...values,
      charges: values.charges.filter((charge) => chargeSchema.safeParse(charge).success),
      // The figures do not depend on how it is paid.
      payMode: 'cash',
      payReference: '',
      walkInName: '',
      walkInMobile: '',
      buyerGstin: gstinError(values.buyerGstin) === null ? values.buyerGstin : '',
      shipDifferent: values.shipDifferent && Boolean(values.shipStateCode),
      transporterName: '',
      transporterId: '',
      vehicleNumber: '',
      ewayBillNumber: '',
    },
    gstin,
    dateChosen,
  )
}

/** A line's problem in the words of the form, from the preview or from a refused save. */
export function lineMessage({ code, message, available, mrp }: { code: string; message?: string; available?: number | null; mrp?: number | null }) {
  if (code === 'insufficient-stock' && available != null) return `Only ${formatQuantity(available)} left`
  if (code === 'price-above-mrp' && mrp != null) return `Above MRP ${formatMoney(mrp)}`
  return message ?? code
}

export const batchLabel = (batch: { batchNumber: string; expiryDate: string }) => `Batch ${batch.batchNumber}, expires ${formatDay(batch.expiryDate)}`
