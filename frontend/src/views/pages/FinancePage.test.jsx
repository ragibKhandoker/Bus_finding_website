import React from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { FinancePage, labelTableCells } from './FinancePage'
import { fuelTotal, periodRange, taka, takaShort } from '../../models/finance'

const owner = { role: 'bus_owner', name: 'Owner' }
const json = (body, status = 200) => Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }))
const BUS = { id: 'b1', registrationNumber: 'DHAKA-METRO-BA-11-2233', status: 'ACTIVE', hasDriver: true }

const report = (over = {}) => ({
  from: '2026-12-01', to: '2026-12-05',
  totals: { revenue: 12000, appRevenue: 9000, manualRevenue: 3000, expenses: 7500, profit: 4500, marginPercent: 37.5, fuelCost: 5000, fuelLitres: 50, fuelCubicMetres: 0, trips: 4 },
  categories: [{ category: 'FUEL', amount: 5000, sharePercent: 66.7 }, { category: 'DRIVER', amount: 2500, sharePercent: 33.3 }],
  buses: [{ busId: 'b1', registrationNumber: BUS.registrationNumber, trips: 4, revenue: 12000, fuel: 5000, crew: 2500, maintenance: 0, other: 0, expenses: 7500, profit: 4500, marginPercent: 37.5 }],
  trips: [{ tripId: 't1', code: 'SCH-0001', busId: 'b1', registrationNumber: BUS.registrationNumber, route: '7 · Gabtoli – Sadarghat', date: '2026-12-04', status: 'COMPLETED', revenue: 3000, expenses: 1200, profit: 1800 }],
  routes: [{ routeId: 'r1', route: '7 · Gabtoli – Sadarghat', trips: 1, revenue: 3000, expenses: 1200, profit: 1800 }],
  months: [{ month: '2026-11', revenue: 0, expenses: 0, profit: 0, fuelCost: 0, fuelLitres: 0, fuelCubicMetres: 0 },
    { month: '2026-12', revenue: 12000, expenses: 7500, profit: 4500, fuelCost: 5000, fuelLitres: 50, fuelCubicMetres: 0 }],
  fuel: [{ busId: 'b1', registrationNumber: BUS.registrationNumber, purchases: 2, litres: 50, cubicMetres: 0, cost: 5000, trips: 4, costPerTrip: 1250, months: [] }],
  insights: { highestExpenseBus: { id: 'b1', name: BUS.registrationNumber, amount: 7500 }, mostProfitableBus: { id: 'b1', name: BUS.registrationNumber, amount: 4500 }, mostProfitableRoute: null },
  anomalies: [{ kind: 'FUEL_SPIKE', busId: 'b1', registrationNumber: BUS.registrationNumber, category: 'FUEL', date: '2026-12-04', amount: 4000, usual: 1000, ratio: 4, recordId: 'f1' }],
  unlinkedExpenses: 0, unlinkedRevenue: 0, ...over,
})
const FUEL = { id: 'f1', busId: 'b1', registrationNumber: BUS.registrationNumber, tripId: null, tripCode: null, fuelType: 'DIESEL', unit: 'LITRE', quantity: 40, unitPrice: 100,
  totalAmount: 4000, purchasedAt: '2026-12-04T03:00:00Z', date: '2026-12-04', stationName: 'Meghna Filling Station', notes: null, hasReceipt: false, createdAt: '2026-12-04T03:05:00Z', updatedAt: '2026-12-04T03:05:00Z' }

// A fake finance API: answers by path and method, and keeps every call for the checks.
function stubApi({ buses = [BUS], busesStatus = 200, summary = report(), fuel = [FUEL] } = {}) {
  const calls = []
  vi.stubGlobal('fetch', vi.fn((url, init = {}) => {
    const u = new URL(String(url))
    const method = init.method || 'GET'
    calls.push({ path: u.pathname, method, query: Object.fromEntries(u.searchParams), body: init.body ? JSON.parse(init.body) : null })
    if (u.pathname === '/api/finance/buses') return busesStatus === 200 ? json({ success: true, data: buses }) : json({ success: false, message: 'Your organisation is not verified yet.' }, busesStatus)
    if (u.pathname === '/api/finance/summary') return json({ success: true, data: summary })
    if (u.pathname === '/api/finance/fuel' && method === 'GET') return json({ success: true, page: 1, pageSize: 15, total: fuel.length, totalPages: 1, sum: fuel.reduce((s, f) => s + f.totalAmount, 0), data: fuel })
    if (u.pathname === '/api/finance/fuel' && method === 'POST') return json({ success: true, message: 'Fuel expense added.', data: FUEL }, 201)
    if (u.pathname.startsWith('/api/finance/fuel/') && method === 'DELETE') return json({ success: true, message: 'Fuel expense deleted.' })
    if (u.pathname.endsWith('/trips')) return json({ success: true, data: [] })
    return json({ success: true, data: [] })
  }))
  return calls
}

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const section = async (name) => fireEvent.click(await screen.findByRole('button', { name: new RegExp(`^${name}`) }))
const open = (props = {}) => render(<FinancePage token="tok" user={owner} signedIn openAuth={() => {}} navigate={vi.fn()} notify={vi.fn()} {...props} />)

describe('finance helpers', () => {
  it('formats taka with the Bangladeshi grouping and a real minus sign', () => {
    expect(taka(123456.5)).toBe('৳1,23,456.50')
    expect(taka(-2500)).toBe('−৳2,500')
    expect(taka(300, { sign: true })).toBe('+৳300')
    expect(takaShort(250000)).toBe('৳2.5L')
  })

  it('works out the fuel total like the server, to the paisa', () => {
    expect(fuelTotal('12.5', '98.75')).toBe(1234.38)
    expect(fuelTotal('', '100')).toBeNull()
  })

  it('turns the period choices into Dhaka day ranges', () => {
    expect(periodRange('today', '2026-12-05')).toEqual({ from: '2026-12-05', to: '2026-12-05' })
    expect(periodRange('7d', '2026-12-05')).toEqual({ from: '2026-11-29', to: '2026-12-05' })
    expect(periodRange('month', '2026-12-05')).toEqual({ from: '2026-12-01', to: '2026-12-05' })
    expect(periodRange('lastMonth', '2026-03-10')).toEqual({ from: '2026-02-01', to: '2026-02-28' })
    expect(periodRange('week', '2026-12-05')).toEqual({ from: '2026-12-05', to: '2026-12-05' }) // 5 Dec 2026 is a Saturday
    expect(periodRange('custom', '2026-12-05', { from: '2026-10-01', to: '2026-10-31' })).toEqual({ from: '2026-10-01', to: '2026-10-31' })
  })
})

describe('tables on phones', () => {
  it('gives every cell its column name, but not the screen-reader-only action column', () => {
    const root = document.createElement('div')
    root.innerHTML = '<table class="fin-table"><thead><tr><th>Bus</th><th>Revenue</th><th><span class="sr-only">Actions</span></th></tr></thead>'
      + '<tbody><tr><td>DHAKA-11</td><td>৳0</td><td>x</td></tr><tr><td colspan="3">No records</td></tr></tbody></table>'
    labelTableCells(root)
    const cells = root.querySelectorAll('td')
    expect([...cells].map((c) => c.getAttribute('data-label'))).toEqual(['Bus', 'Revenue', '', ''])
    expect(root.querySelector('table').classList.contains('is-stackable')).toBe(true)
  })
})

describe('finance page', () => {
  it('is only for bus owners', () => {
    stubApi()
    open({ user: { role: 'commuter' } })
    expect(screen.getByText('This page is for bus owners')).toBeTruthy()
  })

  it('explains that an unverified organisation must wait for approval', async () => {
    stubApi({ busesStatus: 403 })
    open()
    expect(await screen.findByText('Your organisation is not verified yet')).toBeTruthy()
  })

  it('asks for a bus before anything can be recorded', async () => {
    stubApi({ buses: [] })
    open()
    expect(await screen.findByText('Add a bus first')).toBeTruthy()
  })

  it('opens no section until the owner picks one', async () => {
    const calls = stubApi()
    open()
    expect(await screen.findByRole('button', { name: /^Financial overview/ })).toBeTruthy()
    expect(screen.queryByRole('button', { name: /All sections/ })).toBeNull()
    expect(calls.some((c) => c.path === '/api/finance/summary')).toBe(false)
  })

  it('shows the totals, insights and an information-only alert on the overview', async () => {
    const calls = stubApi()
    open()
    await section('Financial overview')
    expect((await screen.findAllByText('৳12,000')).length).toBeGreaterThan(0)
    expect(screen.getAllByText('+৳4,500').length).toBeGreaterThan(0)
    expect(screen.getByText('Margin 37.5%')).toBeTruthy()
    expect(screen.getAllByText('Revenue vs expenses by month')[0].closest('figure')).toBeTruthy()
    expect(screen.getByText(/Fuel purchase of ৳4,000 is 4× this bus’s usual ৳1,000/)).toBeTruthy()
    const summary = calls.find((c) => c.path === '/api/finance/summary')
    expect(summary.query.from).toBeTruthy()
    expect(screen.getByText('All records · tap a period to narrow it down')).toBeTruthy()
    expect(screen.queryByRole('button', { pressed: true })).toBeNull()
  })

  it('refetches for another period and bus', async () => {
    const calls = stubApi()
    open()
    await section('Financial overview')
    await screen.findAllByText('৳12,000')
    fireEvent.click(screen.getByRole('button', { name: 'Today' }))
    await waitFor(() => expect(calls.filter((c) => c.path === '/api/finance/summary').some((c) => c.query.from === c.query.to)).toBe(true))
    expect(screen.getByRole('button', { name: 'Today' }).getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(screen.getByRole('button', { name: 'Today' }))
    expect(screen.getByRole('button', { name: 'Today' }).getAttribute('aria-pressed')).toBe('false')
    expect(screen.getByText('All records · tap a period to narrow it down')).toBeTruthy()
  })

  it('lists fuel, and deletes a record only after confirming', async () => {
    const calls = stubApi()
    open()
    await section('Fuel expenses')
    expect(await screen.findByText('Meghna Filling Station')).toBeTruthy()
    expect(screen.getByText('1 records · ৳4,000 in total')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Delete' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText(/will be removed from all totals/)).toBeTruthy()
    expect(calls.some((c) => c.method === 'DELETE')).toBe(false)
    fireEvent.click(within(dialog).getByRole('button', { name: 'Yes, delete' }))
    await waitFor(() => expect(calls.some((c) => c.method === 'DELETE' && c.path === '/api/finance/fuel/f1')).toBe(true))
  })

  it('adds fuel with the total worked out from quantity × price', async () => {
    const calls = stubApi()
    open()
    await section('Fuel expenses')
    fireEvent.click(await screen.findByRole('button', { name: 'Add fuel' }))
    const dialog = await screen.findByRole('dialog')
    fireEvent.change(within(dialog).getByLabelText(/Bus/, { selector: 'select' }), { target: { value: 'b1' } })
    expect(within(dialog).getByLabelText(/Fuel type/).value).toBe('')
    expect(within(dialog).getByLabelText(/Purchase date/).value).toBe('')
    fireEvent.change(within(dialog).getByLabelText(/Fuel type/), { target: { value: 'DIESEL' } })
    fireEvent.change(within(dialog).getByLabelText(/Purchase date/), { target: { value: '2026-12-04T09:00' } })
    fireEvent.change(within(dialog).getByLabelText(/Quantity/), { target: { value: '40' } })
    fireEvent.change(within(dialog).getByLabelText(/Price per/), { target: { value: '102.5' } })
    fireEvent.change(within(dialog).getByLabelText(/station/i), { target: { value: 'Meghna Filling Station' } })
    expect(within(dialog).getByText('৳4,100')).toBeTruthy()
    fireEvent.submit(dialog.querySelector('form'))
    await waitFor(() => expect(calls.some((c) => c.method === 'POST')).toBe(true))
    const post = calls.find((c) => c.method === 'POST')
    expect(post.body).toMatchObject({ busId: 'b1', fuelType: 'DIESEL', unit: 'LITRE', quantity: 40, unitPrice: 102.5, stationName: 'Meghna Filling Station' })
  })

  it('shows bus-wise and trip-wise profit on the revenue tab', async () => {
    stubApi()
    open()
    await section('Revenue & profit')
    expect(await screen.findByText('Bus-wise summary')).toBeTruthy()
    expect(screen.getByText('SCH-0001')).toBeTruthy()
    expect(screen.getAllByText('+৳1,800').length).toBeGreaterThan(0)
  })
})
