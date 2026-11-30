import React from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { TripsPage, TRIPS_PAGE, dayLabel, groupByDay, pageList } from './TripsPage'

const at = (iso) => ({ startedAt: iso, createdAt: iso })
const trip = (i, iso, extra = {}) => ({ _id: `t${i}`, status: 'completed', busName: 'Alif', source: 'Badda', destination: 'Mirpur 10', fare: 20, ...at(iso), ...extra })

describe('Trip history by day', () => {
  it('names today and yesterday, and spells out older days', () => {
    const now = new Date(2026, 10, 30, 12)
    expect(dayLabel(new Date(2026, 10, 30, 8), now)).toBe('Today')
    expect(dayLabel(new Date(2026, 10, 29, 23), now)).toBe('Yesterday')
    expect(dayLabel(new Date(2026, 10, 28, 9), now)).toContain('28')
    expect(dayLabel(new Date(2025, 4, 3, 9), now)).toContain('2025')
  })

  it('puts trips of the same day together, with the day\'s count and spend', () => {
    const days = groupByDay([
      trip(1, new Date(2026, 10, 30, 18).toISOString(), { fare: 10 }),
      trip(2, new Date(2026, 10, 30, 8).toISOString(), { fare: 25 }),
      trip(3, new Date(2026, 10, 30, 7).toISOString(), { status: 'active', fare: 0 }),
      trip(4, new Date(2026, 10, 28, 9).toISOString(), { fare: 15 }),
    ])
    expect(days.map((d) => d.trips.length)).toEqual([3, 1])
    expect(days.map((d) => d.fare)).toEqual([35, 15])
  })
})

describe('TripsPage', () => {
  beforeEach(() => {
    // 40 trips, a day apart, so they cross into the previous month.
    const trips = Array.from({ length: 40 }, (_, i) => trip(i, new Date(Date.now() - i * 86400_000).toISOString()))
    vi.stubGlobal('fetch', vi.fn((url) => Promise.resolve(new Response(JSON.stringify(
      String(url).includes('/trip/user') ? { success: true, data: trips } : { success: true, data: null }),
    { status: 200, headers: { 'Content-Type': 'application/json' } }))))
  })
  afterEach(() => { cleanup(); vi.unstubAllGlobals() })

  it('never shows more than one page of trips, and moves between pages', async () => {
    const user = userEvent.setup()
    render(<TripsPage token="tok" signedIn navigate={vi.fn()} notify={vi.fn()} openAuth={vi.fn()} />)
    await screen.findAllByTestId('trip')
    expect(TRIPS_PAGE).toBe(10)
    expect(screen.getAllByTestId('trip')).toHaveLength(10)
    expect(screen.getByRole('heading', { name: /Today/ })).toBeTruthy()
    expect(screen.getByText('Showing 1–10 of 40 trips')).toBeTruthy()
    expect(screen.getByRole('button', { name: /Newer/ }).disabled).toBe(true)

    await user.click(screen.getByRole('button', { name: /Older/ }))
    expect(screen.getAllByTestId('trip')).toHaveLength(10)
    expect(screen.getByText('Showing 11–20 of 40 trips')).toBeTruthy()
    expect(screen.queryByRole('heading', { name: /Today/ })).toBeNull()

    await user.click(screen.getByRole('button', { name: 'Page 4' }))
    expect(screen.getByText('Showing 31–40 of 40 trips')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Page 4' }).getAttribute('aria-current')).toBe('page')
    expect(screen.getByRole('button', { name: /Older/ }).disabled).toBe(true)
  })

  it('lists the first, last and nearby page numbers', () => {
    expect(pageList(1, 1)).toEqual([1])
    expect(pageList(1, 4)).toEqual([1, 2, null, 4])
    expect(pageList(5, 100)).toEqual([1, null, 4, 5, 6, null, 100])
    expect(pageList(100, 100)).toEqual([1, null, 99, 100])
  })

  it('jumps to one month with the month chips', async () => {
    const user = userEvent.setup()
    render(<TripsPage token="tok" signedIn navigate={vi.fn()} notify={vi.fn()} openAuth={vi.fn()} />)
    await screen.findAllByTestId('trip')
    const chips = within(screen.getByRole('toolbar', { name: 'Show trips from' })).getAllByRole('button')
    expect(chips[0].getAttribute('aria-pressed')).toBe('true') // All
    const older = chips[chips.length - 1]
    const count = Number(older.querySelector('small').textContent)
    await user.click(older)
    expect(older.getAttribute('aria-pressed')).toBe('true')
    expect(screen.getAllByTestId('trip')).toHaveLength(Math.min(count, TRIPS_PAGE))
  })
})
