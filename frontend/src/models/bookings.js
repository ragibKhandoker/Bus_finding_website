import { apiRequest } from './api'
import { t } from './i18n'

// On-demand bus pickup bookings (Pathao-style). The server owns every rule (route matching, seats, who may do what,
// the order of steps); these helpers only ask. Fares are paid in cash to the conductor; there is no online payment.

const json = (body) => (body ? { body: JSON.stringify(body) } : {})
const post = (path, token, body) => apiRequest(path, { token, method: 'POST', ...json(body) })
const enc = encodeURIComponent

export const bookingApi = {
  // Passenger
  checkpoints: () => apiRequest('/api/stops'),
  nearestCheckpoint: (lat, lng, token) => apiRequest(`/api/bookings/nearest-checkpoint?lat=${lat}&lng=${lng}`, { token }),
  available: (pickup, destination, token) => apiRequest(`/api/bookings/available-buses?${new URLSearchParams({
    pickupName: pickup.name, pickupLat: pickup.lat, pickupLng: pickup.lng,
    destinationName: destination.name, destinationLat: destination.lat, destinationLng: destination.lng,
  })}`, { token }),
  create: (vehicleId, pickup, destination, token) => post('/api/bookings', token, { vehicleId, pickup, destination }),
  active: (token) => apiRequest('/api/bookings/active', { token }),
  get: (code, token) => apiRequest(`/api/bookings/${enc(code)}`, { token }),
  mine: (token) => apiRequest('/api/bookings/my-bookings', { token }),
  cancel: (code, reason, token) => apiRequest(`/api/bookings/${enc(code)}/cancel`, { token, method: 'PUT', ...json({ reason }) }),
  // Bus crew (driver/conductor)
  queue: (token) => apiRequest('/api/driver/bookings', { token }),
  summary: (token) => apiRequest('/api/driver/bookings/summary', { token }),
  search: (code, token) => apiRequest(`/api/driver/bookings/search/${enc(code.trim())}`, { token }),
  accept: (code, token) => post(`/api/driver/bookings/${enc(code)}/accept`, token),
  reject: (code, reason, token) => post(`/api/driver/bookings/${enc(code)}/reject`, token, { reason }),
  cancelPickup: (code, reason, token) => post(`/api/driver/bookings/${enc(code)}/cancel-pickup`, token, { reason }),
  board: (code, token) => post(`/api/driver/bookings/${enc(code)}/boarding`, token),
  confirmPayment: (code, token) => post(`/api/driver/bookings/${enc(code)}/confirm-payment`, token),
  complete: (code, token) => post(`/api/driver/bookings/${enc(code)}/complete`, token),
  // Admin
  adminList: ({ status = '', q = '', page = 1 } = {}, token) => apiRequest(`/api/admin/bookings?${new URLSearchParams({ status, q, page, pageSize: 20 })}`, { token }),
  adminActive: (token) => apiRequest('/api/admin/bookings/active', { token }),
  adminPayments: (page, token) => apiRequest(`/api/admin/bookings/payments?page=${page}&pageSize=20`, { token }),
  dailyCollections: (date, token) => apiRequest(`/api/admin/bookings/daily-collections${date ? `?date=${date}` : ''}`, { token }),
}

// How often an open booking, or the crew's list, asks the server for news (the app has no push connection).
export const BOOKING_POLL_MS = 5000

export const STATUS_LABELS = {
  PENDING: 'Waiting for the bus', ACCEPTED: 'Bus is coming', BOARDED: 'On board', COMPLETED: 'Completed',
  REJECTED: 'Not accepted', CANCELLED: 'Cancelled', EXPIRED: 'Expired',
}
export const STATUS_TONE = { PENDING: 'wait', ACCEPTED: 'go', BOARDED: 'go', COMPLETED: 'done', REJECTED: 'stop', CANCELLED: 'stop', EXPIRED: 'stop' }
export const PAYMENT_LABELS = { PENDING: 'Cash not paid yet', PAID: 'Cash paid' }
// The steps a booking goes through, for the progress line.
export const STEPS = [['PENDING', 'Requested'], ['ACCEPTED', 'Accepted'], ['BOARDED', 'Boarded'], ['COMPLETED', 'Dropped off']]
export const isActive = (status) => ['PENDING', 'ACCEPTED', 'BOARDED'].includes(status)

export const money = (value) => `৳${Number(value || 0).toLocaleString('en-US', { maximumFractionDigits: 2 })}`
export const km = (value) => (value == null ? null : value < 1 ? t('{m} m', { m: Math.round(value * 1000 / 10) * 10 }) : t('{km} km', { km: Number(value).toFixed(1) }))
export const etaText = (minutes) => (minutes == null ? null : minutes <= 1 ? t('about 1 min') : t('about {n} min', { n: minutes }))

// Checkpoints whose name contains the text, names that start with it first.
export function searchCheckpoints(list, text, limit = 8) {
  const q = (text || '').trim().toLowerCase()
  if (!q) return []
  return list
    .filter((c) => c.name.toLowerCase().includes(q) || t(c.name).toLowerCase().includes(q))
    .sort((a, b) => Number(b.name.toLowerCase().startsWith(q)) - Number(a.name.toLowerCase().startsWith(q)) || a.name.localeCompare(b.name))
    .slice(0, limit)
}

// The browser's position; rejects with a readable message. Never falls back to a made-up location.
export function currentPosition(geo = typeof navigator !== 'undefined' ? navigator.geolocation : undefined) {
  return new Promise((resolve, reject) => {
    if (!geo) { reject(new Error(t('This browser cannot share your location. Choose your pickup from the list.'))); return }
    geo.getCurrentPosition(
      ({ coords }) => resolve({ lat: coords.latitude, lng: coords.longitude }),
      (error) => reject(new Error(error?.code === 1
        ? t('Location permission was denied. Allow it in your browser settings, or choose your pickup from the list.')
        : t('Your location could not be found. Choose your pickup from the list.'))),
      { enableHighAccuracy: true, timeout: 15000, maximumAge: 30000 },
    )
  })
}
