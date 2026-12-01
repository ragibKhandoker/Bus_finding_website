import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import {
  ArrowDownUp, BadgeCheck, BusFront, Check, Clock3, Copy, Crosshair, Footprints, History, Info, Loader2, Map as MapIcon, MapPin, Navigation, Radio,
  RefreshCw, Search, ShieldCheck, Users, Wallet, X, Zap,
} from 'lucide-react'
import GoogleMapView from '../components/GoogleMapView'
import { RequireSignIn } from '../components/PageParts'
import { formatDateTime, formatTime, t } from '../../models/i18n'
import { errorText } from '../../models/messages'
import {
  BOOKING_POLL_MS, PAYMENT_LABELS, STATUS_LABELS, STATUS_TONE, STEPS, bookingApi, currentPosition, etaText, isActive, km, money, searchCheckpoints,
} from '../../models/bookings'

// "Book a bus" (Pathao-style on-demand pickup): choose a pickup checkpoint and a destination, see the buses whose
// route passes both in that order, book one, and follow it until the crew confirms the drop-off. The fare is paid in
// cash to the conductor; the passenger shows the Booking ID instead of a QR code.

const Hero = () => <section className="bk-hero">
  <div className="bk-hero-text">
    <span className="bk-eyebrow"><BusFront size={14} /> {t('ON-DEMAND PICKUP')}</span>
    <h1>{t('Book a bus')}</h1>
    <p>{t('Ask a bus on your route to stop for you at your checkpoint. Pay the fare in cash on the bus.')}</p>
  </div>
  <ul className="bk-hero-points">
    <li><MapPin size={15} /> {t('Pickup at real checkpoints')}</li>
    <li><Radio size={15} /> {t('Live arrival time')}</li>
    <li><Wallet size={15} /> {t('Pay cash on board')}</li>
  </ul>
</section>

// Website width: the planner and lists on the left, a large map that stays in view on the right.
const WIDE = '(min-width: 980px)'
function useWide() {
  const query = () => typeof window !== 'undefined' && typeof window.matchMedia === 'function' && window.matchMedia(WIDE).matches
  const [wide, setWide] = useState(query)
  useEffect(() => {
    if (typeof window.matchMedia !== 'function') return undefined
    const list = window.matchMedia(WIDE)
    const change = () => setWide(list.matches)
    list.addEventListener?.('change', change)
    return () => list.removeEventListener?.('change', change)
  }, [])
  return wide
}

// The trip on a map, or a friendly placeholder until both ends are chosen.
function MapPanel({ start, end, title }) {
  return <div className="bk-map-panel">
    {start && end
      ? <><div className="bk-map-head"><MapIcon size={15} /> <b>{title || t('Your trip')}</b>
        <span>{t(start.name)} → {t(end.name)}</span></div>
        <div className="bk-map"><GoogleMapView start={start} end={end} /></div></>
      : <div className="bk-map-empty"><span><MapIcon size={28} /></span><b>{t('Your route will appear here')}</b>
        <small>{t('Choose a pickup checkpoint and a destination to see them on the map.')}</small></div>}
  </div>
}

function Layout({ side, children }) {
  return <div className={`bk-layout${side ? ' has-side' : ''}`}>
    <div className="bk-main">{children}</div>
    {side && <aside className="bk-side" aria-label={t('Map')}>{side}</aside>}
  </div>
}

const HOW = [[MapPin, 'Choose your checkpoint', 'Where you are, and where you are going.'], [BusFront, 'Pick a bus', 'Only buses passing both, in that order.'],
  [ShieldCheck, 'Show your Booking ID', 'To the conductor when you board.'], [Wallet, 'Pay cash on the bus', 'Nothing is charged online.']]

const HowItWorks = () => <section className="bk-how" aria-label={t('How it works')}>
  {HOW.map(([Icon, title, text], i) => <div key={title} className="bk-how-step"><span><Icon size={17} /><i>{i + 1}</i></span>
    <div><b>{t(title)}</b><small>{t(text)}</small></div></div>)}
</section>

export function BookBusPage({ token, user, signedIn, openAuth, notify }) {
  const [active, setActive] = useState({ status: 'loading', data: null })
  const [history, setHistory] = useState({ status: 'loading', items: [] })
  const wide = useWide()
  const loadActive = useCallback(async () => {
    try { const res = await bookingApi.active(token); setActive({ status: 'ready', data: res.data || null }) }
    catch (e) { setActive((now) => (now.status === 'ready' ? now : { status: 'error', data: null, error: errorText(e) })) }
  }, [token])
  const loadHistory = useCallback(async () => {
    try { const res = await bookingApi.mine(token); setHistory({ status: 'ready', items: res.data || [] }) }
    catch (e) { setHistory({ status: 'error', items: [], error: errorText(e) }) }
  }, [token])
  useEffect(() => { if (signedIn) { loadActive(); loadHistory() } }, [signedIn, loadActive, loadHistory])

  if (!signedIn) return <div className="page inner-page bk-page"><Hero /><RequireSignIn openAuth={openAuth} /></div>
  if (user?.role === 'driver') return <div className="page inner-page bk-page"><Hero />
    <p className="bk-note"><Info size={16} /> {t('Driver accounts cannot book a bus. Open the driver console to answer pickup requests for your bus.')}</p></div>

  const booked = (booking) => { setActive({ status: 'ready', data: booking }); loadHistory() }
  const finished = () => { loadActive(); loadHistory() }
  const historyList = <BookingHistory state={history} reload={loadHistory} />
  return <div className="page inner-page bk-page">
    <Hero />
    {active.status === 'loading' ? <div className="bk-card bk-loading"><Loader2 size={18} className="bk-spin" /> {t('Loading…')}</div>
      : active.data
        ? <Layout side={wide && <MapPanel start={active.data.pickup} end={active.data.destination} title={t('Your booking')} />}>
          <ActiveBooking key={active.data.bookingId} initial={active.data} token={token} notify={notify} onFinished={finished} inlineMap={!wide} />
          {historyList}
        </Layout>
        : <Planner token={token} notify={notify} onBooked={booked} wide={wide} history={historyList} />}
  </div>
}

// ---------------------------------------------------------------- choosing pickup, destination and a bus

function Planner({ token, notify, onBooked, wide, history }) {
  const [checkpoints, setCheckpoints] = useState([])
  const [pickup, setPickup] = useState(null)
  const [destination, setDestination] = useState(null)
  const [results, setResults] = useState({ status: 'idle', items: [] })
  const [confirming, setConfirming] = useState(null)
  const resultsRef = useRef(null)
  useEffect(() => { bookingApi.checkpoints().then((res) => setCheckpoints(res.data || [])).catch(() => setCheckpoints([])) }, [])
  // A new pickup or destination makes the bus list stale.
  useEffect(() => { setResults({ status: 'idle', items: [] }) }, [pickup, destination])

  const swap = () => { setPickup(destination); setDestination(pickup) }
  const same = pickup && destination && pickup.name.toLowerCase() === destination.name.toLowerCase()
  const find = async () => {
    if (!pickup || !destination || same) return
    setResults({ status: 'loading', items: [] })
    try {
      const res = await bookingApi.available(pickup, destination, token)
      setResults({ status: 'ready', items: res.data || [], message: res.message })
      window.setTimeout(() => resultsRef.current?.scrollIntoView?.({ behavior: 'smooth', block: 'start' }), 50)
    } catch (e) { setResults({ status: 'error', items: [], error: errorText(e) }) }
  }
  // The quickest live bus gets a "Fastest" badge.
  const fastest = results.items.filter((b) => b.live && b.etaMinutes != null).sort((x, y) => x.etaMinutes - y.etaMinutes)[0]?.vehicleId

  return <Layout side={wide && <MapPanel start={pickup} end={same ? null : destination} />}>
    <section className="bk-card bk-planner" aria-label={t('Plan your pickup')}>
      <div className="bk-planner-head"><h2>{t('Where are you going?')}</h2><small>{t('Buses stop only at checkpoints on their route.')}</small></div>
      <div className="bk-points">
        <span className="bk-rail" aria-hidden="true"><i className="is-start" /><b /><i className="is-end" /></span>
        <div className="bk-points-fields">
          <CheckpointField id="bk-pickup" label={t('Pickup checkpoint')} tone="start" value={pickup} onChange={setPickup} checkpoints={checkpoints}
            placeholder={t('Where are you? e.g. Rampura')} gps token={token} />
          <CheckpointField id="bk-destination" label={t('Destination')} tone="end" value={destination} onChange={setDestination} checkpoints={checkpoints}
            placeholder={t('Where to? e.g. Farmgate')} />
        </div>
        <button type="button" className="bk-swap" onClick={swap} aria-label={t('Swap pickup and destination')} disabled={!pickup && !destination}><ArrowDownUp size={16} /></button>
      </div>
      {same && <p className="bk-error" role="alert">{t('Your pickup and destination are the same stop.')}</p>}
      {!wide && pickup && destination && !same && <div className="bk-map bk-map-inline"><GoogleMapView start={pickup} end={destination} /></div>}
      <button type="button" className="bk-primary bk-find" onClick={find} disabled={!pickup || !destination || same || results.status === 'loading'}>
        {results.status === 'loading' ? <><Loader2 size={17} className="bk-spin" /> {t('Finding buses…')}</> : <><Search size={17} /> {t('Find buses')}</>}
      </button>
    </section>

    <div ref={resultsRef}>
      {results.status === 'idle' && <HowItWorks />}
      {results.status === 'error' && <p className="bk-error" role="alert">{results.error}</p>}
      {results.status === 'ready' && <section className="bk-results" aria-label={t('Available buses')}>
        <h2>{t('Available buses')} <span>{results.items.length}</span></h2>
        {!results.items.length ? <div className="bk-card bk-empty"><span className="bk-empty-icon"><BusFront size={26} /></span><b>{t('No bus can pick you up right now')}</b>
          <span>{t(results.message || 'Every bus on this route is full, has no crew on duty, or has already passed your pickup. Try again in a few minutes.')}</span></div>
          : results.items.map((bus) => <BusOption key={bus.vehicleId} bus={bus} fastest={bus.vehicleId === fastest} onBook={() => setConfirming(bus)} />)}
      </section>}
    </div>
    {history}

    {confirming && <ConfirmBooking bus={confirming} pickup={pickup} destination={destination} token={token} notify={notify}
      onClose={() => setConfirming(null)} onBooked={(booking) => { setConfirming(null); onBooked(booking) }} />}
  </Layout>
}

// A checkpoint picker: type to search the stops, or (pickup) use the phone's location to find the nearest one.
// A spot by the road is never a pickup by itself: when the passenger is not at a checkpoint, the nearest one is
// suggested and they walk there.
function CheckpointField({ id, label, tone, value, onChange, checkpoints, placeholder, gps = false, token }) {
  const [text, setText] = useState(value?.name || '')
  const [open, setOpen] = useState(false)
  const [locating, setLocating] = useState(false)
  const [suggestion, setSuggestion] = useState(null) // { nearest, others } when the passenger is not at a checkpoint
  const [error, setError] = useState('')
  const box = useRef(null)
  useEffect(() => { setText(value?.name ? t(value.name) : '') }, [value])
  useEffect(() => {
    if (!open) return undefined
    const away = (e) => { if (!box.current?.contains(e.target)) setOpen(false) }
    document.addEventListener('pointerdown', away)
    return () => document.removeEventListener('pointerdown', away)
  }, [open])
  const matches = useMemo(() => searchCheckpoints(checkpoints, text), [checkpoints, text])
  const choose = (c) => { onChange({ name: c.name, lat: c.lat, lng: c.lng }); setOpen(false); setSuggestion(null); setError('') }

  const locate = async () => {
    setLocating(true); setError(''); setSuggestion(null)
    try {
      const here = await currentPosition()
      const res = await bookingApi.nearestCheckpoint(here.lat, here.lng, token)
      if (res.data.withinTolerance) choose(res.data)
      else setSuggestion({ nearest: res.data, others: res.others || [] })
    } catch (e) { setError(errorText(e)) } finally { setLocating(false) }
  }

  return <div className={`bk-field is-${tone}`} ref={box}>
    <label htmlFor={id}>{label}</label>
    <div className="bk-input">
      <i className="bk-dot" aria-hidden="true" />
      <input id={id} value={text} placeholder={placeholder} autoComplete="off" role="combobox" aria-expanded={open && matches.length > 0} aria-controls={`${id}-list`}
        onFocus={() => setOpen(true)} onChange={(e) => { setText(e.target.value); setOpen(true); if (value) onChange(null) }}
        onKeyDown={(e) => { if (e.key === 'Enter' && matches.length) { e.preventDefault(); choose(matches[0]) } }} />
      {value && <button type="button" className="bk-clear" onClick={() => { onChange(null); setText('') }} aria-label={t('Clear')}><X size={14} /></button>}
    </div>
    {open && matches.length > 0 && <ul className="bk-options" id={`${id}-list`} role="listbox">
      {matches.map((c) => <li key={c.name} role="option" aria-selected={value?.name === c.name} onPointerDown={(e) => e.preventDefault()} onClick={() => choose(c)}>
        <MapPin size={14} /> {t(c.name)}</li>)}
    </ul>}
    {gps && <button type="button" className="bk-gps" onClick={locate} disabled={locating}>
      {locating ? <><Loader2 size={14} className="bk-spin" /> {t('Finding you…')}</> : <><Crosshair size={14} /> {t('Use my current location')}</>}</button>}
    {error && <p className="bk-error" role="alert">{error}</p>}
    {suggestion && <div className="bk-suggest" role="status">
      <Footprints size={16} />
      <div><b>{t('You are not at a bus checkpoint')}</b>
        <span>{t('The nearest is {name}, about {m} m away. Buses can only stop at checkpoints.', { name: t(suggestion.nearest.name), m: Math.round(suggestion.nearest.distanceMeters) })}</span>
        <div className="bk-suggest-actions">
          <button type="button" className="bk-chip is-on" onClick={() => choose(suggestion.nearest)}>{t('Pick up at {name}', { name: t(suggestion.nearest.name) })}</button>
          {suggestion.others.slice(0, 2).map((o) => <button type="button" key={o.name} className="bk-chip" onClick={() => choose(o)}>{t(o.name)} · {Math.round(o.distanceMeters)} m</button>)}
        </div></div>
    </div>}
  </div>
}

function BusOption({ bus, fastest, onBook }) {
  const [open, setOpen] = useState(false)
  return <article className={`bk-card bk-bus${fastest ? ' is-fastest' : ''}`} data-testid="bk-bus">
    <div className="bk-bus-row">
      <div className={`bk-eta${bus.live ? ' is-live' : ''}`} aria-label={bus.etaMinutes != null ? t('Arrives {eta}', { eta: etaText(bus.etaMinutes) }) : t('Not live')}>
        {bus.etaMinutes != null ? <><b>{Math.max(1, bus.etaMinutes)}</b><small>{t('min')}</small></> : <><Radio size={18} /><small>{t('Not live')}</small></>}
      </div>
      <div className="bk-bus-main">
        <div className="bk-bus-name"><b>{t(bus.busName)}</b>{fastest && <span className="bk-badge"><Zap size={12} /> {t('Fastest')}</span>}</div>
        <small className="bk-bus-sub">{bus.routeNumber ? `${bus.routeNumber} · ` : ''}{bus.busCode} · {bus.route}</small>
        <div className="bk-bus-facts">
          {!bus.live && <span className="bk-pill"><Radio size={13} /> {t('Not live')}</span>}
          {bus.kmToPickup != null && <span className="bk-pill"><Navigation size={13} /> {t('{d} to your pickup', { d: km(bus.kmToPickup) })}</span>}
          <span className={`bk-pill${bus.freeSeats <= 3 ? ' is-low' : ''}`}><Users size={13} /> {t('{n} seats free', { n: bus.freeSeats })}</span>
        </div>
      </div>
      <div className="bk-bus-side">
        <div className="bk-fare"><b>{money(bus.fare)}</b><small>{t('cash')} · {km(bus.distanceKm)}</small></div>
        <button type="button" className="bk-primary" onClick={onBook} disabled={!bus.bookable}><BusFront size={16} /> {t('Book this bus')}</button>
      </div>
    </div>
    {bus.note && <p className="bk-muted bk-bus-note"><Info size={13} /> {t(bus.note)}</p>}
    {open && <dl className="bk-facts">
      <div><dt>{t('Route')}</dt><dd>{bus.route}</dd></div>
      <div><dt>{t('Pickup')}</dt><dd>{t(bus.pickup.name)}</dd></div>
      <div><dt>{t('Destination')}</dt><dd>{t(bus.destination.name)}</dd></div>
      <div><dt>{t('Distance')}</dt><dd>{km(bus.distanceKm)}</dd></div>
      <div><dt>{t('Bus type')}</dt><dd>{t(bus.busType)}</dd></div>
      <div><dt>{t('Capacity')}</dt><dd>{t('{free} of {all} seats free', { free: bus.freeSeats, all: bus.capacity })}</dd></div>
    </dl>}
    <button type="button" className="bk-more" onClick={() => setOpen(!open)} aria-expanded={open}>{open ? t('Hide details') : t('View details')}</button>
  </article>
}

function Sheet({ title, onClose, busy, children }) {
  useEffect(() => {
    const key = (e) => { if (e.key === 'Escape' && !busy) onClose() }
    document.addEventListener('keydown', key)
    return () => document.removeEventListener('keydown', key)
  }, [onClose, busy])
  return <div className="bk-backdrop" onMouseDown={(e) => { if (e.target === e.currentTarget && !busy) onClose() }}>
    <div className="bk-sheet" role="dialog" aria-modal="true" aria-label={title}>
      <div className="bk-sheet-head"><h2>{title}</h2><button type="button" className="bk-icon" onClick={onClose} disabled={busy} aria-label={t('Close')}><X size={16} /></button></div>
      {children}
    </div>
  </div>
}

function ConfirmBooking({ bus, pickup, destination, token, notify, onClose, onBooked }) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const book = async () => {
    if (busy) return
    setBusy(true); setError('')
    try {
      const res = await bookingApi.create(bus.vehicleId, pickup, destination, token)
      notify?.(t(res.message || 'Booking sent.'))
      onBooked(res.data)
    } catch (e) { setError(errorText(e)) } finally { setBusy(false) }
  }
  return <Sheet title={t('Confirm your booking')} onClose={onClose} busy={busy}>
    <dl className="bk-facts">
      <div><dt>{t('Bus')}</dt><dd>{t(bus.busName)} · {bus.busCode}</dd></div>
      <div><dt>{t('Pickup')}</dt><dd>{t(bus.pickup.name)}</dd></div>
      <div><dt>{t('Destination')}</dt><dd>{t(bus.destination.name)}</dd></div>
      <div><dt>{t('Estimated fare')}</dt><dd><b>{money(bus.fare)}</b> · {km(bus.distanceKm)}</dd></div>
      {bus.etaMinutes != null && <div><dt>{t('Bus arrives')}</dt><dd>{etaText(bus.etaMinutes)}</dd></div>}
    </dl>
    <p className="bk-cash"><Wallet size={16} /> {t('Pay the fare in cash to the conductor after you board. Nothing is charged now.')}</p>
    {error && <p className="bk-error" role="alert">{error}</p>}
    <div className="bk-sheet-actions">
      <button type="button" className="bk-secondary" onClick={onClose} disabled={busy}>{t('Back')}</button>
      <button type="button" className="bk-primary" onClick={book} disabled={busy}>{busy ? <><Loader2 size={16} className="bk-spin" /> {t('Booking…')}</> : <><Check size={16} /> {t('Book this bus')}</>}</button>
    </div>
  </Sheet>
}

// ---------------------------------------------------------------- the active booking

function StatusSteps({ status }) {
  const order = STEPS.map(([s]) => s)
  const at = order.indexOf(status)
  if (at < 0) return null
  return <ol className="bk-steps" aria-label={t('Booking progress')}>
    {STEPS.map(([s, label], i) => <li key={s} className={i < at ? 'is-done' : i === at ? 'is-now' : ''}><i aria-hidden="true">{i < at ? <Check size={12} /> : i + 1}</i><span>{t(label)}</span></li>)}
  </ol>
}

export function ActiveBooking({ initial, token, notify, onFinished, inlineMap = true }) {
  const [booking, setBooking] = useState(initial)
  const [cancelling, setCancelling] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [copied, setCopied] = useState(false)
  const last = useRef(initial.status)
  const refresh = useCallback(async () => {
    try { const res = await bookingApi.get(initial.bookingId, token); setBooking(res.data) } catch { /* keep showing the last copy */ }
  }, [initial.bookingId, token])
  useEffect(() => {
    if (!isActive(booking.status)) return undefined
    const timer = window.setInterval(refresh, BOOKING_POLL_MS)
    return () => window.clearInterval(timer)
  }, [booking.status, refresh])
  // A change of status from the crew is announced, like a ride app.
  useEffect(() => {
    if (booking.status !== last.current) {
      last.current = booking.status
      notify?.(t(STATUS_LABELS[booking.status] || booking.status), ['REJECTED', 'CANCELLED', 'EXPIRED'].includes(booking.status) ? 'error' : undefined)
    }
  }, [booking.status, notify])

  const copy = async () => {
    try { await navigator.clipboard.writeText(booking.bookingId); setCopied(true); window.setTimeout(() => setCopied(false), 1500) } catch { /* clipboard blocked */ }
  }
  const cancel = async () => {
    setBusy(true); setError('')
    try { const res = await bookingApi.cancel(booking.bookingId, null, token); setBooking(res.data); setCancelling(false); notify?.(t('Booking cancelled.')) }
    catch (e) { setError(errorText(e)) } finally { setBusy(false) }
  }
  const track = booking.tracking
  const ended = !isActive(booking.status)
  return <section className={`bk-card bk-active tone-${STATUS_TONE[booking.status]}`} aria-live="polite" data-testid="bk-active">
    <div className="bk-active-head">
      <span className={`bk-status tone-${STATUS_TONE[booking.status]}`}>{t(STATUS_LABELS[booking.status] || booking.status)}</span>
      <span className={`bk-pay${booking.paymentStatus === 'PAID' ? ' is-paid' : ''}`}><Wallet size={13} /> {t(PAYMENT_LABELS[booking.paymentStatus])}</span>
    </div>
    <div className="bk-code">
      <small>{t('Booking ID')}</small>
      <b data-testid="bk-code">{booking.bookingId}</b>
      <button type="button" className="bk-icon" onClick={copy} aria-label={t('Copy Booking ID')}>{copied ? <Check size={15} /> : <Copy size={15} />}</button>
    </div>
    {!ended && <p className="bk-muted bk-center">{t('Show this Booking ID to the conductor when you board.')}</p>}
    <StatusSteps status={booking.status} />

    {booking.status === 'PENDING' && <p className="bk-wait"><Loader2 size={16} className="bk-spin" /> {t('Waiting for the bus crew to accept your request…')}</p>}
    {booking.status === 'ACCEPTED' && <div className="bk-track">
      <Navigation size={18} />
      {track?.passed ? <span>{t('The bus has reached your pickup. Look out for {bus}.', { bus: booking.busCode || t(booking.busName) })}</span>
        : track && track.freshness !== 'not-live'
          ? <span><b>{track.etaMinutes != null ? etaText(track.etaMinutes) : t('On the way')}</b>{track.kmToPickup != null && ` · ${t('{d} away', { d: km(track.kmToPickup) })}`}
            <small>{t('Live location')} · {formatTime(track.updatedAt)}</small></span>
          : <span>{t('The bus is coming to {stop}. Its live location is not shared right now.', { stop: t(booking.pickup.name) })}</span>}
    </div>}
    {booking.status === 'BOARDED' && <p className="bk-cash"><Wallet size={16} /> {booking.paymentStatus === 'PAID'
      ? t('Your cash payment of {fare} is confirmed.', { fare: money(booking.fare) })
      : t('Please pay {fare} in cash to the conductor.', { fare: money(booking.fare) })}</p>}
    {booking.reason && ['REJECTED', 'CANCELLED'].includes(booking.status) && <p className="bk-error">{t(booking.reason)}</p>}

    <dl className="bk-facts">
      <div><dt>{t('Bus')}</dt><dd>{t(booking.busName)}{booking.busCode ? ` · ${booking.busCode}` : ''}</dd></div>
      <div><dt>{t('Pickup')}</dt><dd>{t(booking.pickup.name)}</dd></div>
      <div><dt>{t('Destination')}</dt><dd>{t(booking.destination.name)}</dd></div>
      <div><dt>{t('Fare')}</dt><dd><b>{money(booking.fare)}</b> · {t('cash')}</dd></div>
      <div><dt>{t('Booked at')}</dt><dd>{formatDateTime(booking.createdAt)}</dd></div>
    </dl>
    {inlineMap && !ended && booking.status !== 'BOARDED' && <div className="bk-map bk-map-inline"><GoogleMapView start={booking.pickup} end={booking.destination} /></div>}
    {error && <p className="bk-error" role="alert">{error}</p>}
    <div className="bk-bus-actions">
      {booking.canCancel && (cancelling
        ? <><span className="bk-muted">{t('Cancel this booking?')}</span>
          <button type="button" className="bk-secondary" onClick={() => setCancelling(false)} disabled={busy}>{t('Keep it')}</button>
          <button type="button" className="bk-danger" onClick={cancel} disabled={busy}>{busy ? t('Cancelling…') : t('Yes, cancel')}</button></>
        : <button type="button" className="bk-danger-outline" onClick={() => setCancelling(true)}><X size={15} /> {t('Cancel booking')}</button>)}
      {!ended && <button type="button" className="bk-secondary" onClick={refresh}><RefreshCw size={15} /> {t('Refresh')}</button>}
      {ended && <button type="button" className="bk-primary" onClick={onFinished}><Search size={16} /> {t('Book another bus')}</button>}
    </div>
  </section>
}

// ---------------------------------------------------------------- history

function BookingHistory({ state, reload }) {
  const past = state.items.filter((b) => !isActive(b.status))
  return <section className="bk-history" aria-label={t('Booking history')}>
    <h2><History size={18} /> {t('Booking history')}</h2>
    {state.status === 'loading' ? <div className="bk-card bk-loading"><Loader2 size={18} className="bk-spin" /> {t('Loading…')}</div>
      : state.status === 'error' ? <p className="bk-error">{state.error} <button type="button" className="bk-link" onClick={reload}>{t('Try again')}</button></p>
        : !past.length ? <p className="bk-muted">{t('Your finished and cancelled bookings will appear here.')}</p>
          : <ul className="bk-history-list">{past.map((b) => <li key={b.bookingId} className="bk-card" data-testid="bk-history">
            <div><b>{t(b.pickup.name)} → {t(b.destination.name)}</b>
              <small><Clock3 size={12} /> {formatDateTime(b.createdAt)} · {t(b.busName)}{b.busCode ? ` · ${b.busCode}` : ''}</small>
              <small className="bk-mono">{b.bookingId}</small></div>
            <div className="bk-history-side"><b>{money(b.fare)}</b>
              <span className={`bk-status tone-${STATUS_TONE[b.status]}`}>{t(STATUS_LABELS[b.status] || b.status)}</span>
              {['BOARDED', 'COMPLETED'].includes(b.status) && <span className={`bk-pay${b.paymentStatus === 'PAID' ? ' is-paid' : ''}`}>{b.paymentStatus === 'PAID' ? <BadgeCheck size={12} /> : <Wallet size={12} />} {t(PAYMENT_LABELS[b.paymentStatus])}</span>}
            </div>
          </li>)}</ul>}
  </section>
}
