import React, { useCallback, useEffect, useState } from 'react'
import { ArrowLeft, BusFront, CalendarDays, Loader2, ReceiptText, RefreshCw, Search, Wallet } from 'lucide-react'
import { formatDateTime, t } from '../../models/i18n'
import { errorText } from '../../models/messages'
import { PAYMENT_LABELS, STATUS_LABELS, STATUS_TONE, bookingApi, money } from '../../models/bookings'
import { Pager } from '../components/Pager'

// /admin/bookings: every on-demand pickup booking, the active ones, cash payment records and the daily cash
// collected per bus. Admins only (the server checks the role on every request).
const TABS = [['all', 'All bookings'], ['active', 'Active now'], ['payments', 'Payment records'], ['daily', 'Daily cash']]
const STATUSES = ['', 'PENDING', 'ACCEPTED', 'BOARDED', 'COMPLETED', 'REJECTED', 'CANCELLED', 'EXPIRED']
const dhakaToday = () => new Date(Date.now() + 6 * 3600 * 1000).toISOString().slice(0, 10)

export function AdminBookingsPage({ token, signedIn, isAdmin, openAuth, navigate }) {
  const [tab, setTab] = useState('all')
  if (!signedIn || !isAdmin) return <div className="page inner-page bk-page"><section className="bk-card bk-empty"><b>{t('Admins only')}</b>
    <span>{t('Sign in with an administrator account to see bookings and cash reports.')}</span>
    <button type="button" className="bk-primary" onClick={openAuth}>{t('Admin sign in')}</button></section></div>
  return <div className="page inner-page bk-page bk-admin">
    <button type="button" className="bk-link" onClick={() => navigate('Admin')}><ArrowLeft size={14} /> {t('Back to admin')}</button>
    <section className="bk-hero"><span className="bk-hero-icon" aria-hidden="true"><ReceiptText size={22} /></span>
      <div><small>{t('ADMIN')}</small><h1>{t('Bus bookings & cash')}</h1><p>{t('On-demand pickup bookings, their cash payments and what each bus collected.')}</p></div></section>
    <div className="bk-tabs" role="tablist">{TABS.map(([id, label]) => <button key={id} type="button" role="tab" aria-selected={tab === id} className={tab === id ? 'is-on' : ''} onClick={() => setTab(id)}>{t(label)}</button>)}</div>
    {tab === 'all' && <AllBookings token={token} />}
    {tab === 'active' && <SimpleList load={() => bookingApi.adminActive(token)} empty={t('No active bookings right now.')} />}
    {tab === 'payments' && <Payments token={token} />}
    {tab === 'daily' && <Daily token={token} />}
  </div>
}

function BookingRow({ b }) {
  return <tr>
    <td className="bk-mono">{b.bookingId}</td>
    <td>{b.passenger?.name || '—'}</td>
    <td>{t(b.busName)}<small>{b.busCode}</small></td>
    <td>{t(b.pickup.name)} → {t(b.destination.name)}</td>
    <td><span className={`bk-status tone-${STATUS_TONE[b.status]}`}>{t(STATUS_LABELS[b.status] || b.status)}</span></td>
    <td>{money(b.fare)}<small className={b.paymentStatus === 'PAID' ? 'is-paid' : ''}>{t(PAYMENT_LABELS[b.paymentStatus])}</small></td>
    <td>{formatDateTime(b.createdAt)}</td>
  </tr>
}

function Table({ items }) {
  return <div className="bk-table-wrap"><table className="bk-table">
    <thead><tr><th>{t('Booking ID')}</th><th>{t('Passenger')}</th><th>{t('Bus')}</th><th>{t('Pickup → destination')}</th><th>{t('Status')}</th><th>{t('Fare')}</th><th>{t('Booked')}</th></tr></thead>
    <tbody>{items.map((b) => <BookingRow key={b.bookingId} b={b} />)}</tbody>
  </table></div>
}

function useLoad(load, deps) {
  const [state, setState] = useState({ status: 'loading', data: null })
  const reload = useCallback(async () => {
    setState((now) => ({ ...now, status: 'loading' }))
    try { setState({ status: 'ready', data: await load() }) } catch (e) { setState({ status: 'error', error: errorText(e) }) }
  }, deps) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { reload() }, [reload])
  return [state, reload]
}

const Loading = () => <div className="bk-card bk-loading"><Loader2 size={18} className="bk-spin" /> {t('Loading…')}</div>

function AllBookings({ token }) {
  const [status, setStatus] = useState('')
  const [q, setQ] = useState('')
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [state, reload] = useLoad(() => bookingApi.adminList({ status, q: search, page }, token), [status, search, page, token])
  const pages = state.data ? Math.max(1, Math.ceil(state.data.total / 20)) : 1
  return <section className="bk-card">
    <form className="bk-filters" onSubmit={(e) => { e.preventDefault(); setPage(1); setSearch(q.trim()) }}>
      <label><span>{t('Status')}</span><select value={status} onChange={(e) => { setStatus(e.target.value); setPage(1) }}>
        {STATUSES.map((s) => <option key={s} value={s}>{s ? t(STATUS_LABELS[s]) : t('All statuses')}</option>)}</select></label>
      <label><span>{t('Booking ID')}</span><input value={q} onChange={(e) => setQ(e.target.value)} placeholder="SD-2026-XXXXXX" /></label>
      <button type="submit" className="bk-primary"><Search size={15} /> {t('Search')}</button>
      <button type="button" className="bk-secondary" onClick={reload}><RefreshCw size={15} /> {t('Refresh')}</button>
    </form>
    {state.status === 'loading' ? <Loading /> : state.status === 'error' ? <p className="bk-error">{state.error}</p>
      : !state.data.data.length ? <p className="bk-muted">{t('No bookings match.')}</p>
        : <><p className="bk-muted">{t('{n} bookings', { n: state.data.total })}</p><Table items={state.data.data} />
          <Pager page={page} pages={pages} onPage={setPage} label={t('Booking pages')} /></>}
  </section>
}

function SimpleList({ load, empty }) {
  const [state, reload] = useLoad(load, [])
  return <section className="bk-card">
    <button type="button" className="bk-secondary" onClick={reload}><RefreshCw size={15} /> {t('Refresh')}</button>
    {state.status === 'loading' ? <Loading /> : state.status === 'error' ? <p className="bk-error">{state.error}</p>
      : !state.data.data.length ? <p className="bk-muted">{empty}</p> : <Table items={state.data.data} />}
  </section>
}

function Payments({ token }) {
  const [page, setPage] = useState(1)
  const [state] = useLoad(() => bookingApi.adminPayments(page, token), [page, token])
  const pages = state.data ? Math.max(1, Math.ceil(state.data.total / 20)) : 1
  return <section className="bk-card">
    {state.status === 'loading' ? <Loading /> : state.status === 'error' ? <p className="bk-error">{state.error}</p>
      : !state.data.data.length ? <p className="bk-muted">{t('No cash payments recorded yet.')}</p>
        : <><div className="bk-table-wrap"><table className="bk-table">
          <thead><tr><th>{t('Booking ID')}</th><th>{t('Passenger')}</th><th>{t('Bus')}</th><th>{t('Fare')}</th><th>{t('Method')}</th><th>{t('Confirmed at')}</th></tr></thead>
          <tbody>{state.data.data.map((b) => <tr key={b.bookingId}><td className="bk-mono">{b.bookingId}</td><td>{b.passenger?.name || '—'}</td>
            <td>{t(b.busName)}<small>{b.busCode}</small></td><td>{money(b.fare)}</td><td>{t('Cash')}</td><td>{formatDateTime(b.paymentConfirmedAt)}</td></tr>)}</tbody>
        </table></div><Pager page={page} pages={pages} onPage={setPage} label={t('Payment pages')} /></>}
  </section>
}

function Daily({ token }) {
  const [date, setDate] = useState(dhakaToday())
  const [state] = useLoad(() => bookingApi.dailyCollections(date, token), [date, token])
  const r = state.data?.data
  return <section className="bk-card">
    <label className="bk-filters"><span><CalendarDays size={14} /> {t('Day')}</span><input type="date" value={date} max={dhakaToday()} onChange={(e) => setDate(e.target.value || dhakaToday())} /></label>
    {state.status === 'loading' ? <Loading /> : state.status === 'error' ? <p className="bk-error">{state.error}</p> : <>
      <div className="bk-crew-stats">
        <div className="bk-card bk-stat tone-go"><Wallet size={18} /><span><small>{t('Cash collected')}</small><b>{money(r.cashCollected)}</b></span></div>
        <div className="bk-card bk-stat"><ReceiptText size={18} /><span><small>{t('Paid bookings')}</small><b>{r.paidBookings}</b></span></div>
        <div className={`bk-card bk-stat ${r.cashOutstanding > 0 ? 'tone-wait' : ''}`}><Wallet size={18} /><span><small>{t('Not paid yet')}</small><b>{money(r.cashOutstanding)}</b></span></div>
      </div>
      {!r.byBus.length ? <p className="bk-muted">{t('No cash was collected on this day.')}</p>
        : <div className="bk-table-wrap"><table className="bk-table">
          <thead><tr><th>{t('Bus')}</th><th>{t('Route')}</th><th>{t('Collected by')}</th><th>{t('Paid bookings')}</th><th>{t('Cash')}</th></tr></thead>
          <tbody>{r.byBus.map((row) => <tr key={`${row.vehicleId}-${row.driverId}`}><td><BusFront size={13} /> {row.busCode}</td><td>{t(row.busName)}{row.routeNumber ? ` · ${row.routeNumber}` : ''}</td>
            <td>{row.driverName || '—'}</td><td>{row.paidBookings}</td><td><b>{money(row.cashCollected)}</b></td></tr>)}</tbody>
        </table></div>}
    </>}
  </section>
}
