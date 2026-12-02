import { apiRequest } from './api'
import { formatNumber, t } from './i18n'

// F20 Missed Boarding Assistant: calls to the server and the words shown for its values. Every number comes from the
// server; a probability is only shown when the server gives one (mode "predicted"), never worked out here.

const q = (params) => {
  const s = new URLSearchParams(Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== ''))
  return s.toString() ? `?${s}` : ''
}
const send = (method, path, token, body) => apiRequest(path, { token, method, ...(body === undefined ? {} : { body: JSON.stringify(body) }) })

export const boardingApi = {
  current: (token) => apiRequest('/api/boarding/sessions/current', { token }),
  start: (body, token) => send('POST', '/api/boarding/sessions', token, body),
  cancel: (id, token) => send('POST', `/api/boarding/sessions/${id}/cancel`, token),
  setNotify: (id, notifyOnApproach, token) => send('POST', `/api/boarding/sessions/${id}/notify`, token, { notifyOnApproach }),
  report: (body, token) => send('POST', '/api/boarding/reports', token, body),
  prediction: (busId, stopId, token) => apiRequest(`/api/boarding/predictions${q({ busId, stopId })}`, { token }),
  suggestions: (busId, stopId, direction, token) => apiRequest(`/api/boarding/suggestions${q({ busId, stopId, direction })}`, { token }),
  hardTimes: (busId, token) => apiRequest(`/api/boarding/insights/hard-times${q({ busId })}`, { token }),
}

export const OUTCOME = { boarded: 'BOARDED', failed: 'COULD_NOT_BOARD' }

export const REASONS = [
  { value: 'CROWDED', label: 'Too crowded', hint: 'There was no room to get on.' },
  { value: 'DID_NOT_STOP', label: "Bus didn't stop", hint: 'It passed the stop without stopping.' },
  { value: 'OTHER', label: 'Other', hint: 'Something else stopped me.' },
]

export const CROWD_CHOICES = [
  { value: 'LOW', label: 'Not crowded' },
  { value: 'MEDIUM', label: 'Some standing' },
  { value: 'HIGH', label: 'Packed' },
]

export const DAY_TYPES = { WORKDAY: 'Sun–Thu', FRIDAY: 'Friday', SATURDAY: 'Saturday', HOLIDAY: 'Public holiday' }

export const CONFIDENCE_LABEL = { Low: 'Low confidence', Medium: 'Medium confidence', High: 'High confidence' }

export const BASIS_LABEL = {
  this_hour: 'From reports at this hour on similar days',
  nearby_hours: 'From reports around this hour on similar days',
  all_times: 'From reports at all times at this stop',
}

// The stops a commuter can wait at in a direction: every stop except the last one in that direction.
export const boardableStops = (route, direction) => {
  const stops = [...(route?.stops || [])].sort((a, b) => a.order - b.order)
  return direction === 'RETURN' ? stops.slice(1) : stops.slice(0, -1)
}

// "Towards Demra Staff Quarter" for each direction the route runs.
export const directionsOf = (route) => {
  const stops = [...(route?.stops || [])].sort((a, b) => a.order - b.order)
  if (stops.length < 2) return []
  const list = [{ value: 'FORWARD', towards: stops[stops.length - 1].name }]
  if (route.runsBothWays !== false) list.push({ value: 'RETURN', towards: stops[0].name })
  return list
}

// "just now", "5 min ago", "2 h ago", or a date.
export function ago(value, now = Date.now()) {
  if (!value) return ''
  const minutes = Math.round((now - new Date(value).getTime()) / 60000)
  if (minutes < 1) return t('just now')
  if (minutes < 60) return t('{n} min ago', { n: formatNumber(minutes) })
  const hours = Math.round(minutes / 60)
  if (hours < 48) return t('{n} h ago', { n: formatNumber(hours) })
  return new Date(value).toLocaleDateString()
}

export const hourLabel = (hour) => {
  const h = ((hour % 24) + 24) % 24
  return `${h % 12 === 0 ? 12 : h % 12} ${h < 12 ? 'AM' : 'PM'}`
}

export const walkLabel = (km) => km < 1 ? t('{m} m', { m: formatNumber(Math.round(km * 1000 / 10) * 10) }) : t('{km} km', { km: formatNumber(km, { maximumFractionDigits: 1 }) })

// The tone of a probability, for colour only (the number and words are always shown too).
export const chanceTone = (probability) => probability == null ? 'none' : probability >= 75 ? 'good' : probability >= 50 ? 'fair' : 'poor'
