import { Users } from 'lucide-react'

// Every page has its own URL so the browser's back and forward buttons move between pages.
export const PAGE_PATHS = {
  'Home': '/', 'Find a bus': '/find-a-bus', 'Bus routes': '/bus-routes', 'Ride share': '/ride-share', 'My trips': '/my-trips',
  'Profile': '/profile', 'Friends': '/friends', 'Messages': '/messages', 'Notifications': '/notifications',
  'Map': '/map', 'Favourites': '/favourites', 'Verification': '/verification', 'Admin': '/admin', 'Support': '/support',
  'My rides': '/ride-share/my', 'Lost & found': '/lost-found', 'Complaints': '/complaints',
  // F19: a commuter's saved journeys.
  'Travel preferences': '/travel-preferences',
  // F20: suggesting a missing route or stop, or a correction.
  'Route suggestions': '/route-suggestions',
  'Crowd reports': '/crowd-reports', 'My crowd reports': '/crowd-reports/my',
  // F21: choosing the account type, driver registration and verification.
  'Register': '/register', 'Driver registration': '/driver/register', 'Driver status': '/driver/status', 'Driver dashboard': '/driver/dashboard',
  'Driver verification': '/admin/driver-verification',
  // F22: the driver's console and the admin's schedule management.
  'Driver bus': '/driver/bus', 'Driver schedule': '/driver/schedule', 'Driver upcoming': '/driver/upcoming-trips', 'Driver trips': '/driver/trips',
  'Driver trip history': '/driver/trip-history', 'Driver routes': '/driver/routes', 'Driver working status': '/driver/working-status',
  'Driver statistics': '/driver/statistics', 'Driver operations': '/admin/driver-operations',
  // F23: commuters following a bus live.
  'Live tracking': '/live-tracking',
  // On-demand bus pickup: the passenger's booking page, the crew's requests and the admin's bookings and cash.
  'Book a bus': '/book-bus', 'Driver bookings': '/driver/bookings', 'Admin bookings': '/admin/bookings',
  // Bus demand heatmap for passengers, and passenger demand for drivers.
  'Demand heatmap': '/demand-heatmap', 'Driver demand': '/driver/demand',
  // Missed Boarding Assistant: waiting for a bus, reporting whether you got on, and other options if not.
  'Boarding assistant': '/boarding-assistant',
  // Bus owner / transport owner registration, its status page and the admin's verification.
  'Bus owner registration': '/bus-owner/register', 'Bus owner status': '/bus-owner/status', 'Bus owner verification': '/admin/bus-owner-verification',
  // A verified bus owner's own buses.
  'Owner buses': '/bus-owner/buses', 'Owner bus new': '/bus-owner/buses/new',
  // Live fleet tracking: the owner's buses on a map with their status and alerts.
  'Fleet tracking': '/bus-owner/fleet',
  // Fuel & expense management: fuel, running costs, revenue and profit per bus, trip and route.
  'Finance': '/bus-owner/finance',
  // Public legal pages, also linked from the Google sign-in consent screen.
  'Privacy': '/privacy', 'Terms': '/terms',
}

// The pages of the driver console (F22), all shown inside its sidebar layout.
export const DRIVER_CONSOLE_PAGES = ['Driver dashboard', 'Driver bus', 'Driver schedule', 'Driver upcoming', 'Driver trips', 'Driver trip', 'Driver trip history',
  'Driver routes', 'Driver working status', 'Driver statistics', 'Driver bookings', 'Driver demand']

// Each route also has its own page, e.g. /bus-routes/DBR-12.
export const busPath = (routeNumber) => `/bus-routes/${encodeURIComponent(routeNumber)}`

export const routeFromPath = (path) => {
  const match = path.match(/^\/bus-routes\/([^/]+)\/?$/i)
  return match ? decodeURIComponent(match[1]) : null
}

// Each ride share post has its own page too, e.g. /ride-share/3f2a…-….
export const ridePath = (rideId) => `/ride-share/${encodeURIComponent(rideId)}`

export const rideFromPath = (path) => {
  const match = path.match(/^\/ride-share\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\/?$/i)
  return match ? match[1].toLowerCase() : null
}

// Each driver application has its own admin page, e.g. /admin/driver-verification/3f2a…-….
export const driverApplicationPath = (driverId) => `/admin/driver-verification/${encodeURIComponent(driverId)}`

export const driverApplicationFromPath = (path) => {
  const match = path.match(/^\/admin\/driver-verification\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\/?$/i)
  return match ? match[1].toLowerCase() : null
}

// Each bus owner application has its own admin page, e.g. /admin/bus-owner-verification/3f2a…-….
export const busOwnerApplicationPath = (userId) => `/admin/bus-owner-verification/${encodeURIComponent(userId)}`

export const busOwnerApplicationFromPath = (path) => {
  const match = path.match(/^\/admin\/bus-owner-verification\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\/?$/i)
  return match ? match[1].toLowerCase() : null
}

// Each of a bus owner's buses has a details page and an edit page, e.g. /bus-owner/buses/3f2a…-… and …/edit.
export const ownerBusPath = (busId, edit = false) => `/bus-owner/buses/${encodeURIComponent(busId)}${edit ? '/edit' : ''}`

const ownerBusMatch = (path) => path.match(/^\/bus-owner\/buses\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})(\/edit)?\/?$/i)

export const ownerBusFromPath = (path) => ownerBusMatch(path)?.[1].toLowerCase() || null

// Each driver trip has its own page, e.g. /driver/trips/3f2a…-….
export const driverTripPath = (tripId) => `/driver/trips/${encodeURIComponent(tripId)}`

export const driverTripFromPath = (path) => {
  const match = path.match(/^\/driver\/trips\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\/?$/i)
  return match ? match[1].toLowerCase() : null
}

// The item a detail page shows: a bus route number, a ride id, a driver id or a driver trip id.
export const paramFromPath = (path) => routeFromPath(path) || rideFromPath(path) || driverApplicationFromPath(path) || driverTripFromPath(path)
  || busOwnerApplicationFromPath(path) || ownerBusFromPath(path)

export const pageFromPath = (path) => {
  if (routeFromPath(path)) return 'Bus details'
  if (rideFromPath(path)) return 'Ride details'
  if (driverApplicationFromPath(path)) return 'Driver application'
  if (driverTripFromPath(path)) return 'Driver trip'
  if (busOwnerApplicationFromPath(path)) return 'Bus owner application'
  if (ownerBusFromPath(path)) return ownerBusMatch(path)[2] ? 'Owner bus edit' : 'Owner bus'
  const clean = path.replace(/\/+$/, '').toLowerCase() || '/'
  return Object.keys(PAGE_PATHS).find((page) => PAGE_PATHS[page] === clean) || 'Home'
}

// ---- Browser history ----
// Every in-app entry carries { idx, from } in history.state: idx is how many in-app steps lie behind it (0 = the
// page this tab opened on, e.g. a link opened directly), from is the address it was opened from. The browser
// keeps history.state across reloads, so both survive a refresh. Nothing here keeps a separate stack: the
// browser's own history is the only one.
export const historyIndex = () => Number(window.history.state?.idx) || 0
export const currentUrl = () => window.location.pathname + window.location.search
// The address the current entry was opened from inside the app, or '' when there is none.
export const previousUrl = () => (historyIndex() > 0 && window.history.state?.from) || ''

// A new history entry for a real move to another page (or another search). The page being left first saves how
// far down it was, so Back returns to the same spot. Moving to the address already shown adds nothing.
export function pushEntry(url, state = {}) {
  if (url === currentUrl()) return false
  const current = window.history.state || {}
  const from = currentUrl()
  window.history.replaceState({ ...current, scrollY: window.scrollY }, '', window.location.href)
  window.history.pushState({ ...state, idx: (Number(current.idx) || 0) + 1, from }, '', url)
  return true
}

// Changes the current entry's address (redirects, tidying the address, filters typed on a page) while keeping
// what the entry already holds (its place in the history, the saved scroll position…).
export function replaceEntry(url, state = {}) {
  window.history.replaceState({ ...(window.history.state || {}), ...state }, '', url)
}

// Opens an address inside the app (e.g. a notification's "/friends" link) as normal navigation.
export const NAVIGATE_EVENT = 'sc:navigate'
export const openPath = (path) => window.dispatchEvent(new CustomEvent(NAVIGATE_EVENT, { detail: path }))

// How long the page-change loading screen stays up.
export const PAGE_LOADER_MS = 550

// The name shown while a page loads, using the wording from the menus.
export const PAGE_LOADER_NAMES = {
  'Bus details': 'Bus routes', 'Ride details': 'Ride share', 'Profile': 'Account', 'Map': 'Map & fare calculator',
  'Privacy': 'Privacy Policy', 'Terms': 'Terms of Service',
  'Favourites': 'Favourite buses', 'Verification': 'Account verification', 'Admin': 'Admin · Users', 'Support': 'Contact admin', 'Complaints': 'Complaint & Feedback',
  'Travel preferences': 'Travel preferences',
  'Route suggestions': 'Suggest a route or stop',
  'Crowd reports': 'Bus crowd & seats', 'My crowd reports': 'My crowd reports',
  'Register': 'Create account', 'Driver registration': 'Driver registration', 'Driver status': 'Driver verification status', 'Driver dashboard': 'Driver dashboard',
  'Driver verification': 'Driver verification', 'Driver application': 'Driver application',
  'Driver bus': 'My assigned bus', 'Driver schedule': "Today's schedule", 'Driver upcoming': 'Upcoming trips', 'Driver trips': 'Manage trips', 'Driver trip': 'Trip details',
  'Driver trip history': 'Trip history', 'Driver routes': 'Assigned routes', 'Driver working status': 'Working status', 'Driver statistics': 'Performance & statistics',
  'Driver operations': 'Driver schedules & trips',
  'Live tracking': 'Live bus tracking',
  'Book a bus': 'Book a bus', 'Driver bookings': 'Pickup bookings', 'Admin bookings': 'Bus bookings & cash',
  'Demand heatmap': 'Bus demand heatmap', 'Driver demand': 'Passenger demand',
  'Boarding assistant': 'Boarding assistant',
  'Bus owner registration': 'Bus owner registration', 'Bus owner status': 'Bus owner verification status',
  'Bus owner verification': 'Bus owner verification', 'Bus owner application': 'Bus owner application',
  'Owner buses': 'My buses', 'Owner bus new': 'Add new bus', 'Owner bus': 'Bus information', 'Owner bus edit': 'Edit bus',
  'Fleet tracking': 'Live fleet tracking',
  'Finance': 'Fuel & expenses',
}

// Which Admin page section a profile shortcut should scroll to.
export const ADMIN_FOCUS_KEY = 'sc_admin_focus'
