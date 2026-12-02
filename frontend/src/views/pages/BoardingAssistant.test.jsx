import React from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { BoardingAssistantPage } from './BoardingAssistant'

// F20 Missed Boarding Assistant: choosing a bus and stop, the chance card (predicted and low-data), the live arrival
// line, Boarded, Couldn't board with a reason, suggestions, and API errors. The server is a stub.

let routes, calls
const reply = (status, body) => Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }))
const stop = (id, name, order) => ({ id, name, order, lat: 23.77 - order * 0.005, lng: 90.42 })
const achim = { _id: 'bus-1', busName: 'Achim Paribahan', routeNumber: 'DBR-1', runsBothWays: true,
  stops: [stop('s0', 'Shahjadpur', 0), stop('s1', 'Uttar Badda', 1), stop('s2', 'Badda', 2), stop('s3', 'Rampura', 3)] }
const session = (extra = {}) => ({ id: 'sess-1', busId: 'bus-1', busName: 'Achim Paribahan', routeNumber: 'DBR-1', stopId: 's1', stopName: 'Uttar Badda',
  direction: 'FORWARD', towards: 'Rampura', status: 'WAITING', notifyOnApproach: true, canReport: true, ...extra })
const predicted = { busId: 'bus-1', stopId: 's1', probability: 72.5, confidence: 'Medium', sampleSize: 45, effectiveSampleSize: 38.2, mode: 'predicted',
  basis: 'this_hour', hour: 8, dayType: 'WORKDAY', observedBoarded: 30, observedFailed: 15, lastUpdated: new Date(Date.now() - 5 * 60000).toISOString() }
const lowData = { busId: 'bus-1', stopId: 's1', probability: null, confidence: 'Low', sampleSize: 5, effectiveSampleSize: 4.1, mode: 'observed_only',
  basis: 'this_hour', hour: 8, dayType: 'WORKDAY', observedBoarded: 3, observedFailed: 2, lastUpdated: null }
const suggestions = {
  busId: 'bus-1', stopId: 's1', stopName: 'Uttar Badda', direction: 'FORWARD', nextStopName: 'Badda', note: 'Chances come from other passengers\' reports and are estimates.',
  nextBuses: [
    { busId: 'bus-2', busName: 'Raida', routeNumber: 'DBR-36', stopId: 'x1', stopName: 'Uttar Badda', sameRoute: false, direction: 'RETURN', eta: { minutes: 6, distanceKm: 1.8 },
      prediction: { ...predicted, busId: 'bus-2', probability: 81 } },
    { busId: 'bus-1', busName: 'Achim Paribahan', routeNumber: 'DBR-1', stopId: 's1', stopName: 'Uttar Badda', sameRoute: true, direction: 'FORWARD', eta: null, prediction: lowData },
  ],
  alternativeStops: [{ stopId: 's0', stopName: 'Shahjadpur', lat: 23.77, lng: 90.42, position: 'before', walkingKm: 0.39, walkingMinutes: 6, eta: null,
    prediction: { ...predicted, stopId: 's0', probability: 88, confidence: 'High', sampleSize: 64 } }],
}

beforeEach(() => {
  calls = []
  localStorage.clear()
  routes = {
    'GET /bus/all': () => reply(200, { success: true, data: [achim] }),
    'GET /api/boarding/sessions/current': () => reply(200, { success: true, data: null, eta: null }),
    'GET /api/boarding/predictions': () => reply(200, predicted),
    'POST /api/boarding/sessions': () => reply(201, { success: true, sessionId: 'sess-1', message: 'Boarding session started successfully.', data: session() }),
    'POST /api/boarding/reports': ({ body }) => reply(201, { success: true,
      message: body.outcome === 'BOARDED' ? 'Thanks! Your report helps other commuters.' : 'Thanks for reporting. Here are other ways to get on a bus.',
      data: { id: 'r1', sessionId: 'sess-1', outcome: body.outcome, reason: body.reason ?? null } }),
    'GET /api/boarding/suggestions': () => reply(200, suggestions),
    'GET /api/boarding/insights/hard-times': () => reply(200, { busId: 'bus-1', busName: 'Achim Paribahan', windows: [], message: 'Not enough boarding reports yet to tell when this bus is hard to board.' }),
  }
  vi.stubGlobal('fetch', vi.fn((url, options = {}) => {
    const { pathname, search } = new URL(url)
    const body = options.body ? JSON.parse(options.body) : undefined
    calls.push({ method: options.method || 'GET', path: pathname, search, body })
    const handler = routes[`${options.method || 'GET'} ${pathname}`]
    return handler ? handler({ search, body }) : reply(404, { success: false, message: 'Not found.' })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.restoreAllMocks() })

const props = { token: 'tok', signedIn: true, openAuth: vi.fn(), notify: vi.fn() }
const waiting = () => { routes['GET /api/boarding/sessions/current'] = () => reply(200, { success: true, data: session(), eta: null }) }

async function chooseBusAndStop() {
  const input = await screen.findByRole('combobox')
  await userEvent.type(input, 'Achim')
  await userEvent.click(await screen.findByRole('option', { name: /Achim Paribahan/ }))
  await userEvent.click(await screen.findByRole('radio', { name: /Towards Rampura/ }))
  await userEvent.selectOptions(await screen.findByRole('combobox', { name: 'Your stop' }), 's1')
}

describe('Boarding assistant', () => {
  it('asks to sign in when signed out', () => {
    render(<BoardingAssistantPage {...props} signedIn={false} />)
    expect(screen.getByText('Sign in to continue')).toBeTruthy()
    expect(calls).toHaveLength(0)
  })

  it('shows a loading skeleton, then the bus chooser', async () => {
    let release
    routes['GET /api/boarding/sessions/current'] = () => new Promise((r) => { release = () => r(new Response(JSON.stringify({ success: true, data: null }), { status: 200 })) })
    const { container } = render(<BoardingAssistantPage {...props} />)
    expect(container.querySelector('[aria-busy="true"] .mb-skeleton')).toBeTruthy()
    release()
    expect(await screen.findByText('Which bus are you waiting for?')).toBeTruthy()
  })

  it('shows the predicted chance with confidence, report count and update time', async () => {
    render(<BoardingAssistantPage {...props} />)
    await chooseBusAndStop()
    const card = await screen.findByLabelText('Estimated boarding success', { selector: 'section' })
    await waitFor(() => expect(within(card).getByText('73%')).toBeTruthy())
    expect(within(card).getByText('Medium confidence')).toBeTruthy()
    expect(within(card).getByText(/Based on 45 reports/).textContent).toMatch(/Updated 5 min ago/)
    // The last stop in the direction of travel is not offered (nobody boards there).
    expect(within(screen.getByRole('combobox', { name: 'Your stop' })).queryByRole('option', { name: 'Rampura' })).toBeNull()
  })

  it('never shows a probability when there are too few reports', async () => {
    routes['GET /api/boarding/predictions'] = () => reply(200, lowData)
    render(<BoardingAssistantPage {...props} />)
    await chooseBusAndStop()
    expect(await screen.findByText('Not enough reports for a reliable estimate')).toBeTruthy()
    expect(screen.getByText('3 of 5 recent reports boarded.')).toBeTruthy()
    expect(screen.queryByText(/%$/)).toBeNull()
  })

  it('says when there are no reports at all', async () => {
    routes['GET /api/boarding/predictions'] = () => reply(200, { ...lowData, sampleSize: 0, observedBoarded: 0, observedFailed: 0 })
    render(<BoardingAssistantPage {...props} />)
    await chooseBusAndStop()
    expect(await screen.findByText('Not enough boarding reports yet')).toBeTruthy()
  })

  it('starts waiting with the chosen bus, stop, direction and alert setting', async () => {
    render(<BoardingAssistantPage {...props} />)
    await chooseBusAndStop()
    await userEvent.click(screen.getByRole('checkbox', { name: /Alert me when my bus is close/ }))
    waiting()
    await userEvent.click(screen.getByRole('button', { name: /Start waiting/ }))
    const start = calls.find((c) => c.method === 'POST' && c.path === '/api/boarding/sessions')
    expect(start.body).toEqual({ busId: 'bus-1', stopId: 's1', direction: 'FORWARD', notifyOnApproach: false })
    expect(await screen.findByText('Did you get on the bus?')).toBeTruthy()
    expect(screen.getByText('Arrival time not available')).toBeTruthy()
  })

  it('shows a live arrival time only when the server gives one', async () => {
    routes['GET /api/boarding/sessions/current'] = () => reply(200, { success: true, data: session(), eta: { minutes: 4, distanceKm: 1.2, freshness: 'live', lastUpdatedAt: new Date().toISOString() } })
    render(<BoardingAssistantPage {...props} />)
    expect(await screen.findByText('Next bus in about 4 min')).toBeTruthy()
    expect(screen.queryByText('Arrival time not available')).toBeNull()
  })

  it('Boarded saves a successful report and thanks the passenger', async () => {
    waiting()
    render(<BoardingAssistantPage {...props} />)
    await userEvent.click(await screen.findByRole('button', { name: /^Boarded/ }))
    expect(calls.find((c) => c.path === '/api/boarding/reports').body).toEqual({ sessionId: 'sess-1', outcome: 'BOARDED' })
    expect(await screen.findByText('Have a good trip!')).toBeTruthy()
  })

  it("Couldn't board asks why, saves the reason and shows the alternatives", async () => {
    waiting()
    render(<BoardingAssistantPage {...props} />)
    await userEvent.click(await screen.findByRole('button', { name: /Couldn't board/ }))
    const dialog = screen.getByRole('dialog', { name: 'Why couldn’t you board?' })
    const send = within(dialog).getByRole('button', { name: /Send and show other options/ })
    expect(send.disabled).toBe(true)
    await userEvent.click(within(dialog).getByRole('radio', { name: /Too crowded/ }))
    await userEvent.click(within(dialog).getByRole('button', { name: 'Packed' }))
    await userEvent.click(send)
    expect(calls.find((c) => c.path === '/api/boarding/reports').body).toEqual({ sessionId: 'sess-1', outcome: 'COULD_NOT_BOARD', reason: 'CROWDED', crowdLevel: 'HIGH' })
    expect(await screen.findByText('Other ways to get on a bus')).toBeTruthy()
    expect(screen.getByText('Raida')).toBeTruthy()
    expect(screen.getByText(/about 6 min \(live\)/)).toBeTruthy()
    expect(screen.getByText(/81% boarding success/)).toBeTruthy()
    expect(screen.getByText('Not enough data · 3 of 5 boarded')).toBeTruthy()
    expect(screen.getByText('Shahjadpur')).toBeTruthy()
    expect(screen.getByText(/390 m · about 6 min walk/)).toBeTruthy()
    const asked = new URLSearchParams(calls.find((c) => c.path === '/api/boarding/suggestions').search)
    expect(Object.fromEntries(asked)).toEqual({ busId: 'bus-1', stopId: 's1', direction: 'FORWARD' })
  })

  it('shows a server error from a report and keeps the passenger waiting', async () => {
    waiting()
    routes['POST /api/boarding/reports'] = () => reply(409, { success: false, message: 'You have already reported this wait.' })
    render(<BoardingAssistantPage {...props} />)
    await userEvent.click(await screen.findByRole('button', { name: /^Boarded/ }))
    expect(await screen.findByText('You have already reported this wait.')).toBeTruthy()
    expect(screen.getByText('Did you get on the bus?')).toBeTruthy()
  })

  it('teaches the page on the first visit and remembers when the guide is dismissed', async () => {
    const { unmount } = render(<BoardingAssistantPage {...props} />)
    const guide = await screen.findByRole('region', { name: 'How the boarding assistant works' })
    expect(within(guide).getAllByRole('listitem')).toHaveLength(4)
    expect(within(guide).getByText('Tell us what happened')).toBeTruthy()
    await userEvent.click(within(guide).getByRole('button', { name: /Got it/ }))
    expect(screen.queryByRole('region', { name: 'How the boarding assistant works' })).toBeNull()
    unmount()
    render(<BoardingAssistantPage {...props} />)
    await screen.findByText('Which bus are you waiting for?')
    expect(screen.queryByRole('region', { name: 'How the boarding assistant works' })).toBeNull()
    // It can always be opened again.
    await userEvent.click(screen.getByRole('button', { name: /How it works/ }))
    expect(screen.getByRole('region', { name: 'How the boarding assistant works' })).toBeTruthy()
  })

  it('shows where the passenger is and why Start waiting is not ready yet', async () => {
    render(<BoardingAssistantPage {...props} />)
    await screen.findByText('Which bus are you waiting for?')
    const bar = screen.getByRole('list', { name: 'Progress' })
    expect(within(bar).getByText('Choose').closest('li').getAttribute('aria-current')).toBe('step')
    expect(screen.getByText('First, find your bus by its name.')).toBeTruthy()
    const input = screen.getByRole('combobox')
    await userEvent.type(input, 'Achim')
    await userEvent.click(await screen.findByRole('option', { name: /Achim Paribahan/ }))
    expect(await screen.findByText('Now choose which way the bus is going.')).toBeTruthy()
    await userEvent.click(screen.getByRole('radio', { name: /Towards Rampura/ }))
    expect(await screen.findByText('Now choose the stop where you are waiting.')).toBeTruthy()
  })

  it('asks which way the bus is going, with each side described, and chooses nothing for the passenger', async () => {
    render(<BoardingAssistantPage {...props} />)
    const input = await screen.findByRole('combobox')
    await userEvent.type(input, 'Achim')
    await userEvent.click(await screen.findByRole('option', { name: /Achim Paribahan/ }))
    const group = screen.getByRole('radiogroup', { name: 'Which way is the bus going?' })
    const [forward, back] = within(group).getAllByRole('radio')
    expect(forward.checked).toBe(false)
    expect(back.checked).toBe(false)
    expect(forward.closest('label').textContent).toMatch(/Towards\s*Rampura\s*From Shahjadpur · via Uttar Badda, Badda/)
    expect(back.closest('label').textContent).toMatch(/Towards\s*Shahjadpur\s*From Rampura/)
    // The stop list only appears once a side is chosen.
    expect(screen.queryByRole('combobox', { name: 'Your stop' })).toBeNull()
    await userEvent.click(back)
    expect(back.checked).toBe(true)
    expect(back.closest('label').textContent).toMatch(/Selected/)
    // Going back towards Shahjadpur, Shahjadpur itself (the end) is not a stop to board at.
    const stopsBack = within(screen.getByRole('combobox', { name: 'Your stop' })).getAllByRole('option').map((o) => o.textContent)
    expect(stopsBack).not.toContain('Shahjadpur')
  })

  it('explains the chance in plain words', async () => {
    render(<BoardingAssistantPage {...props} />)
    await chooseBusAndStop()
    expect(await screen.findByText('Fair chance: some passengers miss this bus here at this time.')).toBeTruthy()
    await userEvent.click(screen.getByText('What does this mean?'))
    expect(screen.getByText('About 73 out of every 100 passengers who reported at this stop around this time got on the bus.')).toBeTruthy()
  })

  it('can pick the nearest stop from the passenger\'s location, and never needs it', async () => {
    vi.stubGlobal('navigator', { ...navigator, geolocation: { getCurrentPosition: (ok) => ok({ coords: { latitude: 23.7651, longitude: 90.42 } }) } })
    render(<BoardingAssistantPage {...props} />)
    const input = await screen.findByRole('combobox')
    await userEvent.type(input, 'Achim')
    await userEvent.click(await screen.findByRole('option', { name: /Achim Paribahan/ }))
    await userEvent.click(screen.getByRole('radio', { name: /Towards Rampura/ }))
    await userEvent.click(screen.getByRole('button', { name: /Use my location/ }))
    expect(screen.getByRole('combobox', { name: 'Your stop' }).value).toBe('s1')
    expect(screen.getByText(/Picked Uttar Badda/)).toBeTruthy()
  })

  it('tells apart a blocked location from one that could not be found', async () => {
    let code = 1
    vi.stubGlobal('navigator', { ...navigator, geolocation: { getCurrentPosition: (ok, fail) => fail({ code }) } })
    render(<BoardingAssistantPage {...props} />)
    const input = await screen.findByRole('combobox')
    await userEvent.type(input, 'Achim')
    await userEvent.click(await screen.findByRole('option', { name: /Achim Paribahan/ }))
    await userEvent.click(screen.getByRole('radio', { name: /Towards Rampura/ }))
    await userEvent.click(screen.getByRole('button', { name: /Use my location/ }))
    expect(screen.getByText(/Location is blocked for this site/)).toBeTruthy()
    code = 3 // timed out: tried again with a rougher fix, then explained
    await userEvent.click(screen.getByRole('button', { name: /Use my location/ }))
    expect(screen.getByText(/We could not find your location right now/)).toBeTruthy()
  })

  it('marks the best alternative and says what to do while waiting', async () => {
    waiting()
    render(<BoardingAssistantPage {...props} />)
    expect(await screen.findByText('What to do now')).toBeTruthy()
    await userEvent.click(screen.getByRole('button', { name: /Couldn't board/ }))
    const dialog = screen.getByRole('dialog')
    await userEvent.click(within(dialog).getByRole('radio', { name: /Bus didn't stop/ }))
    await userEvent.click(within(dialog).getByRole('button', { name: /Send and show other options/ }))
    const best = await screen.findByText('Best option')
    // Shahjadpur (88%) beats Raida (81%).
    expect(best.closest('li').textContent).toMatch(/Shahjadpur/)
    expect(screen.getByText('The bus stops there before your stop, so it is often less full.')).toBeTruthy()
  })

  it('explains plainly when the server does not have the boarding assistant yet', async () => {
    delete routes['GET /api/boarding/sessions/current'] // the stub answers 404 with no message, like an older API
    routes['GET /api/boarding/sessions/current'] = () => Promise.resolve(new Response('', { status: 404 }))
    render(<BoardingAssistantPage {...props} />)
    expect(await screen.findByText(/not available on the server yet/)).toBeTruthy()
    expect(screen.queryByText('Request failed (404)')).toBeNull()
  })

  it('still shows a real 404 message from the server as it is', async () => {
    waiting()
    routes['POST /api/boarding/reports'] = () => reply(404, { success: false, message: 'Boarding session not found.' })
    render(<BoardingAssistantPage {...props} />)
    await userEvent.click(await screen.findByRole('button', { name: /^Boarded/ }))
    expect(await screen.findByText('Boarding session not found.')).toBeTruthy()
  })

  it('shows an error with a retry when the page cannot load', async () => {
    let fail = true
    routes['GET /api/boarding/sessions/current'] = () => fail ? reply(500, { success: false, message: 'Something went wrong on the server.' }) : reply(200, { success: true, data: null })
    render(<BoardingAssistantPage {...props} />)
    expect(await screen.findByText('Something went wrong on the server.')).toBeTruthy()
    fail = false
    await userEvent.click(screen.getByRole('button', { name: /Try again/ }))
    expect(await screen.findByText('Which bus are you waiting for?')).toBeTruthy()
  })
})
