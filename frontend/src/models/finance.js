// Fuel & expense management (bus owner): API calls, labels, money and date helpers.
//
// All money comes from the server as numbers with two decimals; totals are always worked out on the server (the form
// only previews quantity × price). Days are Dhaka days, "yyyy-MM-dd".
import { API_BASE, apiBlob, apiRequest } from './api'
import { formatNumber, getLang, t } from './i18n'

const send = (method, path, token, body) => apiRequest(path, { token, method, ...(body === undefined ? {} : { body: JSON.stringify(body) }) })
export const query = (params = {}) => {
  const q = new URLSearchParams(Object.fromEntries(Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== '' && v !== 'all')))
  return q.toString() ? `?${q}` : ''
}

export const financeApi = {
  buses: (token) => apiRequest('/api/finance/buses', { token }),
  trips: (busId, params, token) => apiRequest(`/api/finance/buses/${busId}/trips${query(params)}`, { token }),
  summary: (params, token) => apiRequest(`/api/finance/summary${query(params)}`, { token }),
  trip: (tripId, token) => apiRequest(`/api/finance/trips/${tripId}`, { token }),
  list: (kind, params, token) => apiRequest(`/api/finance/${kind}${query(params)}`, { token }),
  add: (kind, body, token) => send('POST', `/api/finance/${kind}`, token, body),
  update: (kind, id, body, token) => send('PUT', `/api/finance/${kind}/${id}`, token, body),
  remove: (kind, id, token) => send('DELETE', `/api/finance/${kind}/${id}`, token),
  receipt: (kind, id, token) => apiBlob(`/api/finance/${kind}/${id}/receipt`, { token }),
  exportCsv: (params, token) => apiBlob(`/api/finance/export${query(params)}`, { token }),
}
export const EXPORT_URL = `${API_BASE}/api/finance/export`

export const FUEL_TYPES = [
  { value: 'DIESEL', label: 'Diesel', unit: 'LITRE' },
  { value: 'CNG', label: 'CNG', unit: 'CUBIC_METRE' },
  { value: 'PETROL', label: 'Petrol / Octane', unit: 'LITRE' },
  { value: 'OTHER', label: 'Other fuel', unit: 'LITRE' },
]
export const FUEL_UNITS = { LITRE: { label: 'Litre', short: 'L' }, CUBIC_METRE: { label: 'Cubic metre (m³)', short: 'm³' } }
export const fuelTypeLabel = (v) => FUEL_TYPES.find((f) => f.value === v)?.label || v

// Operating expense categories (fuel has its own form, so it is never counted twice).
export const EXPENSE_CATEGORIES = [
  { value: 'DRIVER', label: 'Driver salary / allowance' },
  { value: 'HELPER', label: 'Helper salary / allowance' },
  { value: 'TOLL', label: 'Toll / bridge fee' },
  { value: 'MAINTENANCE', label: 'Maintenance & repair' },
  { value: 'PARKING', label: 'Parking fee' },
  { value: 'FOOD', label: 'Food & other allowances' },
  { value: 'OTHER', label: 'Other expense' },
]
// Short names for charts and summaries (fuel included).
export const CATEGORY_SHORT = { FUEL: 'Fuel', DRIVER: 'Driver', HELPER: 'Helper', TOLL: 'Toll', MAINTENANCE: 'Maintenance', PARKING: 'Parking', FOOD: 'Food', OTHER: 'Other' }
export const categoryLabel = (v) => EXPENSE_CATEGORIES.find((c) => c.value === v)?.label || CATEGORY_SHORT[v] || v

export const REVENUE_SOURCES = [
  { value: 'TICKET_CASH', label: 'Cash fares (collected on the bus)' },
  { value: 'CONTRACT', label: 'Reserved trip / contract' },
  { value: 'OTHER', label: 'Other income' },
]
export const revenueSourceLabel = (v) => (v === 'APP' ? 'App bookings' : REVENUE_SOURCES.find((s) => s.value === v)?.label || v)

export const TRIP_STATUS = { SCHEDULED: 'Scheduled', IN_PROGRESS: 'In progress', COMPLETED: 'Completed', CANCELLED: 'Cancelled', MISSED: 'Missed' }

// ---- Money ----

// ৳ with the Bangladeshi grouping (৳1,23,456.50); whole taka drop the decimals.
export function taka(value, { sign = false } = {}) {
  const n = Number(value || 0)
  const whole = Math.round(n * 100) % 100 === 0
  // en-IN has the lakh grouping (en-BD groups by thousands); bn-BD has it with Bangla digits.
  const text = Math.abs(n).toLocaleString(getLang() === 'bn' ? 'bn-BD' : 'en-IN', { minimumFractionDigits: whole ? 0 : 2, maximumFractionDigits: 2 })
  const prefix = n < 0 ? '−' : sign && n > 0 ? '+' : ''
  return `${prefix}৳${text}`
}
// A short form for chart axes: ৳12k, ৳1.2L (lakh), ৳3.4Cr (crore).
export function takaShort(value) {
  const n = Math.abs(Number(value || 0))
  const s = n >= 1e7 ? `${formatNumber(n / 1e7, { maximumFractionDigits: 1 })}Cr` : n >= 1e5 ? `${formatNumber(n / 1e5, { maximumFractionDigits: 1 })}L`
    : n >= 1e3 ? `${formatNumber(n / 1e3, { maximumFractionDigits: 1 })}k` : formatNumber(n, { maximumFractionDigits: 0 })
  return `${Number(value) < 0 ? '−' : ''}৳${s}`
}
export const quantityText = (q, unit) => `${formatNumber(q, { maximumFractionDigits: 2 })} ${FUEL_UNITS[unit]?.short || ''}`.trim()
export const percentText = (p) => (p == null ? '—' : `${formatNumber(p, { maximumFractionDigits: 1 })}%`)

// The fuel form's preview of quantity × price (the server works out the stored total the same way).
export function fuelTotal(quantity, unitPrice) {
  const q = Number(quantity)
  const p = Number(unitPrice)
  if (!(q > 0) || !(p > 0)) return null
  return Math.round(q * p * 100 + Number.EPSILON) / 100
}

// ---- Dates (Dhaka) ----

const pad = (n) => String(n).padStart(2, '0')
// Today in Dhaka as "yyyy-MM-dd" (Bangladesh has no daylight saving: UTC+6).
export function dhakaToday(now = new Date()) {
  const d = new Date(now.getTime() + 6 * 3600 * 1000)
  return `${d.getUTCFullYear()}-${pad(d.getUTCMonth() + 1)}-${pad(d.getUTCDate())}`
}
export function dhakaNowLocal(now = new Date()) {
  const d = new Date(now.getTime() + 6 * 3600 * 1000)
  return `${dhakaToday(now)}T${pad(d.getUTCHours())}:${pad(d.getUTCMinutes())}`
}
const parse = (day) => new Date(`${day}T00:00:00Z`)
const fmt = (d) => `${d.getUTCFullYear()}-${pad(d.getUTCMonth() + 1)}-${pad(d.getUTCDate())}`
export const addDays = (day, n) => { const d = parse(day); d.setUTCDate(d.getUTCDate() + n); return fmt(d) }

export const PERIODS = [
  { key: 'today', label: 'Today' },
  { key: '7d', label: 'Last 7 days' },
  { key: 'month', label: 'This month' },
  { key: 'lastMonth', label: 'Last month' },
  { key: 'custom', label: 'Custom range' },
]
// The days a period covers, as { from, to }.
export function periodRange(key, today = dhakaToday(), custom = {}) {
  const d = parse(today)
  const monthStart = `${d.getUTCFullYear()}-${pad(d.getUTCMonth() + 1)}-01`
  switch (key) {
    case 'today': return { from: today, to: today }
    case '7d': return { from: addDays(today, -6), to: today }
    case 'lastMonth': {
      const end = addDays(monthStart, -1)
      return { from: `${end.slice(0, 7)}-01`, to: end }
    }
    case 'week': return { from: addDays(today, -((d.getUTCDay() + 1) % 7)), to: today } // Bangladesh weeks start on Saturday
    case 'custom': return { from: custom.from || monthStart, to: custom.to || today }
    case 'month': return { from: monthStart, to: today }
    // No period chosen: everything, as far back as one request may go (3 × 366 days).
    default: return { from: addDays(today, -(3 * 366 - 1)), to: today }
  }
}

const MONTHS_EN = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec']
export const monthLabel = (ym, long = false) => {
  const [y, m] = ym.split('-').map(Number)
  return long ? `${t(MONTHS_EN[m - 1])} ${formatNumber(y, { useGrouping: false })}` : t(MONTHS_EN[m - 1])
}
export const dayText = (day) => (day ? new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' }).format(parse(day)) : '—')
export const dateTimeText = (iso) => (iso ? new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Dhaka', day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' }).format(new Date(iso)) : '—')
// A stored UTC time as the "yyyy-MM-ddTHH:mm" a datetime-local field shows (Dhaka time).
export const toLocalInput = (iso) => (iso ? dhakaNowLocal(new Date(iso)) : '')

// Saves a CSV report as a file.
export async function downloadCsv(params, token) {
  const blob = await financeApi.exportCsv(params, token)
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = `smartcommute-${params.kind}-${params.from}-${params.to}.csv`
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(url), 2000)
}

// The checks the forms make before sending (the server checks the same and more).
export function fuelProblems(f) {
  const p = {}
  if (!f.busId) p.busId = t('Choose the bus.')
  if (!f.fuelType) p.fuelType = t('Choose the fuel type.')
  if (!(Number(f.quantity) > 0)) p.quantity = t('Enter the quantity.')
  else if (Number(f.quantity) > 2000) p.quantity = t('That is more than one bus can take. Check the quantity.')
  if (!(Number(f.unitPrice) > 0)) p.unitPrice = t('Enter the price per unit.')
  if (!f.purchasedAt) p.purchasedAt = t('Enter the purchase date and time.')
  if ((f.stationName || '').trim().length < 2) p.stationName = t('Enter the fuel station name.')
  return p
}
export function amountProblems(f, dateKey) {
  const p = {}
  if (!f.busId) p.busId = t('Choose the bus.')
  if ('category' in f && !f.category) p.category = t('Choose the expense category.')
  if ('source' in f && !f.source) p.source = t('Choose where the money came from.')
  if (!(Number(f.amount) > 0)) p.amount = t('Enter an amount greater than ৳0.')
  if (!f[dateKey]) p[dateKey] = t('Enter the date.')
  if (f.category === 'OTHER' && !(f.description || '').trim()) p.description = t('Describe what an “Other” expense was for.')
  return p
}
