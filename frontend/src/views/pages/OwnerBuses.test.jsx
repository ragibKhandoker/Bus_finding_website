import React from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { OwnerBusDetailsPage, OwnerBusFormPage, OwnerBusesPage } from './OwnerBusesPage'
import { busProblems, emptyBus } from '../../models/ownerBus'
import { ownerBusPath, pageFromPath, paramFromPath } from '../../controllers/router'

const ID = '3f2a1b4c-1111-4222-8333-444455556666'
const bus = (over = {}) => ({
  id: ID, registrationNumber: 'Dhaka Metro-Ba 11-1234', model: 'Hino AK1J', capacity: 40, busType: 'AC', status: 'ACTIVE', manufacturingYear: 2020, description: '',
  imageUrl: `/api/bus-owner/buses/${ID}/image?v=1`, createdAt: '2026-12-01T10:00:00Z', updatedAt: '2026-12-01T10:00:00Z',
  documents: [{ type: 'registration_certificate', url: `/api/bus-owner/buses/${ID}/documents/registration_certificate?v=1`, uploadedAt: '2026-12-01T10:00:00Z' }], ...over,
})

let routes, calls
const reply = (status, body) => Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }))
const listOf = (...rows) => reply(200, { data: rows, total: rows.length, totalPages: 1, stats: { total: rows.length, active: rows.length, inactive: 0 } })

beforeEach(() => {
  calls = []; routes = {}
  localStorage.clear()
  URL.createObjectURL = () => 'blob:file'
  URL.revokeObjectURL = () => {}
  vi.stubGlobal('fetch', vi.fn((url, options = {}) => {
    const { pathname, search } = new URL(url)
    const method = options.method || 'GET'
    const body = options.body && JSON.parse(options.body)
    calls.push({ method, path: pathname, search, body })
    const handler = routes[`${method} ${pathname}`]
    return handler ? handler({ body, search }) : reply(404, { success: false, message: 'Not found.' })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.restoreAllMocks() })

const props = (over = {}) => ({ token: 'tok', user: { role: 'bus_owner' }, signedIn: true, openAuth: vi.fn(), navigate: vi.fn(), notify: vi.fn(), ...over })
const png = (name = 'bus.png') => new File([new Uint8Array([137, 80, 78, 71])], name, { type: 'image/png' })

describe('bus rules and addresses', () => {
  it('requires every required field and a real seat count', () => {
    expect(Object.keys(busProblems(emptyBus())).sort()).toEqual(['busType', 'capacity', 'image', 'model', 'registration_certificate', 'registrationNumber'].sort())
    for (const capacity of ['0', '-4', '12.5', '999', '']) expect(busProblems({ ...emptyBus(), capacity }).capacity).toBeTruthy()
    expect(busProblems({ ...emptyBus(), capacity: '40', registrationNumber: 'ঢাকা মেট্রো-ব ১১-১২৩৪' })).not.toHaveProperty('registrationNumber')
    // Editing keeps the files already stored.
    expect(busProblems(emptyBus(), bus())).not.toHaveProperty('image')
  })

  it('gives each bus a details and an edit address', () => {
    expect(pageFromPath('/bus-owner/buses')).toBe('Owner buses')
    expect(pageFromPath('/bus-owner/buses/new')).toBe('Owner bus new')
    expect(pageFromPath(ownerBusPath(ID))).toBe('Owner bus')
    expect(pageFromPath(ownerBusPath(ID, true))).toBe('Owner bus edit')
    expect(paramFromPath(ownerBusPath(ID, true))).toBe(ID)
  })
})

describe('my buses', () => {
  it('is only for bus owners', () => {
    render(<OwnerBusesPage {...props({ user: { role: 'user' } })} />)
    expect(screen.getByText('This page is for bus owners')).toBeTruthy()
    expect(calls).toHaveLength(0)
  })

  it('tells an unverified owner to wait', async () => {
    routes['GET /api/bus-owner/buses'] = () => reply(403, { message: 'Forbidden' })
    render(<OwnerBusesPage {...props()} />)
    expect(await screen.findByText('Your organisation is not verified yet')).toBeTruthy()
  })

  it('lists, searches and deletes after confirming', async () => {
    const user = userEvent.setup()
    const p = props()
    let rows = [bus()]
    routes['GET /api/bus-owner/buses'] = () => listOf(...rows)
    routes[`DELETE /api/bus-owner/buses/${ID}`] = () => { rows = []; return reply(200, { success: true }) }
    render(<OwnerBusesPage {...p} />)
    expect(await screen.findByText('Dhaka Metro-Ba 11-1234')).toBeTruthy()
    expect(screen.getByText('40 seats')).toBeTruthy()

    await user.type(screen.getByRole('searchbox'), '11-12')
    await waitFor(() => expect(calls.some((c) => c.search.includes('search=11-12'))).toBe(true))

    await user.click(screen.getByRole('button', { name: /^Delete Dhaka/ }))
    expect(calls.some((c) => c.method === 'DELETE')).toBe(false)
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: /Yes, delete/ }))
    await waitFor(() => expect(p.notify).toHaveBeenCalledWith('Dhaka Metro-Ba 11-1234 was deleted.'))
    expect(await screen.findByText('No buses match')).toBeTruthy()
  })
})

describe('bus form', () => {
  it('adds a bus and shows a duplicate number on its field', async () => {
    const user = userEvent.setup()
    const p = props()
    let taken = true
    routes['POST /api/bus-owner/buses'] = () => (taken ? reply(409, { message: 'A bus with this registration number is already registered.' }) : reply(201, { data: bus() }))
    render(<OwnerBusFormPage {...p} />)
    await user.click(screen.getByRole('button', { name: /Add bus/ }))
    expect(screen.getByText('Enter the bus registration number.')).toBeTruthy()
    expect(calls).toHaveLength(0)

    await user.type(screen.getByLabelText(/^Bus registration number/), 'Dhaka Metro-Ba 11-1234')
    await user.type(screen.getByLabelText(/^Bus model/), 'Hino AK1J')
    await user.type(screen.getByLabelText(/^Capacity/), '40')
    await user.selectOptions(screen.getByLabelText(/^Bus type/), 'AC')
    await user.upload(screen.getByLabelText(/^Photo of the bus/), png())
    await user.upload(screen.getByLabelText(/^Registration certificate/), png('paper.png'))
    await waitFor(() => expect(screen.getAllByText('Ready to upload')).toHaveLength(2))
    await user.click(screen.getByRole('button', { name: /Add bus/ }))
    expect(await screen.findAllByText('A bus with this registration number is already registered.')).toHaveLength(2)

    taken = false
    await user.click(screen.getByRole('button', { name: /Add bus/ }))
    await waitFor(() => expect(p.navigate).toHaveBeenCalledWith('Owner bus', { route: ID, replace: true }))
    const { body } = calls.at(-1)
    expect(body).toMatchObject({ capacity: 40, busType: 'AC', status: 'ACTIVE' })
    expect(body.image).toMatch(/^data:image\/png/)
    expect(Object.keys(body)).not.toContain('ownerId')
  })

  it('edits with the saved values and keeps files that are not replaced', async () => {
    const user = userEvent.setup()
    routes[`GET /api/bus-owner/buses/${ID}`] = () => reply(200, { data: bus() })
    routes[`PUT /api/bus-owner/buses/${ID}`] = () => reply(200, { data: bus({ capacity: 52 }) })
    const p = props({ busId: ID })
    render(<OwnerBusFormPage {...p} />)
    const capacity = await screen.findByLabelText(/^Capacity/)
    expect(capacity.value).toBe('40')
    await user.clear(capacity)
    await user.type(capacity, '52')
    await user.click(screen.getByRole('button', { name: /Save changes/ }))
    await waitFor(() => expect(p.notify).toHaveBeenCalledWith('Dhaka Metro-Ba 11-1234 was updated.'))
    expect(calls.find((c) => c.method === 'PUT').body).toMatchObject({ capacity: 52, image: null, documents: {} })
  })
})

describe('bus details', () => {
  it('says so when the bus is not one of yours', async () => {
    render(<OwnerBusDetailsPage {...props({ busId: ID })} />)
    expect(await screen.findByText('Bus not found')).toBeTruthy()
  })
})
