
// Fired after boarding or ending a trip, so every open panel (bus page, trips page, wallet) reloads.
export const TRIP_CHANGED_EVENT = 'smartcommute:trip-changed'

export const announceTripChange = () => window.dispatchEvent(new Event(TRIP_CHANGED_EVENT))

// Fired the moment the rider taps End trip, so every running trip clock stops right then instead of ticking on
// while the server answers. `at` is the local time of the tap; null starts the clocks again (ending failed).
export const TRIP_ENDING_EVENT = 'smartcommute:trip-ending'
export const announceTripEnding = (at) => window.dispatchEvent(new CustomEvent(TRIP_ENDING_EVENT, { detail: { at } }))

export const stopsOf = (route) => [...(route?.stops || [])].sort((a, b) => (a.order ?? 0) - (b.order ?? 0)).map((stop) => stop.name)

// Stops the rider can get off at, given where they got on: every other stop, or only later ones on a one-way route.
export const destinationsFrom = (stops, source, runsBothWays) => {
  const from = stops.indexOf(source)
  return stops.filter((stop, index) => index !== from && (runsBothWays !== false || index > from))
}
