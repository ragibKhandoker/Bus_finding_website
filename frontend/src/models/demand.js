import { apiRequest } from './api'
import { t } from './i18n'

// Bus demand heatmap and predictions. Every number comes from the server, counted from real pickup bookings and
// boardings; nothing here invents a location, a demand value or a forecast.

const q = (params) => {
  const s = new URLSearchParams(Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== ''))
  return s.toString() ? `?${s}` : ''
}

export const demandApi = {
  heatmap: ({ time, range, routeId, bounds }, token) => apiRequest(`/api/demand/heatmap${q({
    time, range, routeId, ...(bounds ? { south: bounds.south, west: bounds.west, north: bounds.north, east: bounds.east } : {}),
  })}`, { token }),
  checkpoint: (id, { time, range }, token) => apiRequest(`/api/demand/checkpoints/${encodeURIComponent(id)}${q({ time, range })}`, { token }),
  route: (routeId, { time, range }, token) => apiRequest(`/api/demand/routes/${encodeURIComponent(routeId)}${q({ time, range })}`, { token }),
  trends: ({ time, range, routeId }, token) => apiRequest(`/api/demand/trends${q({ time, range, routeId })}`, { token }),
  predictions: ({ routeId, checkpointId, name }, token) => apiRequest(`/api/demand/predictions${q({ routeId, checkpointId, name })}`, { token }),
  search: (query, token) => apiRequest(`/api/demand/search${q({ query })}`, { token }),
  // Places that are not bus stops (areas, roads): the app's Dhaka-only place search, sent when the user presses Enter.
  places: (query, token) => apiRequest(`/api/geocoding/search${q({ q: query, limit: 5, dhaka: 'true' })}`, { token }),
  // Driver only
  nearby: ({ lat, lng, time, range }, token) => apiRequest(`/api/driver/demand/nearby${q({ lat, lng, time, range })}`, { token }),
  assignedRoutes: ({ time, range }, token) => apiRequest(`/api/driver/demand/assigned-route${q({ time, range })}`, { token }),
}

export const DHAKA_CENTER = { lat: 23.7808, lng: 90.4093 }

// No time picked means all day (the server's 'all'); 'current' is the last 2 hours.
export const TIME_FILTERS = [['current', 'Right now'], ['morning', 'Morning (6–10 AM)'], ['midday', 'Midday (10 AM–4 PM)'],
  ['evening', 'Evening (4–8 PM)'], ['night', 'Night (8 PM–12 AM)']]
export const RANGE_FILTERS = [['today', 'Today'], ['7d', 'Last 7 days'], ['30d', 'Last 30 days']]

// The four demand levels, highest first. The colours were checked for colour-blind readers (light and dark); every
// level is also told by its label and by the size of its circle, never by colour alone.
export const LEVELS = [
  ['very-high', 'Very high demand'], ['high', 'High demand'], ['medium', 'Medium demand'], ['low', 'Low demand'],
]
export const LEVEL_LABEL = Object.fromEntries([...LEVELS, ['none', 'No demand recorded']])
const LIGHT = { 'very-high': '#a61b1b', high: '#ef7d0d', medium: '#f2c200', low: '#2e7d32', none: '#8a9a92' }
const DARK = { 'very-high': '#d93636', high: '#ff9a2e', medium: '#ffeb70', low: '#3fb57a', none: '#6b7a73' }
const isDark = () => typeof document !== 'undefined' && ['dark', 'night'].includes(document.documentElement.dataset.theme)
export const levelColor = (level) => (isDark() ? DARK : LIGHT)[level] || LIGHT.none
// Circle size on the map grows with the level, so the heatmap still reads without colour.
export const LEVEL_RADIUS = { 'very-high': 15, high: 12, medium: 9, low: 7, none: 4 }
// Every other kind of mark has its own look, so nothing on the map is mistaken for something else. The map
// (DemandMap.jsx) and its legend (DemandHeatmap.jsx) both use these.
//   quiet stop: a small hollow white dot (a bus stop with no bookings yet)
//   selected:   the stop you tapped, ringed in black with its name shown
//   me:         a blue dot (your GPS position)
//   place:      a purple map pin (the place you searched)
export const MARKS = { quietFill: '#ffffff', quietStroke: '#56665e', selected: '#111827', me: '#2467d1', place: '#7c3aed' }

export const hourLabel = (h) => (h == null ? null : `${((h + 11) % 12) + 1} ${h < 12 ? 'AM' : 'PM'}`)
export const hourRange = (h) => (h == null ? null : `${hourLabel(h)}–${hourLabel((h + 1) % 24)}`)

// The browser's position. Rejects with a readable message; never falls back to a made-up place.
export function locate(geo = typeof navigator !== 'undefined' ? navigator.geolocation : undefined) {
  return new Promise((resolve, reject) => {
    if (!geo) { reject(Object.assign(new Error(t('This browser cannot share your location. Search a place instead.')), { code: 'unsupported' })); return }
    geo.getCurrentPosition(
      ({ coords }) => resolve({ lat: coords.latitude, lng: coords.longitude }),
      (e) => reject(Object.assign(new Error(e?.code === 1
        ? t('Location permission is off. To use it, allow location for this site in your browser settings (the lock icon next to the address), then press My location.')
        : e?.code === 3 ? t('Finding your location took too long. Press My location to try again, or search a place.')
          : t('Your location could not be found. Search a place instead.')), { code: e?.code })),
      { enableHighAccuracy: true, timeout: 12000, maximumAge: 60000 },
    )
  })
}

// A position counts as in Dhaka inside this box; outside it the map stays on Dhaka.
export const inDhaka = (p) => p && p.lat >= 23.6 && p.lat <= 23.95 && p.lng >= 90.2 && p.lng <= 90.6
