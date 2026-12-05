// Live fleet tracking (bus owner): API calls, status labels and the real-time connection.
//
// The dashboard loads the fleet once over REST, then keeps it current with pushes from the server's SignalR hub
// (/hubs/fleet): "busUpdated" carries one bus's new snapshot, "alert" a new or changed alert. If the hub cannot be
// reached (or drops), the page falls back to reloading every POLL_MS and reloads everything when it reconnects, so a
// missed push only ever delays an update.
import { API_BASE, apiRequest } from './api'
import { t } from './i18n'

const send = (method, path, token, body) => apiRequest(path, { token, method, ...(body === undefined ? {} : { body: JSON.stringify(body) }) })
const query = (params = {}) => {
  const q = new URLSearchParams(Object.fromEntries(Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== '')))
  return q.toString() ? `?${q}` : ''
}

export const fleetApi = {
  buses: (token) => apiRequest('/api/tracking/owner/buses', { token }),
  bus: (busId, token) => apiRequest(`/api/tracking/bus/${busId}`, { token }),
  history: (busId, params, token) => apiRequest(`/api/tracking/bus/${busId}/history${query(params)}`, { token }),
  alerts: (params, token) => apiRequest(`/api/tracking/alerts${query(params)}`, { token }),
  resolve: (alertId, token) => send('PATCH', `/api/tracking/alerts/${alertId}/resolve`, token),
  requestDriver: (busId, contact, token) => send('PUT', `/api/tracking/bus/${busId}/driver`, token, { contact }),
  removeDriver: (busId, token) => send('DELETE', `/api/tracking/bus/${busId}/driver`, token),
  // The driver's side.
  driverLinks: (token) => apiRequest('/api/tracking/driver/links', { token }),
  respond: (busId, accept, token) => send('POST', `/api/tracking/driver/links/${busId}/respond`, token, { accept }),
  leave: (busId, token) => send('DELETE', `/api/tracking/driver/links/${busId}`, token),
}

// The bus to select when the dashboard opens (set by "Track live" on a bus page).
export const FLEET_SELECT_KEY = 'sc_fleet_select'

// How often the page reloads the fleet while the live connection is down.
export const POLL_MS = 15000

// Each status: its label, a one-line explanation, and the CSS tone used for its marker, badge and card.
export const FLEET_STATUS = {
  RUNNING: { label: 'Running', text: 'Moving on its trip', tone: 'running' },
  STOPPED: { label: 'Stopped', text: 'Has not moved for a few minutes', tone: 'stopped' },
  DELAYED: { label: 'Delayed', text: 'Behind its schedule', tone: 'delayed' },
  GPS_OFFLINE: { label: 'GPS offline', text: 'No recent location from the driver', tone: 'offline' },
  SCHEDULED: { label: 'Scheduled', text: 'Trip not started yet', tone: 'idle' },
  IDLE: { label: 'Not on a trip', text: 'No trip in progress', tone: 'idle' },
  NO_DRIVER: { label: 'No driver', text: 'Link a driver to follow this bus', tone: 'idle' },
}
export const statusOf = (status) => FLEET_STATUS[status] || FLEET_STATUS.IDLE

// The statistics cards, in order.
export const FLEET_CARDS = [
  { key: 'total', label: 'Total buses' },
  { key: 'running', label: 'Running', status: 'RUNNING' },
  { key: 'stopped', label: 'Stopped', status: 'STOPPED' },
  { key: 'delayed', label: 'Delayed', status: 'DELAYED' },
  { key: 'gpsOffline', label: 'GPS offline', status: 'GPS_OFFLINE' },
]

// The filter chips: everything, each live status, and buses that are not out.
export const FLEET_FILTERS = [
  { key: 'all', label: 'All' },
  { key: 'RUNNING', label: 'Running' },
  { key: 'STOPPED', label: 'Stopped' },
  { key: 'DELAYED', label: 'Delayed' },
  { key: 'GPS_OFFLINE', label: 'GPS offline' },
  { key: 'parked', label: 'Not out' },
]
const PARKED = ['SCHEDULED', 'IDLE', 'NO_DRIVER']
export const matchesFilter = (bus, filter) => filter === 'all' || (filter === 'parked' ? PARKED.includes(bus.status) : bus.status === filter)

export const ALERT_TYPES = {
  ROUTE_DEVIATION: { label: 'Route deviation', tone: 'danger' },
  GPS_OFFLINE: { label: 'GPS offline', tone: 'offline' },
  DELAYED: { label: 'Delayed', tone: 'warning' },
}

// Counts for the statistics cards, from the list the page holds (so pushed updates change them at once).
export function fleetStats(buses) {
  const count = (status) => buses.filter((b) => b.status === status).length
  return { total: buses.length, running: count('RUNNING'), stopped: count('STOPPED'), delayed: count('DELAYED'), gpsOffline: count('GPS_OFFLINE') }
}

// Puts a pushed bus snapshot into the list (replacing the old one, or adding it).
export function mergeBus(buses, bus) {
  const at = buses.findIndex((b) => b.id === bus.id)
  if (at === -1) return [...buses, bus]
  const next = buses.slice()
  next[at] = bus
  return next
}

export function mergeAlert(alerts, alert) {
  const at = alerts.findIndex((a) => a.id === alert.id)
  if (at === -1) return [alert, ...alerts]
  const next = alerts.slice()
  next[at] = alert
  return next
}

export const metres = (m) => (m == null ? '—' : m >= 1000 ? t('{n} km', { n: (m / 1000).toFixed(1) }) : t('{n} m', { n: Math.round(m) }))
export const speedText = (kmh) => (kmh == null ? '—' : t('{n} km/h', { n: Math.round(kmh) }))
export const clockText = (iso) => (iso ? new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Dhaka', hour: '2-digit', minute: '2-digit' }).format(new Date(iso)) : '—')
export const dateTimeText = (iso) => (iso ? new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Dhaka', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' }).format(new Date(iso)) : '—')

// Seconds since an ISO time, using the server's clock offset so a phone with the wrong time still shows the right age.
export const secondsSince = (iso, offsetMs = 0) => (iso ? Math.max(0, (Date.now() + offsetMs - new Date(iso).getTime()) / 1000) : null)

// Opens the live connection. Calls onBus(bus) and onAlert(alert) for pushes and onState('live' | 'reconnecting' |
// 'offline') when the connection changes. Returns a function that closes it. The SignalR library is loaded only here,
// so it is not part of any other page.
export function connectFleet(token, { onBus, onAlert, onState }) {
  let connection = null
  let closed = false
  let retryTimer = null
  const state = (s) => { if (!closed) onState?.(s) }

  const open = async () => {
    try {
      const signalR = await import('@microsoft/signalr')
      if (closed) return
      connection = new signalR.HubConnectionBuilder()
        // WebSockets straight away: no negotiate request, so no cross-origin preflight between the site and the API.
        .withUrl(`${API_BASE}/hubs/fleet`, { accessTokenFactory: () => token, skipNegotiation: true, transport: signalR.HttpTransportType.WebSockets })
        .withAutomaticReconnect([0, 2000, 5000, 10000, 20000, 30000])
        .configureLogging(signalR.LogLevel.None)
        .build()
      connection.on('busUpdated', (bus) => onBus?.(bus))
      connection.on('alert', (alert) => onAlert?.(alert))
      connection.onreconnecting(() => state('reconnecting'))
      connection.onreconnected(() => state('live'))
      connection.onclose(() => {
        state('offline')
        // Automatic reconnect gave up (or never started): try again from scratch in a while.
        if (!closed) retryTimer = setTimeout(open, 30000)
      })
      await connection.start()
      state('live')
    } catch {
      state('offline')
      if (!closed) retryTimer = setTimeout(open, 30000)
    }
  }
  open()
  return () => {
    closed = true
    clearTimeout(retryTimer)
    connection?.stop().catch(() => {})
  }
}
