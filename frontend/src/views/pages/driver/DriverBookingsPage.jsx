import React, { useCallback, useEffect, useState } from 'react'
import { BadgeCheck, Ban, BusFront, Check, CheckCheck, Inbox, Loader2, MapPin, Navigation, Phone, Search, UserRound, Users, Wallet, X } from 'lucide-react'
import { DriverLayout } from '../../components/driver/ops/DriverShell'
import { formatDateTime, t } from '../../../models/i18n'
import { errorText } from '../../../models/messages'
import { BOOKING_POLL_MS, PAYMENT_LABELS, STATUS_LABELS, STATUS_TONE, bookingApi, etaText, km, money } from '../../../models/bookings'

// /driver/bookings: the bus crew's (driver/conductor's) pickup requests. Answer requests, stop at the pickup
// checkpoint, verify the passenger by their Booking ID, confirm boarding, take the fare in cash and confirm it, and
// confirm the drop-off. The server checks every step and only shows this crew member's own buses' bookings.
export function DriverBookingsPage(props) {
  return <DriverLayout page="Driver bookings" title={t('Pickup bookings')} {...props}><Body {...props} /></DriverLayout>
}

function Body({ token, notify }) {
  const [queue, setQueue] = useState({ status: 'loading', items: [] })
  const [summary, setSummary] = useState(null)
  const [found, setFound] = useState(null) // the booking looked up by ID
  const load = useCallback(async () => {
    try {
      const [q, s] = await Promise.all([bookingApi.queue(token), bookingApi.summary(token)])
      setQueue({ status: 'ready', items: q.data || [] }); setSummary(s.data)
    } catch (e) { setQueue((now) => (now.status === 'ready' ? now : { status: 'error', items: [], error: errorText(e) })) }
  }, [token])
  useEffect(() => {
    load()
    const timer = window.setInterval(load, BOOKING_POLL_MS)
    return () => window.clearInterval(timer)
  }, [load])
  // After any action, the list, the summary and the looked-up booking show the new state.
  const changed = (booking, message) => {
    if (message) notify?.(t(message))
    setFound((now) => (now && now.bookingId === booking.bookingId ? booking : now))
    load()
  }

  const pending = queue.items.filter((b) => b.status === 'PENDING')
  const accepted = queue.items.filter((b) => b.status === 'ACCEPTED')
  const onBoard = queue.items.filter((b) => b.status === 'BOARDED')
  return <div className="do-content bk-crew">
    {summary && <div className="bk-crew-stats" aria-label={t("Today's bookings")}>
      <Stat icon={Inbox} label={t('Requests today')} value={summary.requests} />
      <Stat icon={CheckCheck} label={t('Completed')} value={summary.completed} />
      <Stat icon={Wallet} label={t('Cash collected')} value={money(summary.cashCollected)} tone="go" />
      <Stat icon={Wallet} label={t('Cash still due')} value={money(summary.cashPending)} tone={summary.cashPending > 0 ? 'wait' : ''} />
    </div>}

    <LookUp token={token} found={found} setFound={setFound} onChanged={changed} />

    {queue.status === 'loading' ? <div className="bk-card bk-loading"><Loader2 size={18} className="bk-spin" /> {t('Loading…')}</div>
      : queue.status === 'error' ? <p className="bk-error" role="alert">{queue.error}</p>
        : <>
          <Group title={t('New pickup requests')} icon={Inbox} items={pending} empty={t('No new requests. Passengers who book your bus appear here.')} token={token} onChanged={changed} />
          <Group title={t('Accepted pickups')} icon={Navigation} items={accepted} empty={t('No pickups waiting.')} token={token} onChanged={changed} />
          <Group title={t('On board')} icon={Users} items={onBoard} empty={t('No booked passengers on board.')} token={token} onChanged={changed} />
        </>}
  </div>
}

const Stat = ({ icon: Icon, label, value, tone = '' }) => <div className={`bk-card bk-stat ${tone ? `tone-${tone}` : ''}`}><Icon size={18} /><span><small>{label}</small><b>{value}</b></span></div>

function Group({ title, icon: Icon, items, empty, token, onChanged }) {
  return <section className="bk-group" aria-label={title}>
    <h2><Icon size={17} /> {title} <span>{items.length}</span></h2>
    {!items.length ? <p className="bk-muted">{empty}</p> : items.map((b) => <CrewBooking key={b.bookingId} booking={b} token={token} onChanged={onChanged} />)}
  </section>
}

// The conductor types the Booking ID the passenger shows; only this crew's bookings are found.
function LookUp({ token, found, setFound, onChanged }) {
  const [code, setCode] = useState('')
  const [state, setState] = useState({ busy: false, error: '' })
  const search = async (e) => {
    e.preventDefault()
    if (!code.trim()) return
    setState({ busy: true, error: '' }); setFound(null)
    try { const res = await bookingApi.search(code, token); setFound(res.data); setState({ busy: false, error: '' }) }
    catch (err) { setState({ busy: false, error: errorText(err) }) }
  }
  return <section className="bk-card bk-lookup" aria-label={t('Verify a passenger')}>
    <h2><Search size={17} /> {t('Verify a passenger')}</h2>
    <p className="bk-muted">{t('Type the Booking ID the passenger shows you.')}</p>
    <form onSubmit={search} className="bk-lookup-form">
      <input value={code} onChange={(e) => setCode(e.target.value.toUpperCase())} placeholder="SD-2026-XXXXXX" aria-label={t('Booking ID')} autoComplete="off" spellCheck="false" />
      <button type="submit" className="bk-primary" disabled={state.busy || !code.trim()}>{state.busy ? <Loader2 size={16} className="bk-spin" /> : <Search size={16} />} {t('Search')}</button>
    </form>
    {state.error && <p className="bk-error" role="alert">{state.error}</p>}
    {found && <CrewBooking booking={found} token={token} onChanged={onChanged} verifying onClose={() => setFound(null)} />}
  </section>
}

// One booking with the actions its state allows. Every action is checked again on the server.
function CrewBooking({ booking: b, token, onChanged, verifying = false, onClose }) {
  const [busy, setBusy] = useState('')
  const [error, setError] = useState('')
  const [asking, setAsking] = useState(null) // 'reject' | 'cancel-pickup': waiting for a reason
  const [reason, setReason] = useState('')
  const run = async (key, call, message) => {
    if (busy) return
    setBusy(key); setError('')
    try { const res = await call(); onChanged(res.data, res.message || message); setAsking(null); setReason('') }
    catch (e) { setError(errorText(e)) } finally { setBusy('') }
  }
  const button = (key, label, Icon, call, cls = 'bk-primary', disabled = false) =>
    <button type="button" className={cls} disabled={Boolean(busy) || disabled} onClick={() => run(key, call)}>
      {busy === key ? <Loader2 size={15} className="bk-spin" /> : <Icon size={15} />} {label}</button>
  const track = b.tracking
  const unpaid = b.paymentStatus !== 'PAID'
  return <article className={`bk-card bk-crew-item tone-${STATUS_TONE[b.status]}`} data-testid="bk-crew-booking">
    <div className="bk-active-head">
      <span className="bk-mono bk-crew-code">{b.bookingId}</span>
      <span className={`bk-status tone-${STATUS_TONE[b.status]}`}>{t(STATUS_LABELS[b.status] || b.status)}</span>
      {verifying && onClose && <button type="button" className="bk-icon" onClick={onClose} aria-label={t('Close')}><X size={15} /></button>}
    </div>
    <div className="bk-passenger">
      <span className="bk-avatar" aria-hidden="true"><UserRound size={18} /></span>
      <div><b>{b.passenger?.name || t('Passenger')} {b.passenger?.verified && <BadgeCheck size={14} aria-label={t('Verified')} />}</b>
        {b.passenger?.phone && <a href={`tel:${b.passenger.phone}`} className="bk-link"><Phone size={12} /> {b.passenger.phone}</a>}</div>
      <div className="bk-fare"><b>{money(b.fare)}</b><small className={unpaid ? '' : 'is-paid'}>{t(PAYMENT_LABELS[b.paymentStatus])}</small></div>
    </div>
    <dl className="bk-facts">
      <div><dt><MapPin size={12} /> {t('Pickup')}</dt><dd>{t(b.pickup.name)}</dd></div>
      <div><dt><MapPin size={12} /> {t('Destination')}</dt><dd>{t(b.destination.name)}</dd></div>
      <div><dt><BusFront size={12} /> {t('Bus')}</dt><dd>{b.busCode || t(b.busName)}</dd></div>
      <div><dt>{t('Requested')}</dt><dd>{formatDateTime(b.createdAt)}</dd></div>
      {b.status === 'ACCEPTED' && <div><dt>{t('To pickup')}</dt><dd>{track && track.freshness !== 'not-live'
        ? (track.passed ? t('At or past the pickup') : [km(track.kmToPickup), etaText(track.etaMinutes)].filter(Boolean).join(' · ') || t('On the way'))
        : t('Share your live location to see it')}</dd></div>}
      {b.boardedAt && <div><dt>{t('Boarded')}</dt><dd>{formatDateTime(b.boardedAt)}</dd></div>}
      {b.paymentConfirmedAt && <div><dt>{t('Cash received')}</dt><dd>{formatDateTime(b.paymentConfirmedAt)}</dd></div>}
    </dl>
    {verifying && b.status === 'ACCEPTED' && <p className="bk-cash"><Check size={15} /> {t('Check the passenger matches the name above, then confirm boarding.')}</p>}

    {asking && <div className="bk-reason">
      <label htmlFor={`reason-${b.bookingId}`}>{asking === 'reject' ? t('Why can you not take this passenger? (optional)') : t('Why can the bus not pick them up?')}</label>
      <input id={`reason-${b.bookingId}`} value={reason} maxLength={300} onChange={(e) => setReason(e.target.value)}
        placeholder={asking === 'reject' ? t('e.g. Bus is full') : t('e.g. Road closed at Rampura')} />
    </div>}
    {error && <p className="bk-error" role="alert">{error}</p>}
    <div className="bk-bus-actions">
      {asking ? <>
        <button type="button" className="bk-secondary" onClick={() => { setAsking(null); setReason('') }} disabled={Boolean(busy)}>{t('Back')}</button>
        {asking === 'reject'
          ? button('reject', t('Reject request'), Ban, () => bookingApi.reject(b.bookingId, reason, token), 'bk-danger')
          : button('cancel-pickup', t('Cancel pickup'), Ban, () => bookingApi.cancelPickup(b.bookingId, reason, token), 'bk-danger', !reason.trim())}
      </> : <>
        {b.status === 'PENDING' && <>
          <button type="button" className="bk-danger-outline" onClick={() => setAsking('reject')} disabled={Boolean(busy)}><X size={15} /> {t('Reject')}</button>
          {button('accept', t('Accept request'), Check, () => bookingApi.accept(b.bookingId, token))}
        </>}
        {b.status === 'ACCEPTED' && <>
          <button type="button" className="bk-danger-outline" onClick={() => setAsking('cancel-pickup')} disabled={Boolean(busy)}><Ban size={15} /> {t("Can't pick up")}</button>
          {button('board', t('Confirm boarding'), Users, () => bookingApi.board(b.bookingId, token))}
        </>}
        {['BOARDED', 'COMPLETED'].includes(b.status) && unpaid && button('pay', t('Confirm cash payment'), Wallet, () => bookingApi.confirmPayment(b.bookingId, token), 'bk-cash-button')}
        {b.status === 'BOARDED' && button('complete', t('Confirm drop-off'), CheckCheck, () => bookingApi.complete(b.bookingId, token), unpaid ? 'bk-secondary' : 'bk-primary')}
      </>}
    </div>
  </article>
}
