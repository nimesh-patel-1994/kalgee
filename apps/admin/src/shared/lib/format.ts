// The one en-IN formatter module (ui-scope section 3, "Copy").
const dateTime = new Intl.DateTimeFormat('en-IN', { dateStyle: 'medium', timeStyle: 'short' })

/** A server date-time (UTC, ISO 8601) in the user's time zone, e.g. "15 Nov 2026, 2:30 pm". */
export const formatDateTime = (iso: string) => dateTime.format(new Date(iso))

const date = new Intl.DateTimeFormat('en-IN', { dateStyle: 'medium' })
const number = new Intl.NumberFormat('en-IN', { maximumFractionDigits: 1 })

/** The day of a server date-time, e.g. "15 Nov 2026". */
export const formatDate = (iso: string) => date.format(new Date(iso))

const day = new Intl.DateTimeFormat('en-IN', { dateStyle: 'medium', timeZone: 'UTC' })
const money = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR' })

/** A server calendar date (`2026-11-29`) as that same day in every time zone, e.g. "29 Nov 2026". */
export const formatDay = (isoDate: string) => day.format(new Date(isoDate))

/** Today in a time zone as `yyyy-mm-dd`, comparable with server calendar dates. */
export const todayIn = (timeZone: string) => new Intl.DateTimeFormat('en-CA', { timeZone }).format(new Date())

const month = new Intl.DateTimeFormat('en-IN', { month: 'short', year: 'numeric', timeZone: 'UTC' })

/** A server month (`2026-11`) as "Nov 2026". */
export const formatMonth = (yearMonth: string) => month.format(new Date(`${yearMonth}-01`))

/** The calendar date `days` after (or before) another, both `yyyy-mm-dd`. */
export const addDays = (isoDate: string, days: number) => new Date(Date.parse(isoDate) + days * 86_400_000).toISOString().slice(0, 10)

/** Rupees with lakh grouping, e.g. "₹1,23,456.00". */
export const formatMoney = (value: number) => money.format(value)

const quantity = new Intl.NumberFormat('en-IN', { maximumFractionDigits: 6 })

/** A quantity or conversion factor, up to the 6 decimals of a factor, e.g. "1,000" or "0.001". */
export const formatQuantity = (value: number) => quantity.format(value)

const unitPrice = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 4 })

/** A price per unit, which may have up to 4 decimals (an average cost), e.g. "₹57.50" or "₹0.4125". */
export const formatUnitPrice = (value: number) => unitPrice.format(value)

/** en-IN digit grouping, e.g. "1,23,456". */
export const formatNumber = (value: number) => number.format(value)

/** A size in bytes as B, KB, MB or GB. */
export function formatBytes(bytes: number) {
  const units = ['B', 'KB', 'MB', 'GB']
  const power = Math.min(units.length - 1, Math.floor(Math.log(Math.max(1, bytes)) / Math.log(1024)))
  return `${formatNumber(bytes / 1024 ** power)} ${units[power]}`
}
