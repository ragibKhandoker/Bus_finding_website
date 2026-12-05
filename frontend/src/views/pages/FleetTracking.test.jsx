import React from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { FleetTrackingPage } from './FleetTrackingPage'
import { DriverOwnerLinkCard, OwnerBusDriverSection } from '../components/FleetDriverLink'
import { fleetStats, matchesFilter, mergeBus } from '../../models/fleet'
import { pageFromPath } from '../../controllers/router'

// The map needs a real browser; here it only reports what it was given.
vi.mock('../components/FleetMap', () => ({
  default: ({ buses, selected, stops = [], trail = [] }) => <div data-testid="fleet-map" data-buses={buses.map((b) => `${b.id}:${b.status}`).join(',')}
    data-selected={selected || ''} data-stops={stops.length} data-trail={trail.length} />,
}))

// A stand-in for the SignalR client: the test pushes messages through `hub`.
const hub = { handlers: {}, started: 0 }
vi.mock('@microsoft/signalr', () => {
  class Builder {
    withUrl(url, options) { hub.url = url; hub.options = options; return this }
    withAutomaticReconnect() { return this }
    configureLogging() { return this }
    build() {
      return {
        on: (name, fn) => { hub.handlers[name] = fn },
        onreconnecting: () => {}, onreconnected: () => {}, onclose: () => {},
        start: () => { hub.started += 1; return Promise.resolve() },
        stop: () => Promise.resolve(),
      }
    }
  }
  return { HubConnectionBuilder: Builder, HttpTransportType: { WebSockets: 1 }, LogLevel: { None: 6 } }
})

const A = '11111111-1111-4111-8111-111111111111'
const B = '22222222-2222-4222-8222-222222222222'
const now = new Date().toISOString()
const bus = (over = {}) => ({
  id: A, registrationNumber: 'Dhaka Metro-Ba 11-1234', model: 'Hino AK1J', busType: 'AC', busStatus: 'ACTIVE',
  driver: { id: 'd1', name: 'Karim Mia', linkStatus: 'ACCEPTED', requestedAt: now, acceptedAt: now },
  trip: { id: 't1', code: 'SCH-ABC', status: 'IN_PROGRESS', routeId: 'r1', routeName: 'Raida Paribahan', routeNumber: '36', direction: 'FORWARD',
    from: 'Mirpur 12', to: 'Motijheel', scheduledDeparture: now, scheduledArrival: now, actualDeparture: now },
  location: { lat: 23.7578, lng: 90.3897, speed: 24, heading: 90, accuracy: 10, lastUpdatedAt: now, isSharing: true },
  status: 'RUNNING', motion: 'RUNNING', isDelayed: false, delayMinutes: 0, gpsOffline: false, secondsSinceUpdate: 3, estimatedArrival: null,
  progress: { percent: 42, totalKm: 12, travelledKm: 5, remainingKm: 7, offRouteMeters: 40, onRoute: true, lastPassedStop: 'Farmgate', nextStop: 'Shahbagh', currentStop: null, remainingStops: 4 },
  deviation: { active: false, alertId: null, since: null, distanceMeters: null, currentMeters: 40, thresholdMeters: 500 }, unresolvedAlerts: 0, ...over,
})
const idle = bus({ id: B, registrationNumber: 'Dhaka Metro-Ja 22-5678', driver: null, trip: null, location: null, status: 'NO_DRIVER', motion: null, progress: null })
const alert = (over = {}) => ({
  id: 'a1', type: 'ROUTE_DEVIATION', message: 'Bus Dhaka Metro-Ba 11-1234 is 900 m away from its route (Raida Paribahan).', busId: A,
  registrationNumber: 'Dhaka Metro-Ba 11-1234', driverName: 'Karim Mia', tripId: 't1', routeName: 'Raida Paribahan', routeNumber: '36', lat: 23.8, lng: 90.4,
  distanceMeters: 900, delayMinutes: null, startedAt: now, endedAt: null, ongoing: true, resolvedAt: null, resolved: false, ...over,
})

let routes, calls
const reply = (status, body) => Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }))

beforeEach(() => {
  calls = []; routes = {}
  hub.handlers = {}; hub.started = 0
  sessionStorage.clear()
  vi.stubGlobal('fetch', vi.fn((url, options = {}) => {
    const { pathname, search } = new URL(url)
    const method = options.method || 'GET'
    const body = options.body && JSON.parse(options.body)
    calls.push({ method, path: pathname, search, body })
    const handler = routes[`${method} ${pathname}`]
    return handler ? handler({ body, search }) : reply(404, { success: false, message: 'Not found.' })
  }))
  routes['GET /api/tracking/owner/buses'] = () => reply(200, { serverTime: now, settings: { stoppedMinutes: 3, offlineSeconds: 90, deviationMeters: 500, delayMinutes: 10 }, data: [bus(), idle] })
  routes['GET /api/tracking/alerts'] = () => reply(200, { data: [alert()], open: 1, total: 1 })
  routes[`GET /api/tracking/bus/${A}`] = () => reply(200, { data: { bus: bus(), stops: [{ order: 0, name: 'Mirpur 12', lat: 23.82, lng: 90.36 }, { order: 1, name: 'Motijheel', lat: 23.73, lng: 90.41 }], trail: [{ lat: 23.76, lng: 90.39 }, { lat: 23.758, lng: 90.39 }] } })
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const props = (over = {}) => ({ token: 'tok', user: { role: 'bus_owner' }, signedIn: true, openAuth: vi.fn(), navigate: vi.fn(), notify: vi.fn(), ...over })
const stat = (label) => screen.getAllByRole('listitem').find((el) => el.textContent.includes(label))

describe('fleet helpers', () => {
  it('counts, filters and merges buses', () => {
    const list = [bus(), idle, bus({ id: 'c', status: 'GPS_OFFLINE' })]
    expect(fleetStats(list)).toEqual({ total: 3, running: 1, stopped: 0, delayed: 0, gpsOffline: 1 })
    expect(list.filter((b) => matchesFilter(b, 'parked')).map((b) => b.id)).toEqual([B])
    const merged = mergeBus(list, bus({ status: 'STOPPED' }))
    expect(merged).toHaveLength(3)
    expect(merged[0].status).toBe('STOPPED')
  })

  it('has its own address', () => {
    expect(pageFromPath('/bus-owner/fleet')).toBe('Fleet tracking')
  })
})

describe('live fleet tracking', () => {
  it('is only for bus owners', () => {
    render(<FleetTrackingPage {...props({ user: { role: 'user' } })} />)
    expect(screen.getByText('This page is for bus owners')).toBeTruthy()
  })

  it('tells an owner who is not verified yet', async () => {
    routes['GET /api/tracking/owner/buses'] = () => reply(403, { success: false, message: 'You are not allowed to do that.' })
    render(<FleetTrackingPage {...props()} />)
    expect(await screen.findByText('Your organisation is not verified yet')).toBeTruthy()
  })

  it('shows the counts, the buses and the selected bus, and follows pushed updates', async () => {
    const user = userEvent.setup()
    render(<FleetTrackingPage {...props()} />)
    expect(await screen.findByText('Dhaka Metro-Ba 11-1234', { selector: 'b' })).toBeTruthy()
    expect(within(stat('Total buses')).getByText('2')).toBeTruthy()
    expect(within(stat('Running')).getByText('1')).toBeTruthy()
    expect((await screen.findByTestId('fleet-map')).dataset.buses).toBe(`${A}:RUNNING`) // the bus without a position is not on the map
    await waitFor(() => expect(hub.started).toBe(1))
    expect(hub.url).toMatch(/\/hubs\/fleet$/)
    expect(hub.options.accessTokenFactory()).toBe('tok')

    await user.click(screen.getByRole('button', { name: /Dhaka Metro-Ba 11-1234/ }))
    const details = await screen.findByRole('region', { name: 'Bus details' })
    expect(within(details).getByText('Karim Mia')).toBeTruthy()
    expect(within(details).getByText(/Raida Paribahan/)).toBeTruthy()
    expect(within(details).getByText('24 km/h')).toBeTruthy()
    expect(within(details).getByText('Between Farmgate and Shahbagh')).toBeTruthy()
    await waitFor(() => expect(screen.getByTestId('fleet-map').dataset.stops).toBe('2'))
    expect(screen.getByTestId('fleet-map').dataset.trail).toBe('2')

    // The server pushes that the bus stopped: the counts, list and map change without a reload.
    const loads = calls.filter((c) => c.path === '/api/tracking/owner/buses').length
    act(() => hub.handlers.busUpdated(bus({ status: 'STOPPED', motion: 'STOPPED', location: { ...bus().location, lat: 23.7590, speed: 0 } })))
    await waitFor(() => expect(within(stat('Stopped')).getByText('1')).toBeTruthy())
    expect(within(stat('Running')).getByText('0')).toBeTruthy()
    expect(screen.getByTestId('fleet-map').dataset.buses).toBe(`${A}:STOPPED`)
    expect(screen.getByTestId('fleet-map').dataset.trail).toBe('3') // the new position extends the path
    expect(calls.filter((c) => c.path === '/api/tracking/owner/buses').length).toBe(loads)
  })

  it('filters by status', async () => {
    const user = userEvent.setup()
    render(<FleetTrackingPage {...props()} />)
    await screen.findByText('Dhaka Metro-Ja 22-5678', { selector: 'b' })
    await user.click(within(screen.getByRole('group', { name: 'Filter by status' })).getByRole('button', { name: 'Not out' }))
    expect(screen.queryByText('Dhaka Metro-Ba 11-1234', { selector: 'b' })).toBeNull()
    expect(screen.getByText('Dhaka Metro-Ja 22-5678', { selector: 'b' })).toBeTruthy()
  })

  it('lists alerts and marks one resolved', async () => {
    const user = userEvent.setup()
    routes['PATCH /api/tracking/alerts/a1/resolve'] = () => reply(200, { message: 'Alert marked as resolved.', data: alert({ resolved: true, resolvedAt: now }) })
    render(<FleetTrackingPage {...props()} />)
    const panel = await screen.findByRole('region', { name: 'Alerts' })
    expect(await within(panel).findByText(/900 m away from its route/)).toBeTruthy()
    expect(within(panel).getByText('Still going on')).toBeTruthy()
    await user.click(within(panel).getByRole('button', { name: /Mark resolved/ }))
    await waitFor(() => expect(within(panel).getByText('Nothing needs your attention.')).toBeTruthy())
    expect(calls.some((c) => c.method === 'PATCH' && c.path === '/api/tracking/alerts/a1/resolve')).toBe(true)

    // A pushed new alert shows at once.
    act(() => hub.handlers.alert(alert({ id: 'a2', type: 'GPS_OFFLINE', message: 'Bus Dhaka Metro-Ba 11-1234 has sent no location for 4 min during trip SCH-ABC.' })))
    expect(await within(panel).findByText(/sent no location for 4 min/)).toBeTruthy()
  })

  it('explains how to start when no driver is linked yet', async () => {
    routes['GET /api/tracking/owner/buses'] = () => reply(200, { serverTime: now, data: [idle] })
    render(<FleetTrackingPage {...props()} />)
    expect(await screen.findByText('How to start tracking')).toBeTruthy()
  })
})

describe('driver links', () => {
  it('lets the owner ask a driver by e-mail or phone', async () => {
    const user = userEvent.setup()
    const notify = vi.fn()
    routes[`GET /api/tracking/bus/${B}`] = () => reply(200, { data: { bus: idle, stops: [], trail: [] } })
    routes[`PUT /api/tracking/bus/${B}/driver`] = ({ body }) => reply(200, { message: 'Request sent to Karim Mia. They will appear here once they accept.',
      data: { ...idle, driver: { id: 'd1', name: 'Karim Mia', linkStatus: 'PENDING', requestedAt: now, acceptedAt: null } }, echo: body })
    render(<OwnerBusDriverSection busId={B} token="tok" notify={notify} navigate={vi.fn()} />)
    await user.click(await screen.findByRole('button', { name: /Send request/ }))
    expect(screen.getByText('Enter the driver’s e-mail address or mobile number.')).toBeTruthy()
    await user.type(screen.getByLabelText('Driver’s e-mail or mobile number'), '01712-345678')
    await user.click(screen.getByRole('button', { name: /Send request/ }))
    expect(await screen.findByText(/Waiting for the driver to accept/)).toBeTruthy()
    expect(calls.find((c) => c.method === 'PUT').body).toEqual({ contact: '01712-345678' })
    expect(notify).toHaveBeenCalled()
  })

  it('lets the driver accept a request', async () => {
    const user = userEvent.setup()
    let accepted = false
    routes['GET /api/tracking/driver/links'] = () => reply(200, { data: [{ busId: A, registrationNumber: 'Dhaka Metro-Ba 11-1234', model: 'Hino', organizationName: 'Raida Paribahan Ltd',
      linkStatus: accepted ? 'ACCEPTED' : 'PENDING', requestedAt: now, acceptedAt: accepted ? now : null }] })
    routes[`POST /api/tracking/driver/links/${A}/respond`] = ({ body }) => { accepted = body.accept; return reply(200, { message: 'You are now the driver of this bus.' }) }
    render(<DriverOwnerLinkCard token="tok" notify={vi.fn()} />)
    expect(await screen.findByText('Raida Paribahan Ltd asks you to drive Dhaka Metro-Ba 11-1234')).toBeTruthy()
    await user.click(screen.getByRole('button', { name: /Accept/ }))
    expect(await screen.findByText('You drive Dhaka Metro-Ba 11-1234 for Raida Paribahan Ltd')).toBeTruthy()
  })

  it('shows nothing to a driver no owner asked', async () => {
    routes['GET /api/tracking/driver/links'] = () => reply(200, { data: [] })
    const { container } = render(<DriverOwnerLinkCard token="tok" notify={vi.fn()} />)
    await waitFor(() => expect(calls.length).toBe(1))
    expect(container.textContent).toBe('')
  })
})
