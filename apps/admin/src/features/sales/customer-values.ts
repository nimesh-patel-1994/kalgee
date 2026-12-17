// UI-074: the customer form's rules (the server decides again).
import { z } from 'zod'
import { gstinError } from '@/shared/lib/gstin'
import type { Customer, CustomerWrite } from './api'

export const CUSTOMER_TYPES = [
  ['retail', 'Retail'],
  ['wholesale', 'Wholesale'],
] satisfies [string, string][]

export const MOBILE = /^(\+91)?[6-9][0-9]{9}$/
export const MOBILE_MESSAGE = 'Enter a 10 digit mobile number.'
export const GSTIN_MESSAGE = 'Enter a valid GSTIN.'

const text = (max: number) => z.string().trim().max(max, `Use up to ${max} characters.`)
const address = z.object({
  line1: text(120),
  line2: text(120),
  city: text(60),
  pincode: z.string().trim().refine((value) => !value || /^[1-9][0-9]{5}$/.test(value), 'Enter a 6 digit pincode.'),
})

export const customerSchema = z
  .object({
    name: z.string().trim().min(2, 'Enter a name of at least 2 characters.').max(120, 'Use up to 120 characters.'),
    mobile: z.string().trim().refine((value) => !value || MOBILE.test(value), MOBILE_MESSAGE),
    email: z.string().trim().max(254).refine((value) => !value || z.email().safeParse(value).success, 'Enter a valid email address.'),
    gstin: z.string().trim().refine((value) => !value || gstinError(value) === null, GSTIN_MESSAGE),
    stateCode: z.string().min(1, 'Choose the state.'),
    billingAddress: address,
    shipDifferent: z.boolean(),
    shippingAddress: address,
    shippingStateCode: z.string(),
    customerType: z.enum(['retail', 'wholesale']),
    paymentTermsDays: z.string().trim().refine((value) => /^[0-9]{1,3}$/.test(value) && Number(value) <= 365, 'Enter 0 to 365 days.'),
    active: z.boolean(),
  })
  .superRefine((values, context) => {
    if (values.shipDifferent && !values.shippingStateCode) context.addIssue({ code: 'custom', path: ['shippingStateCode'], message: 'Choose the state of the shipping address.' })
  })
export type CustomerValues = z.infer<typeof customerSchema>

const addressValues = (value: Customer['billingAddress'] | null | undefined) => ({
  line1: value?.line1 ?? '',
  line2: value?.line2 ?? '',
  city: value?.city ?? '',
  pincode: value?.pincode ?? '',
})

export const toCustomerValues = (customer?: Customer): CustomerValues => ({
  name: customer?.name ?? '',
  mobile: customer?.mobile ?? '',
  email: customer?.email ?? '',
  gstin: customer?.gstin ?? '',
  stateCode: customer?.stateCode ?? '',
  billingAddress: addressValues(customer?.billingAddress),
  shipDifferent: Boolean(customer?.shippingAddress),
  shippingAddress: addressValues(customer?.shippingAddress),
  shippingStateCode: customer?.shippingAddress?.stateCode ?? '',
  customerType: customer?.customerType ?? 'retail',
  paymentTermsDays: String(customer?.paymentTermsDays ?? 0),
  active: customer?.active ?? true,
})

const addressBody = ({ line1, line2, city, pincode }: CustomerValues['billingAddress']) => ({ line1: line1 || null, line2: line2 || null, city: city || null, pincode: pincode || null })

export const toCustomerBody = (values: CustomerValues): CustomerWrite => ({
  name: values.name,
  mobile: values.mobile || null,
  email: values.email || null,
  gstin: values.gstin || null,
  stateCode: values.stateCode,
  billingAddress: addressBody(values.billingAddress),
  shippingAddress: values.shipDifferent ? { ...addressBody(values.shippingAddress), stateCode: values.shippingStateCode } : null,
  customerType: values.customerType,
  paymentTermsDays: Number(values.paymentTermsDays),
})
