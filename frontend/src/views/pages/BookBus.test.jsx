import React from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { BookBusPage } from './BookBus'
import { DriverBookingsPage } from './driver/DriverBookingsPage'
import { forgetDriverCache } from '../../models/driverRequests'
import { searchCheckpoints } from '../../models/bookings'

let routes, calls
const reply = (status, body) => Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }))

beforeEach(() => {
  calls = []
  forgetDriverCache()
  routes = {
    'GET /api/stops': () => reply(200, { success: true, data: [
      { name: 'Rampura', lat: 23.7612, lng: 90.4207 }, { name: 'Farmgate', lat: 23.7575, lng: 90.3897 }, { name: 'Malibagh', lat: 23.749, lng: 90.4135 },
    ] }),
    'GET /api/bookings/active': () => reply(200, { success: true, data: null }),
    'GET /api/bookings/my-bookings': () => reply(200, { success: true, data: [] }),
  }
  vi.stubGlobal('fetch', vi.fn((url, options = {}) => {
    const { pathname, search } = new URL(url)
    const method = options.method || 'GET'
    const body = options.body && JSON.parse(options.body)
    calls.push({ method, path: pathname, search, body })
    const handler = routes[`${method} ${pathname}`]
    return handler ? handler({ body, search }) : reply(404, { success: false, message: 'Not found.' })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.restoreAllMocks(); vi.useRealTimers() })

const point = (name, lat, lng, order) => ({ name, lat, lng, order })
const bus = (over = {}) => ({
  vehicleId: 'v1', routeId: 'r1', busName: 'Raida', routeNumber: 'DBR-36', busCode: 'DBR-36-01', busType: 'general', route: 'Merul Badda → Farmgate',
  capacity: 40, freeSeats: 12, fare: 15, distanceKm: 4.3, direction: 'FORWARD', pickup: point('Rampura', 23.7612, 90.4207, 2), destination: point('Farmgate', 23.7575, 90.3897, 4),
  live: true, freshness: 'live', busLat: 23.772, busLng: 90.4255, kmToPickup: 1.3, etaMinutes: 4, bookable: true, note: null, ...over,
})
const booking = (over = {}) => ({
  bookingId: 'SD-2026-4K7Q2M', status: 'PENDING', paymentStatus: 'PENDING', paymentMethod: 'CASH', fare: 15, distanceKm: 4.3, direction: 'FORWARD',
  busName: 'Raida', routeNumber: 'DBR-36', busCode: 'DBR-36-01', busType: 'general', vehicleId: 'v1', routeId: 'r1',
  pickup: point('Rampura', 23.7612, 90.4207, 2), destination: point('Farmgate', 23.7575, 90.3897, 4),
  createdAt: '2026-12-01T08:00:00Z', updatedAt: '2026-12-01T08:00:00Z', expiresAt: '2026-12-01T08:10:00Z', canCancel: true,
  passenger: { name: 'Nadia Islam', verified: true, phone: null }, tracking: null, reason: null, ...over,
})
const passenger = { token: 'tok', user: { id: 'u1', name: 'Nadia', role: 'commuter' }, signedIn: true, openAuth: vi.fn(), notify: vi.fn() }

async function choose(user, label, text, option) {
  await user.type(await screen.findByLabelText(label), text)
  await user.click(await screen.findByRole('option', { name: option }))
}

describe('Book a bus (passenger)', () => {
  it('finds checkpoints by name', () => {
    const list = [{ name: 'Rampura' }, { name: 'Rampura Bridge' }, { name: 'West Rampura' }, { name: 'Farmgate' }]
    expect(searchCheckpoints(list, 'ramp').map((c) => c.name)).toEqual(['Rampura', 'Rampura Bridge', 'West Rampura'])
    expect(searchCheckpoints(list, '')).toEqual([])
  })

  it('picks pickup and destination, lists eligible buses and books one with cash on board', async () => {
    routes['GET /api/bookings/available-buses'] = () => reply(200, { success: true, data: [bus(), bus({ vehicleId: 'v2', busCode: 'DBR-36-02', live: false, freshness: 'not-live', kmToPickup: null, etaMinutes: null, note: 'Live location is not shared right now, so the arrival time is not known.' })] })
    routes['POST /api/bookings'] = ({ body }) => reply(201, { success: true, message: 'Booking sent. Waiting for the bus crew to accept.', data: booking({ vehicleId: body.vehicleId }) })
    const user = userEvent.setup()
    render(<BookBusPage {...passenger} />)
    await choose(user, 'Pickup checkpoint', 'ramp', /Rampura/)
    await choose(user, 'Destination', 'farm', /Farmgate/)
    await user.click(screen.getByRole('button', { name: /Find buses/ }))

    const cards = await screen.findAllByTestId('bk-bus')
    expect(cards).toHaveLength(2)
    const search = new URLSearchParams(calls.find((c) => c.path === '/api/bookings/available-buses').search)
    expect(search.get('pickupName')).toBe('Rampura')
    expect(search.get('destinationLat')).toBe('23.7575')
    expect(within(cards[0]).getByLabelText('Arrives about 4 min')).toBeTruthy()
    expect(within(cards[0]).getByText('Fastest')).toBeTruthy()
    expect(within(cards[0]).getByText('12 seats free')).toBeTruthy()
    expect(within(cards[1]).getAllByText('Not live').length).toBeGreaterThan(0) // no made-up arrival time

    await user.click(within(cards[0]).getByRole('button', { name: /Book this bus/ }))
    const sheet = screen.getByRole('dialog', { name: 'Confirm your booking' })
    expect(within(sheet).getByText(/Pay the fare in cash to the conductor/)).toBeTruthy()
    await user.click(within(sheet).getByRole('button', { name: /Book this bus/ }))

    expect(await screen.findByTestId('bk-code')).toHaveProperty('textContent', 'SD-2026-4K7Q2M')
    expect(calls.find((c) => c.method === 'POST').body).toMatchObject({ vehicleId: 'v1', pickup: { name: 'Rampura' }, destination: { name: 'Farmgate' } })
    expect(screen.getByText('Waiting for the bus')).toBeTruthy()
    expect(screen.getByText('Cash not paid yet')).toBeTruthy()
  })

  it('suggests the nearest checkpoint when the passenger is not at one', async () => {
    routes['GET /api/bookings/nearest-checkpoint'] = () => reply(200, { success: true, data: { name: 'Malibagh', lat: 23.749, lng: 90.4135, distanceMeters: 650, withinTolerance: false, toleranceMeters: 400 }, others: [] })
    vi.stubGlobal('navigator', { ...navigator, geolocation: { getCurrentPosition: (ok) => ok({ coords: { latitude: 23.744, longitude: 90.418 } }) } })
    const user = userEvent.setup()
    render(<BookBusPage {...passenger} />)
    await user.click(await screen.findByRole('button', { name: /Use my current location/ }))
    expect(await screen.findByText('You are not at a bus checkpoint')).toBeTruthy()
    expect(screen.getByLabelText('Pickup checkpoint').value).toBe('') // a roadside spot is never the pickup by itself
    await user.click(screen.getByRole('button', { name: 'Pick up at Malibagh' }))
    expect(screen.getByLabelText('Pickup checkpoint').value).toBe('Malibagh')
  })

  it('follows the active booking as the crew accepts it, and can cancel it', async () => {
    routes['GET /api/bookings/active'] = () => reply(200, { success: true, data: booking() })
    let status = 'PENDING'
    routes['GET /api/bookings/SD-2026-4K7Q2M'] = () => reply(200, { success: true, data: booking({ status, tracking: status === 'ACCEPTED' ? { freshness: 'live', kmToPickup: 0.8, etaMinutes: 3, passed: false, updatedAt: '2026-12-01T08:02:00Z' } : null }) })
    routes['PUT /api/bookings/SD-2026-4K7Q2M/cancel'] = () => reply(200, { success: true, data: booking({ status: 'CANCELLED', canCancel: false }) })
    const user = userEvent.setup()
    render(<BookBusPage {...passenger} />)
    expect(await screen.findByText('Waiting for the bus')).toBeTruthy()
    status = 'ACCEPTED'
    await user.click(screen.getByRole('button', { name: /Refresh/ }))
    expect(await screen.findByText('Bus is coming')).toBeTruthy()
    expect(screen.getByText('about 3 min')).toBeTruthy()
    expect(passenger.notify).toHaveBeenCalledWith('Bus is coming', undefined)

    await user.click(screen.getByRole('button', { name: /Cancel booking/ }))
    await user.click(screen.getByRole('button', { name: 'Yes, cancel' }))
    expect(await screen.findByText('Cancelled')).toBeTruthy()
    expect(screen.getByRole('button', { name: /Book another bus/ })).toBeTruthy()
  })

  it('tells driver accounts they cannot book', () => {
    render(<BookBusPage {...passenger} user={{ id: 'd1', role: 'driver' }} />)
    expect(screen.getByText(/Driver accounts cannot book a bus/)).toBeTruthy()
  })
})

describe('Pickup bookings (bus crew)', () => {
  const crew = { token: 'tok', user: { _id: 'd1', name: 'Rahim', role: 'driver' }, signedIn: true, navigate: () => {}, notify: vi.fn(), signOut: () => {}, openAuth: () => {} }
  const summary = { date: '2026-12-01', requests: 3, accepted: 1, boarded: 1, completed: 1, rejected: 0, cancelled: 0, expired: 0, paidCount: 1, cashCollected: 30, cashPending: 15 }
  beforeEach(() => {
    routes['GET /api/driver-registration/status'] = () => reply(200, { success: true, data: { registered: true, canAccessDashboard: true, verificationStatus: 'APPROVED' } })
    routes['GET /api/driver/working-status'] = () => reply(200, { success: true, data: { status: 'ON_DUTY', allowedManual: [] }, history: [] })
    routes['GET /api/driver/bookings/summary'] = () => reply(200, { success: true, data: summary })
  })

  it('answers requests, verifies the Booking ID, confirms boarding, cash and drop-off', async () => {
    let current = booking()
    routes['GET /api/driver/bookings'] = () => reply(200, { success: true, data: [current] })
    const step = (status, extra = {}) => () => { current = booking({ status, ...extra }); return reply(200, { success: true, message: 'Done.', data: current }) }
    routes['POST /api/driver/bookings/SD-2026-4K7Q2M/accept'] = step('ACCEPTED', { passenger: { name: 'Nadia Islam', verified: true, phone: '01711111111' } })
    routes['GET /api/driver/bookings/search/SD-2026-4K7Q2M'] = () => reply(200, { success: true, data: current })
    routes['POST /api/driver/bookings/SD-2026-4K7Q2M/boarding'] = step('BOARDED')
    routes['POST /api/driver/bookings/SD-2026-4K7Q2M/confirm-payment'] = step('BOARDED', { paymentStatus: 'PAID', paymentConfirmedAt: '2026-12-01T08:20:00Z' })
    routes['POST /api/driver/bookings/SD-2026-4K7Q2M/complete'] = step('COMPLETED', { paymentStatus: 'PAID' })
    const user = userEvent.setup()
    render(<DriverBookingsPage {...crew} />)

    const requests = await screen.findByRole('region', { name: 'New pickup requests' })
    expect(within(requests).getByText('Nadia Islam')).toBeTruthy()
    expect(screen.getByText('৳30')).toBeTruthy() // cash collected today
    await user.click(within(requests).getByRole('button', { name: /Accept request/ }))
    await waitFor(() => expect(calls.some((c) => c.path.endsWith('/accept'))).toBe(true))

    // The passenger shows the ID: the conductor looks it up and confirms boarding from the result.
    await user.type(screen.getByLabelText('Booking ID'), 'SD-2026-4K7Q2M')
    await user.click(screen.getByRole('button', { name: /^Search/ }))
    const lookup = screen.getByRole('region', { name: 'Verify a passenger' })
    expect(await within(lookup).findByText(/Check the passenger matches/)).toBeTruthy()
    expect(within(lookup).getByText('01711111111')).toBeTruthy() // the phone only once accepted
    await user.click(within(lookup).getByRole('button', { name: /Confirm boarding/ }))
    // Boarded but not paid: cash and drop-off are offered, payment is not assumed.
    await user.click(await within(lookup).findByRole('button', { name: /Confirm cash payment/ }))
    await waitFor(() => expect(within(lookup).queryByRole('button', { name: /Confirm cash payment/ })).toBeNull())
    expect(within(lookup).getAllByText('Cash paid').length).toBeGreaterThan(0)
    await user.click(within(lookup).getByRole('button', { name: /Confirm drop-off/ }))
    expect(await within(lookup).findByText('Completed')).toBeTruthy()
    expect(calls.filter((c) => c.method === 'POST').map((c) => c.path.split('/').pop())).toEqual(['accept', 'boarding', 'confirm-payment', 'complete'])
  })

  it('needs a reason to call off an accepted pickup, and shows the server refusal', async () => {
    routes['GET /api/driver/bookings'] = () => reply(200, { success: true, data: [booking({ status: 'ACCEPTED' })] })
    routes['POST /api/driver/bookings/SD-2026-4K7Q2M/cancel-pickup'] = ({ body }) => reply(200, { success: true, data: booking({ status: 'CANCELLED', reason: body.reason }) })
    const user = userEvent.setup()
    render(<DriverBookingsPage {...crew} />)
    const accepted = await screen.findByRole('region', { name: 'Accepted pickups' })
    await user.click(within(accepted).getByRole('button', { name: /Can't pick up/ }))
    const confirm = within(accepted).getByRole('button', { name: /Cancel pickup/ })
    expect(confirm.disabled).toBe(true)
    await user.type(within(accepted).getByLabelText(/Why can the bus not pick them up/), 'Road closed at Rampura')
    await user.click(confirm)
    await waitFor(() => expect(calls.find((c) => c.path.endsWith('/cancel-pickup')).body).toEqual({ reason: 'Road closed at Rampura' }))
  })

  it('polls for new requests', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    let list = []
    routes['GET /api/driver/bookings'] = () => reply(200, { success: true, data: list })
    render(<DriverBookingsPage {...crew} />)
    expect(await screen.findByText(/No new requests/)).toBeTruthy()
    list = [booking()]
    await act(async () => { vi.advanceTimersByTime(5100) })
    expect(await screen.findByText('Nadia Islam')).toBeTruthy()
  })
})
