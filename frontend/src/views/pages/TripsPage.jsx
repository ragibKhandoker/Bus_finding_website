import React, { useCallback, useMemo, useRef, useState } from 'react'
import { CalendarDays, ChevronLeft, ChevronRight, History, Search } from 'lucide-react'
import { useTripChanges } from '../../controllers/useTrips'
import { ActiveTripPanel, TripRow } from '../components/Trips'
import { apiRequest as request } from '../../models/api'
import { formatDate, formatNumber, t } from '../../models/i18n'
import { money } from '../helpers'
import { errorText } from '../../models/messages'
import { PageHeading, SignInPrompt } from '../components/common'

// Trips per page: never more than this many cards on screen at once, so a long history stays short to scroll.
// Newer / Older (and the page numbers) move between pages; the month chips jump straight to any month.
export const TRIPS_PAGE = 10

// Page numbers to show: always the first and last, the current one and its neighbours, with gaps as null.
export function pageList(page, pages) {
  const keep = new Set([1, pages, page - 1, page, page + 1].filter((n) => n >= 1 && n <= pages))
  const list = []
  for (const n of [...keep].sort((a, b) => a - b)) {
    if (list.length && n - list[list.length - 1] > 1) list.push(null)
    list.push(n)
  }
  return list
}

const startOf = (trip) => new Date(trip.startedAt || trip.createdAt || 0)
const dayKey = (d) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
const monthKey = (d) => dayKey(d).slice(0, 7)

// "Today", "Yesterday", or the full date ("Saturday, 28 November", with the year when it is not this year).
export function dayLabel(date, now = new Date()) {
  const key = dayKey(date)
  if (key === dayKey(now)) return t('Today')
  const yesterday = new Date(now); yesterday.setDate(now.getDate() - 1)
  if (key === dayKey(yesterday)) return t('Yesterday')
  return formatDate(date, { weekday: 'long', day: 'numeric', month: 'long', ...(date.getFullYear() !== now.getFullYear() && { year: 'numeric' }) })
}

// Trips (newest first) split into days, each with its trip count and what was spent that day.
export function groupByDay(trips) {
  const days = []
  for (const trip of trips) {
    const date = startOf(trip)
    const key = dayKey(date)
    let day = days[days.length - 1]
    if (!day || day.key !== key) { day = { key, date, trips: [], fare: 0 }; days.push(day) }
    day.trips.push(trip)
    if (trip.status !== 'active') day.fare += Number(trip.fare || 0)
  }
  return days
}

// The months that have trips, newest first, for the month chips.
function monthsOf(trips) {
  const months = new Map()
  for (const trip of trips) {
    const date = startOf(trip)
    const key = monthKey(date)
    if (!months.has(key)) months.set(key, { key, date, count: 0 })
    months.get(key).count++
  }
  return [...months.values()]
}

function TripHistory({ trips, navigate }) {
  const sorted = useMemo(() => [...trips].sort((a, b) => startOf(b) - startOf(a)), [trips])
  const months = useMemo(() => monthsOf(sorted), [sorted])
  const [month, setMonth] = useState('all')
  const [page, setPage] = useState(1)
  const top = useRef(null)
  const inMonth = month === 'all' ? sorted : sorted.filter((trip) => monthKey(startOf(trip)) === month)
  const pages = Math.max(1, Math.ceil(inMonth.length / TRIPS_PAGE))
  const current = Math.min(page, pages)
  const visible = inMonth.slice((current - 1) * TRIPS_PAGE, current * TRIPS_PAGE)
  const days = groupByDay(visible)
  const from = (current - 1) * TRIPS_PAGE + 1
  const pick = (key) => { setMonth(key); setPage(1) }
  // A new page starts at its top, not wherever the last one was scrolled to.
  const go = (n) => {
    setPage(n)
    const el = top.current
    if (el?.scrollIntoView) el.scrollIntoView({ behavior: 'smooth', block: 'start' })
  }

  return <section className="trip-history" aria-label={t('Trip history')} ref={top}>
    {months.length > 1 && <div className="trip-months" role="toolbar" aria-label={t('Show trips from')}>
      <CalendarDays size={16} className="trip-months-icon" aria-hidden="true" />
      <button type="button" className={month === 'all' ? 'is-on' : ''} aria-pressed={month === 'all'} onClick={() => pick('all')}>
        {t('All')} <small>{formatNumber(sorted.length)}</small>
      </button>
      {months.map((m) => <button type="button" key={m.key} className={month === m.key ? 'is-on' : ''} aria-pressed={month === m.key} onClick={() => pick(m.key)}>
        {formatDate(m.date, { month: 'short', year: 'numeric' })} <small>{formatNumber(m.count)}</small>
      </button>)}
    </div>}
    {days.map((day) => <div className="trip-day" key={day.key}>
      <h3 className="trip-day-head">
        <span>{dayLabel(day.date)}</span>
        <small>{day.trips.length === 1 ? t('1 trip') : t('{count} trips', { count: formatNumber(day.trips.length) })}{day.fare > 0 && <> · {money(day.fare)}</>}</small>
      </h3>
      <div className="trip-day-list">
        {day.trips.map((trip) => <TripRow key={trip._id} trip={trip} onOpenRoute={(route) => navigate('Bus details', { route })} />)}
      </div>
    </div>)}
    {pages > 1 && <nav className="trip-pager" aria-label={t('Trip pages')}>
      <p className="trip-pager-count">{t('Showing {from}–{to} of {total} trips', { from: formatNumber(from), to: formatNumber(from + visible.length - 1), total: formatNumber(inMonth.length) })}</p>
      <div className="trip-pager-row">
        <button type="button" className="trip-pager-step" onClick={() => go(current - 1)} disabled={current === 1}>
          <ChevronLeft size={16} aria-hidden="true" /> {t('Newer')}
        </button>
        <div className="trip-pager-pages">
          {pageList(current, pages).map((n, i) => n === null
            ? <span key={`gap${i}`} className="trip-pager-gap" aria-hidden="true">…</span>
            : <button type="button" key={n} className={n === current ? 'is-on' : ''} aria-current={n === current ? 'page' : undefined}
              aria-label={t('Page {n}', { n: formatNumber(n) })} onClick={() => go(n)}>{formatNumber(n)}</button>)}
        </div>
        <button type="button" className="trip-pager-step" onClick={() => go(current + 1)} disabled={current === pages}>
          {t('Older')} <ChevronRight size={16} aria-hidden="true" />
        </button>
      </div>
    </nav>}
    <p className="trip-list-hint">{t('Tap a trip to see every detail of the ride.')}</p>
  </section>
}

export function TripsPage({ token, signedIn, openAuth, notify, navigate }) {
  const [trips, setTrips] = useState([])
  const [loading, setLoading] = useState(signedIn)
  const [error, setError] = useState('')
  // Reloads on open and whenever a trip is boarded or ended, so a finished trip shows up straight away.
  const load = useCallback(() => {
    if (!signedIn) return
    setLoading((current) => current || !trips.length)
    request('/trip/user', { token })
      .then((data) => { setTrips(data.data || []); setError('') })
      .catch((e) => setError(errorText(e)))
      .finally(() => setLoading(false))
  }, [token, signedIn]) // eslint-disable-line react-hooks/exhaustive-deps
  useTripChanges(load)
  const completed = trips.filter((trip) => trip.status !== 'active')
  const totals = { trips: completed.length, fare: completed.reduce((sum, trip) => sum + Number(trip.fare || 0), 0), gems: trips.reduce((sum, trip) => sum + Number(trip.gemsEarned || 0), 0) }
  return <div className="page inner-page trips-page">
    <PageHeading eyebrow={t('YOUR JOURNEY, ALL IN ONE PLACE')} title={t('Trip history.')} description={t('A little record of all the places you have been.')} icon={History} />
    {!signedIn ? <SignInPrompt openAuth={openAuth} message={t('Sign in to see your recent journeys.')} /> : <>
      <ActiveTripPanel token={token} signedIn={signedIn} notify={notify} />
      {loading ? <div className="empty-state"><span className="spinner" /> {t('Loading your trips…')}</div>
        : error ? <div className="empty-state panel"><span className="empty-icon"><History size={22} /></span><b>{t('Trip history unavailable')}</b><span>{error}</span><button className="button button-outline button-small" onClick={load}>{t('Try again')}</button></div>
        : trips.length ? <>
          <div className="trip-totals">
            <span><small>{t('Completed trips')}</small><b>{formatNumber(totals.trips)}</b></span>
            <span><small>{t('Spent on fares')}</small><b>{money(totals.fare)}</b></span>
            <span><small>{t('Gems earned')}</small><b>{formatNumber(totals.gems)}</b></span>
          </div>
          <TripHistory trips={trips} navigate={navigate} />
        </>
        : <div className="empty-state panel"><span className="empty-icon"><History size={22} /></span><b>{t('Your next trip starts here')}</b><span>{t('Board a bus from the search results and your trips will show up here.')}</span><button className="button button-green button-small" onClick={() => navigate('Find a bus')}><Search size={14} /> {t('Find a bus')}</button></div>}
    </>}
  </div>
}
