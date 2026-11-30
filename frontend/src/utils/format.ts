const locale = 'en-US'
const currency = (import.meta.env.VITE_CURRENCY as string | undefined) ?? 'USD'

const currencyFormatter = new Intl.NumberFormat(locale, { style: 'currency', currency })
const compactCurrencyFormatter = new Intl.NumberFormat(locale, {
  style: 'currency',
  currency,
  notation: 'compact',
  maximumFractionDigits: 1,
})
const numberFormatter = new Intl.NumberFormat(locale)
const dateFormatter = new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeZone: 'UTC' })
const dateTimeFormatter = new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short' })
const shortDateFormatter = new Intl.DateTimeFormat(locale, { month: 'short', day: 'numeric', timeZone: 'UTC' })
const monthFormatter = new Intl.DateTimeFormat(locale, { month: 'short', year: 'numeric', timeZone: 'UTC' })

/** Display only: the API returns plain decimal amounts without a currency. */
export const formatCurrency = (amount: number) => currencyFormatter.format(amount)
export const formatCompactCurrency = (amount: number) => compactCurrencyFormatter.format(amount)
export const formatNumber = (value: number) => numberFormatter.format(value)

/** UTC timestamps from the API, shown in the viewer's local time. */
export const formatDateTime = (iso: string) => dateTimeFormatter.format(new Date(iso))

/** A UTC calendar date (`yyyy-MM-dd` or an ISO timestamp), shown without time-zone shifting. */
export const formatDate = (isoDate: string) => dateFormatter.format(new Date(isoDate))
export const formatShortDate = (isoDate: string) => shortDateFormatter.format(new Date(isoDate))
export const formatMonth = (isoDate: string) => monthFormatter.format(new Date(isoDate))

/** Today's date in UTC as `yyyy-MM-dd`, matching the API's UTC date filters. */
export function utcToday(): Date {
  const now = new Date()
  return new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate()))
}

export const toIsoDate = (date: Date) => date.toISOString().slice(0, 10)

export function addUtcDays(date: Date, days: number): Date {
  const result = new Date(date)
  result.setUTCDate(result.getUTCDate() + days)
  return result
}

export function initials(firstName: string, lastName: string): string {
  return `${firstName.charAt(0)}${lastName.charAt(0)}`.toUpperCase() || '?'
}
