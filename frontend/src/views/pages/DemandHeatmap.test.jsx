import React from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { DemandHeatmapPage } from './DemandHeatmap'
import { DriverDemandPage } from './driver/DriverDemandPage'
import { forgetDriverCache } from '../../models/driverRequests'

// The real map needs a browser canvas; this stand-in shows where the map is centred and lists the checkpoints.
vi.mock('../components/DemandMap', () => ({
  default: ({ points, me, focus, onSelect, onView }) => <div data-testid="map">
    <span data-testid="focus">{focus ? `${focus.lat},${focus.lng}` : 'dhaka'}</span>
    <span data-testid="me">{me ? `${me.lat},${me.lng}` : 'no gps'}</span>
    <button type="button" onClick={() => onView({ south: 23.75, west: 90.4, north: 23.8, east: 90.45 })}>pan</button>
    {points.map((p) => <button key={p.id} type="button" onClick={() => onSelect(p.id)}>{`pin ${p.name} ${p.level}`}</button>)}
  </div>,
}))

let routes, calls
const reply = (status, body) => Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }))
const point = (name, lat, lng, score, level, extra = {}) => ({ id: name.toLowerCase(), name, lat, lng, requests: score, successful: Math.floor(score / 2), cancelled: 1, boardings: 0, score, level, ...extra })
const heatmap = () => ({ filter: {}, updatedAt: '2026-12-01T08:00:00Z', totalScore: 14, maxScore: 10, checkpointsWithDemand: 2,
  checkpoints: [point('Merul Badda', 23.772, 90.4255, 10, 'very-high'), point('Rampura', 23.7612, 90.4207, 4, 'medium'), point('Malibagh', 23.749, 90.4135, 0, 'none')] })
const insufficient = { scope: 'dhaka', method: 'm', updatedAt: '2026-12-01T08:00:00Z', windows: ['1h', '3h', '6h', 'tomorrow'].map((key) => ({
  key, label: { '1h': 'Next 1 hour', '3h': 'Next 3 hours', '6h': 'Next 6 hours', tomorrow: 'Tomorrow' }[key], sufficient: false, expected: null, weeksUsed: 0,
  message: 'Insufficient historical data for reliable demand prediction.' })) }

const gps = (behaviour) => vi.stubGlobal('navigator', { ...navigator, geolocation: { getCurrentPosition: behaviour } })
const granted = (lat = 23.7612, lng = 90.4207) => gps((ok) => ok({ coords: { latitude: lat, longitude: lng } }))

beforeEach(() => {
  calls = []
  forgetDriverCache()
  routes = {
    'GET /bus/all': () => reply(200, { success: true, data: [{ _id: 'r1', busName: 'Raida', routeNumber: 'DBR-36', stops: [] }] }),
    'GET /api/demand/heatmap': () => reply(200, { success: true, data: heatmap() }),
    'GET /api/demand/trends': () => reply(200, { success: true, data: { hours: Array.from({ length: 24 }, (_, h) => ({ hour: h, count: h === 8 ? 6 : h === 18 ? 3 : 0 })), peakHour: 8 } }),
    'GET /api/demand/predictions': () => reply(200, { success: true, data: insufficient }),
    'GET /api/demand/search': ({ search }) => reply(200, { success: true, data: new URLSearchParams(search).get('query').toLowerCase().startsWith('mer')
      ? [{ kind: 'checkpoint', name: 'Merul Badda', lat: 23.772, lng: 90.4255 }] : [] }),
    'GET /api/demand/checkpoints/merul%20badda': () => reply(200, { success: true, data: { demand: point('Merul Badda', 23.772, 90.4255, 10, 'very-high'),
      routes: [{ routeId: 'r1', busName: 'Raida', routeNumber: 'DBR-36' }], liveBuses: 2, updatedAt: '2026-12-01T08:00:00Z' } }),
  }
  vi.stubGlobal('fetch', vi.fn((url, options = {}) => {
    const { pathname, search } = new URL(url)
    calls.push({ method: options.method || 'GET', path: pathname, search })
    const handler = routes[`${options.method || 'GET'} ${pathname}`]
    return handler ? handler({ search }) : reply(404, { success: false, message: 'Not found.' })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.restoreAllMocks() })

const passenger = { token: 'tok', signedIn: true, openAuth: vi.fn() }
const lastHeatmap = () => new URLSearchParams(calls.filter((c) => c.path === '/api/demand/heatmap').at(-1).search)

describe('Bus demand heatmap (passenger)', () => {
  it('with GPS allowed, opens around the passenger and shows demand with a legend and update time', async () => {
    granted()
    render(<DemandHeatmapPage {...passenger} />)
    await waitFor(() => expect(screen.getByTestId('me').textContent).toBe('23.7612,90.4207'))
    expect(screen.getByTestId('focus').textContent).toBe('23.7612,90.4207')
    expect(await screen.findByText('pin Merul Badda very-high')).toBeTruthy()
    expect(screen.getByLabelText('Demand levels').textContent).toMatch(/Very high demand.*High demand.*Medium demand.*Low demand/)
    expect(screen.getByText(/Updated/)).toBeTruthy()
    // The visible area is sent so the heatmap follows the map.
    await userEvent.click(screen.getByRole('button', { name: 'pan' }))
    await waitFor(() => expect(lastHeatmap().get('north')).toBe('23.8'))
  })

  it('with GPS denied or unavailable, shows all of Dhaka and explains how to turn location on', async () => {
    gps((_, fail) => fail({ code: 1 }))
    render(<DemandHeatmapPage {...passenger} />)
    expect(await screen.findByText(/Location permission is off/)).toBeTruthy()
    expect(screen.getByTestId('me').textContent).toBe('no gps') // no made-up position
    expect(screen.getByTestId('focus').textContent).toBe('dhaka')
    cleanup()
    vi.stubGlobal('navigator', { ...navigator, geolocation: undefined })
    render(<DemandHeatmapPage {...passenger} />)
    expect(await screen.findByText(/cannot share your location/)).toBeTruthy()
    expect(screen.getByTestId('focus').textContent).toBe('dhaka')
  })

  it('searches Merul Badda, moves the map there, shows its demand, and My location brings it back', async () => {
    granted()
    const user = userEvent.setup()
    render(<DemandHeatmapPage {...passenger} />)
    await waitFor(() => expect(screen.getByTestId('me').textContent).not.toBe('no gps'))
    await user.type(screen.getByLabelText('Search a place'), 'Merul')
    await user.click(await screen.findByRole('option', { name: /Merul Badda/ }))
    expect(screen.getByTestId('focus').textContent).toBe('23.772,90.4255')

    const panel = await screen.findByRole('region', { name: 'Checkpoint demand' })
    expect(within(panel).getByText('Very high demand')).toBeTruthy()
    expect(within(panel).getByText('Booking requests').nextSibling.textContent).toBe('10')
    expect(within(panel).getByText('Buses live now').nextSibling.textContent).toBe('2')
    expect(within(panel).getByText(/Raida \(DBR-36\)/)).toBeTruthy()

    await user.click(screen.getByRole('button', { name: /My location/ }))
    await waitFor(() => expect(screen.getByTestId('focus').textContent).toBe('23.7612,90.4207'))
  })

  it('says when no bus stop matches, and that hint runs the Dhaka place search', async () => {
    gps((_, fail) => fail({ code: 2 }))
    routes['GET /api/geocoding/search'] = () => reply(200, { success: true, data: [{ display_name: 'Bashundhara R/A, Dhaka', lat: 23.8193, lon: 90.4526 }] })
    const user = userEvent.setup()
    render(<DemandHeatmapPage {...passenger} />)
    await user.type(screen.getByLabelText('Search a place'), 'Bashundhara')
    await user.click(await screen.findByRole('option', { name: /Press Search to find it in Dhaka/ }))
    await waitFor(() => expect(screen.getByTestId('focus').textContent).toBe('23.8193,90.4526'))
  })

  it('looks up places that are not bus stops when Enter is pressed, keeping only places in Dhaka', async () => {
    gps((_, fail) => fail({ code: 2 }))
    routes['GET /api/geocoding/search'] = () => reply(200, { success: true, data: [
      { displayName: 'Gulshan 1, Gulshan, Dhaka', lat: 23.7806, lon: 90.4168 }, { displayName: 'Gulshan, Chattogram', lat: 22.35, lon: 91.8 }] })
    const user = userEvent.setup()
    render(<DemandHeatmapPage {...passenger} />)
    await user.type(screen.getByLabelText('Search a place'), 'Gulshan 1{Enter}')
    await waitFor(() => expect(screen.getByTestId('focus').textContent).toBe('23.7806,90.4168'))
    expect(new URLSearchParams(calls.find((c) => c.path === '/api/geocoding/search').search).get('dhaka')).toBe('true')
  })

  it('sends the time, date and route filters to the server, and says when there is too little history to predict', async () => {
    gps((_, fail) => fail({ code: 3 }))
    const user = userEvent.setup()
    render(<DemandHeatmapPage {...passenger} />)
    await user.click(await screen.findByRole('button', { name: 'Morning (6–10 AM)' }))
    await user.click(screen.getByRole('button', { name: 'Last 30 days' }))
    await waitFor(() => expect(lastHeatmap().get('time')).toBe('morning'))
    expect(lastHeatmap().get('range')).toBe('30d')
    expect(await screen.findAllByText('Insufficient historical data for reliable demand prediction.')).toHaveLength(4)
    expect(screen.getByText(/Peak 8 AM–9 AM/)).toBeTruthy() // actual demand, kept apart from the prediction
    await user.selectOptions(await screen.findByLabelText('Bus route'), 'r1')
    await waitFor(() => expect(lastHeatmap().get('routeId')).toBe('r1'))
  })

  it('lets every filter be undone: nothing is picked at first, a chosen time or date unselects on a second tap, the route clears, and Reset clears all', async () => {
    gps((_, fail) => fail({ code: 3 }))
    const user = userEvent.setup()
    render(<DemandHeatmapPage {...passenger} />)
    const night = await screen.findByRole('button', { name: 'Night (8 PM–12 AM)' })
    expect(screen.getByText(/Showing demand for/).textContent).toMatch(/All day · All dates · All routes/)
    // No date button starts pressed; the server is asked for every record.
    for (const name of ['Today', 'Last 7 days', 'Last 30 days']) expect(screen.getByRole('button', { name }).getAttribute('aria-pressed')).toBe('false')
    await waitFor(() => expect(lastHeatmap().get('range')).toBe('all'))
    const week = screen.getByRole('button', { name: 'Last 7 days' })
    await user.click(week)
    await waitFor(() => expect(lastHeatmap().get('range')).toBe('7d'))
    expect(week.getAttribute('aria-pressed')).toBe('true')
    await user.click(week) // tapped again: unselected
    await waitFor(() => expect(lastHeatmap().get('range')).toBe('all'))
    expect(week.getAttribute('aria-pressed')).toBe('false')

    await user.click(night)
    await waitFor(() => expect(lastHeatmap().get('time')).toBe('night'))
    expect(night.getAttribute('aria-pressed')).toBe('true')
    await user.click(night) // tapped again: unselected, the whole day counts
    await waitFor(() => expect(lastHeatmap().get('time')).toBe('all'))
    expect(night.getAttribute('aria-pressed')).toBe('false')

    await user.selectOptions(await screen.findByLabelText('Bus route'), 'r1')
    await waitFor(() => expect(lastHeatmap().get('routeId')).toBe('r1'))
    await user.click(screen.getByRole('button', { name: 'Clear route' }))
    await waitFor(() => expect(lastHeatmap().get('routeId')).toBeNull())

    await user.click(screen.getByRole('button', { name: 'Right now' }))
    expect(screen.getByText(/no date is needed/)).toBeTruthy()
    await user.click(screen.getByRole('button', { name: 'Reset filters' }))
    await waitFor(() => expect(lastHeatmap().get('time')).toBe('all'))
    expect(lastHeatmap().get('range')).toBe('all')
    expect(screen.queryByRole('button', { name: 'Reset filters' })).toBeNull()
  })
})

describe('Passenger demand (driver)', () => {
  const driver = { token: 'tok', user: { _id: 'd1', name: 'Rahim', role: 'driver' }, signedIn: true, navigate: () => {}, notify: () => {}, signOut: () => {}, openAuth: () => {} }
  beforeEach(() => {
    routes['GET /api/driver-registration/status'] = () => reply(200, { success: true, data: { registered: true, canAccessDashboard: true, verificationStatus: 'APPROVED' } })
    routes['GET /api/driver/working-status'] = () => reply(200, { success: true, data: { status: 'ON_DUTY', allowedManual: [] }, history: [] })
    routes['GET /api/driver/demand/assigned-route'] = () => reply(200, { success: true, data: [{ routeId: 'r9', busName: 'Victor Classic', routeNumber: 'VC-3', requests: 12, boardings: 3,
      score: 15, level: 'high', peakHour: 8, liveBuses: 1, topCheckpoints: [point('Rampura', 23.76, 90.42, 9, 'very-high')], hours: [] }] })
    routes['GET /api/driver/demand/nearby'] = () => reply(200, { success: true, assignedRoutes: 1, data: [{ checkpoint: point('Rampura', 23.76, 90.42, 9, 'very-high'), distanceKm: 1.2, peakHour: 8 }] })
  })

  it('shows demand near the driver on their own route only, as advice', async () => {
    granted()
    render(<DriverDemandPage {...driver} />)
    expect(await screen.findByText(/Always follow your assigned route/)).toBeTruthy()
    const near = await screen.findByRole('region', { name: 'High demand near you' })
    expect(await within(near).findByText('Rampura')).toBeTruthy()
    expect(within(near).getByText(/1.2 km away/)).toBeTruthy()
    // The route choice is limited to the driver's own assigned route.
    const select = await screen.findByLabelText('Bus route')
    expect([...select.options].map((o) => o.textContent)).toEqual(['All Dhaka', 'Victor Classic · VC-3'])
    expect(calls.some((c) => c.path === '/bus/all')).toBe(false)
    expect(screen.getByText('Your route · last 7 days')).toBeTruthy()
  })
})
