import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { AlertTriangle, ArrowLeft, Bell, BellOff, BusFront, Check, CheckCircle2, ChevronDown, CircleHelp, Clock3, Crosshair, Footprints, Hand, History, Info, Lightbulb, Loader2, MapPin, MessageSquareText, Navigation, Radio, RotateCcw, ShieldQuestion, Sparkles, Users, X, XCircle } from 'lucide-react'
import { BusNameSearch } from '../components/BusNameSearch'
import { RequireSignIn } from '../components/PageParts'
import { useBusRoutes } from '../../controllers/useBusRoutes'
import { formatNumber, t } from '../../models/i18n'
import { BASIS_LABEL, CONFIDENCE_LABEL, boardingError, CROWD_CHOICES, DAY_TYPES, OUTCOME, REASONS, ago, boardableStops, boardingApi, chanceTone, directionsOf, hourLabel, walkLabel } from '../../models/boarding'

// F20 Missed Boarding Assistant. Pick the bus and the stop you are waiting at; while you wait the page shows how
// likely boarding usually is there (from other passengers' reports, only when there are enough of them) and when a
// bus sharing live GPS will arrive. Then say whether you got on. If you could not, it suggests the next likely buses
// and nearby stops. Nothing is invented: no probability without enough reports, no arrival time without live GPS.
//
// The page teaches itself: a short "How it works" guide (open until dismissed), a step bar showing where you are,
// a hint under every field, a plain-words meaning for every number, and a "what to do now" note while waiting.

// While waiting, the page checks for a live bus this often.
export const WAIT_POLL_MS = 20000

// Suggestions shown, best first (the server ranks them), so the list stays short on a phone.
const MAX_NEXT_BUSES = 4

// Remembered on this device only (a convenience; the page works the same without it).
const GUIDE_KEY = 'mb:guide-dismissed'
const RECENT_KEY = 'mb:recent-buses'
const readStore = (key, fallback) => { try { const v = localStorage.getItem(key); return v ? JSON.parse(v) : fallback } catch { return fallback } }
const writeStore = (key, value) => { try { localStorage.setItem(key, JSON.stringify(value)) } catch { /* not remembered */ } }

// "Use my location" picks the nearest stop of the route within this distance.
const NEAREST_STOP_KM = 1.5
const km = (a, b) => {
  const r = (d) => d * Math.PI / 180
  const h = Math.sin(r(b.lat - a.lat) / 2) ** 2 + Math.cos(r(a.lat)) * Math.cos(r(b.lat)) * Math.sin(r(b.lng - a.lng) / 2) ** 2
  return 6371 * 2 * Math.asin(Math.sqrt(h))
}

// ---------------------------------------------------------------- small pieces

const Skeleton = ({ lines = 3 }) => <div className="mb-skeleton" aria-hidden="true">{Array.from({ length: lines }, (_, i) => <i key={i} />)}</div>

const ErrorNote = ({ children, onRetry }) => <p className="mb-error" role="alert"><AlertTriangle size={15} aria-hidden="true" /><span>{children}</span>
  {onRetry && <button type="button" onClick={onRetry}><RotateCcw size={13} /> {t('Try again')}</button>}</p>

const Hint = ({ children, id }) => <small className="mb-hint" id={id}>{children}</small>

// ---------------------------------------------------------------- how it works

const GUIDE_STEPS = [
  { icon: BusFront, title: 'Choose your bus and stop', text: 'Type the bus name, pick the direction it is going and the stop where you are standing.' },
  { icon: Sparkles, title: 'See your chance of getting on', text: 'We show how often other passengers got on this bus at this stop around this time.' },
  { icon: Hand, title: 'Tell us what happened', text: 'When the bus comes, tap Boarded if you got on, or Couldn’t board if you did not.' },
  { icon: Lightbulb, title: 'Get another way', text: 'If you missed it, we suggest the next likely bus and a nearby stop where it is easier to get on.' },
]

function HowItWorks({ open, onClose }) {
  if (!open) return null
  return <section className="mb-guide" aria-labelledby="mb-guide-title">
    <div className="mb-guide-head">
      <h2 id="mb-guide-title"><CircleHelp size={18} aria-hidden="true" /> {t('How the boarding assistant works')}</h2>
      <button type="button" className="mb-icon" onClick={onClose} aria-label={t('Hide the guide')}><X size={16} /></button>
    </div>
    <ol className="mb-guide-steps">
      {GUIDE_STEPS.map((s, i) => <li key={s.title}>
        <span className="mb-guide-icon" aria-hidden="true"><s.icon size={18} /><i>{i + 1}</i></span>
        <span><b>{t(s.title)}</b><small>{t(s.text)}</small></span>
      </li>)}
    </ol>
    <p className="mb-guide-note"><Info size={14} aria-hidden="true" /> {t('Everything comes from real passenger reports. When there are too few, we say so instead of guessing.')}</p>
    <button type="button" className="mb-primary is-soft" onClick={onClose}><Check size={16} /> {t('Got it, let’s start')}</button>
  </section>
}

// Where the passenger is in the flow.
const STEPS = ['Choose', 'Wait', 'Tell us', 'Options']
function StepBar({ current }) {
  return <ol className="mb-stepbar" aria-label={t('Progress')}>
    {STEPS.map((s, i) => <li key={s} className={i < current ? 'is-done' : i === current ? 'is-current' : ''} aria-current={i === current ? 'step' : undefined}>
      <i aria-hidden="true">{i < current ? <Check size={12} strokeWidth={3} /> : i + 1}</i><span>{t(s)}</span>
    </li>)}
  </ol>
}

// ---------------------------------------------------------------- chance card

// The chance of boarding, or why there is none yet, with what the number means in plain words.
export function ChanceCard({ state, compact = false }) {
  if (state.status === 'loading') return <section className="mb-chance is-loading" aria-busy="true" aria-label={t('Estimated boarding success')}><Skeleton lines={compact ? 2 : 3} /></section>
  if (state.status === 'error') return <section className="mb-chance"><ErrorNote>{state.error}</ErrorNote></section>
  const p = state.data
  if (!p) return null
  const predicted = p.mode === 'predicted' && p.probability != null
  const rounded = predicted ? Math.round(p.probability) : null
  return <section className={`mb-chance is-${chanceTone(predicted ? p.probability : null)}${compact ? ' is-compact' : ''}`} aria-label={t('Estimated boarding success')}>
    <small className="mb-chance-label">{t('Estimated boarding success')}</small>
    {predicted ? <>
      <div className="mb-chance-main">
        <b className="mb-chance-value">{formatNumber(rounded)}%</b>
        <span className={`mb-badge is-${p.confidence.toLowerCase()}`}>{t(CONFIDENCE_LABEL[p.confidence] || p.confidence)}</span>
      </div>
      <div className="mb-meter" role="img" aria-label={t('{p}% chance', { p: formatNumber(rounded) })}><i style={{ width: `${Math.max(3, Math.min(100, p.probability))}%` }} /></div>
      <p className="mb-chance-plain">{t(rounded >= 75 ? 'Good chance: most passengers get on here at this time.' : rounded >= 50 ? 'Fair chance: some passengers miss this bus here at this time.' : 'Low chance: many passengers miss this bus here at this time.')}</p>
      <p className="mb-chance-meta">{t('Based on {n} reports', { n: formatNumber(p.sampleSize) })}{p.lastUpdated && <> · {t('Updated {when}', { when: ago(p.lastUpdated) })}</>}</p>
      {!compact && <p className="mb-chance-basis"><Info size={13} aria-hidden="true" /> {t(BASIS_LABEL[p.basis] || '')} ({t(DAY_TYPES[p.dayType] || p.dayType)}, {hourLabel(p.hour)}). {t('An estimate, not a guarantee.')}</p>}
      <details className="mb-explain">
        <summary><CircleHelp size={14} aria-hidden="true" /> {t('What does this mean?')}</summary>
        <p>{t('About {p} out of every 100 passengers who reported at this stop around this time got on the bus.', { p: formatNumber(rounded) })}</p>
        <p>{t('Confidence shows how much data there is: Low under 20 reports, Medium under 50, High from 50. Recent reports count more than old ones.')}</p>
      </details>
    </> : <div className="mb-lowdata">
      <ShieldQuestion size={compact ? 18 : 22} aria-hidden="true" />
      <div>
        <b>{p.sampleSize > 0 ? t('Not enough reports for a reliable estimate') : t('Not enough boarding reports yet')}</b>
        {p.sampleSize > 0 && <p>{t('{b} of {n} recent reports boarded.', { b: formatNumber(p.observedBoarded), n: formatNumber(p.sampleSize) })}</p>}
        <p>{t('You can still wait here. Your report will help improve future predictions.')}</p>
      </div>
    </div>}
  </section>
}

function EtaLine({ eta }) {
  if (eta) {
    return <p className="mb-eta is-live"><Radio size={16} aria-hidden="true" /><span>
      <b>{eta.minutes <= 1 ? t('A bus is arriving now') : t('Next bus in about {n} min', { n: formatNumber(eta.minutes) })}</b>
      <small>{t('{km} away · live GPS from the driver · {when}', { km: walkLabel(eta.distanceKm), when: ago(eta.lastUpdatedAt) })}</small></span></p>
  }
  return <p className="mb-eta"><Clock3 size={16} aria-hidden="true" /><span>
    <b>{t('Arrival time not available')}</b>
    <small>{t('No bus on this route is sharing live GPS right now.')} {t('We keep checking while you wait.')}</small></span></p>
}

// ---------------------------------------------------------------- step 1: choose

function useRoutesByName(routes, name) {
  return useMemo(() => routes.status === 'ready' ? routes.buses.filter((b) => b.busName === name) : [], [routes, name])
}

function Chooser({ token, onStarted, preset, notify }) {
  const [routes, reloadRoutes] = useBusRoutes()
  const [busName, setBusName] = useState(preset?.busName || '')
  const [picked, setPicked] = useState(preset?.busName || '')
  const options = useRoutesByName(routes, picked)
  const [routeId, setRouteId] = useState(preset?.busId || '')
  const route = options.find((r) => r._id === routeId) || (options.length === 1 ? options[0] : null)
  const directions = directionsOf(route)
  // Nothing is chosen for the passenger: with two directions they pick one (a one-way route has only one).
  const [direction, setDirection] = useState(preset?.direction || '')
  const stops = direction ? boardableStops(route, direction) : []
  const [stopId, setStopId] = useState(preset?.stopId || '')
  const stop = stops.find((s) => s.id === stopId)
  const [alerts, setAlerts] = useState(true)
  const [chance, setChance] = useState({ status: 'idle' })
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [locating, setLocating] = useState(false)
  const [locateNote, setLocateNote] = useState('')
  const [recent] = useState(() => readStore(RECENT_KEY, []).filter((n) => typeof n === 'string').slice(0, 3))

  useEffect(() => {
    if (!route) return
    if (directions.length === 1) setDirection(directions[0].value)
    else if (direction && !directions.some((d) => d.value === direction)) setDirection('')
  }, [route]) // eslint-disable-line react-hooks/exhaustive-deps
  // A stop not served in the chosen route and direction is cleared (only once the routes have loaded).
  useEffect(() => { if (route && stopId && !stops.some((s) => s.id === stopId)) setStopId('') }, [route, direction]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!route || !stop) { setChance({ status: 'idle' }); return undefined }
    let live = true
    setChance({ status: 'loading' })
    boardingApi.prediction(route._id, stop.id, token)
      .then((data) => live && setChance({ status: 'ready', data }))
      .catch((e) => live && setChance({ status: 'error', error: boardingError(e) }))
    return () => { live = false }
  }, [route?._id, stop?.id, token]) // eslint-disable-line react-hooks/exhaustive-deps

  const pickBus = (name) => { setPicked(name); setRouteId(''); setDirection(''); setStopId(''); setError(''); setLocateNote('') }
  const pickRecent = (name) => { setBusName(name); pickBus(name) }

  // Optional: the nearest stop of this route to where the passenger is. GPS is never required.
  const useLocation = () => {
    if (!navigator.geolocation) { setLocateNote(t('Your browser cannot share your location. Choose the stop from the list.')); return }
    setLocating(true); setLocateNote('')
    const found = (pos) => {
      setLocating(false)
      const here = { lat: pos.coords.latitude, lng: pos.coords.longitude }
      const nearest = stops.filter((s) => Number.isFinite(s.lat) && Number.isFinite(s.lng))
        .map((s) => ({ s, d: km(here, s) })).sort((a, b) => a.d - b.d)[0]
      if (!nearest || nearest.d > NEAREST_STOP_KM) { setLocateNote(t('You are not near a stop of this bus. Choose the stop from the list.')); return }
      setStopId(nearest.s.id)
      setLocateNote(nearest.d < 0.05
        ? t('Picked {stop}, right where you are. Change it if that is not your stop.', { stop: t(nearest.s.name) })
        : t('Picked {stop}, about {dist} from you. Change it if that is not your stop.', { stop: t(nearest.s.name), dist: walkLabel(nearest.d) }))
    }
    // Permission refused: say how to allow it. No fix in time: try once more with a rougher (faster) fix, then say so.
    const failed = (err, retried) => {
      if (err?.code === 1) { setLocating(false); setLocateNote(t('Location is blocked for this site. Allow it in your browser settings, or choose the stop from the list.')); return }
      if (!retried) {
        navigator.geolocation.getCurrentPosition(found, (e) => failed(e, true), { enableHighAccuracy: false, timeout: 15000, maximumAge: 300000 })
        return
      }
      setLocating(false)
      setLocateNote(t('We could not find your location right now. Try again, or choose the stop from the list.'))
    }
    navigator.geolocation.getCurrentPosition(found, (e) => failed(e, false), { enableHighAccuracy: true, timeout: 10000, maximumAge: 60000 })
  }

  const missing = !route ? t('First, find your bus by its name.') : !direction ? t('Now choose which way the bus is going.')
    : !stop ? t('Now choose the stop where you are waiting.') : ''
  const start = async () => {
    if (!route || !stop) { setError(missing); return }
    setBusy(true); setError('')
    try {
      const res = await boardingApi.start({ busId: route._id, stopId: stop.id, direction, notifyOnApproach: alerts }, token)
      writeStore(RECENT_KEY, [route.busName, ...readStore(RECENT_KEY, []).filter((n) => n !== route.busName)].slice(0, 3))
      notify?.(t('You are waiting for {bus} at {stop}.', { bus: t(route.busName), stop: t(stop.name) }))
      onStarted(res.data)
    } catch (e) { setError(boardingError(e)) } finally { setBusy(false) }
  }

  return <section className="mb-card" aria-labelledby="mb-choose-title">
    <h2 id="mb-choose-title" className="mb-card-title"><span className="mb-step">1</span> {t('Which bus are you waiting for?')}</h2>
    {routes.status === 'error' && <ErrorNote onRetry={reloadRoutes}>{t('Could not load Dhaka buses.')}</ErrorNote>}

    {!picked && recent.length > 0 && <div className="mb-recent">
      <small><History size={13} aria-hidden="true" /> {t('Your recent buses')}</small>
      <div>{recent.map((n) => <button key={n} type="button" onClick={() => pickRecent(n)}><BusFront size={13} aria-hidden="true" /> {t(n)}</button>)}</div>
    </div>}

    <div className="mb-fields">
      <div className="mb-field-wrap">
        <BusNameSearch value={busName} onChange={(v) => { setBusName(v); if (v !== picked) pickBus('') }} onPick={pickBus} />
        <Hint>{picked ? t('Bus chosen. Type again to change it.') : t('Start typing the name written on the bus, then pick it from the list.')}</Hint>
      </div>
      {options.length > 1 && <div className="mb-field">
        <label className="mb-field">
          <span>{t('Route')}</span>
          <select value={routeId} aria-describedby="mb-route-hint" onChange={(e) => { setRouteId(e.target.value); setStopId('') }}>
            <option value="" hidden>{t('Choose the route')}</option>
            {options.map((r) => <option key={r._id} value={r._id}>{r.routeNumber ? `${r.routeNumber} · ` : ''}{t(r.stops?.[0]?.name || '')} → {t(r.stops?.[r.stops.length - 1]?.name || '')}</option>)}
          </select>
        </label>
        <Hint id="mb-route-hint">{t('This bus has more than one route. Pick the one that passes your stop.')}</Hint>
      </div>}
      {route && directions.length > 1 && <fieldset className="mb-field mb-direction" aria-describedby="mb-direction-hint">
        <legend>{t('Which way is the bus going?')}</legend>
        <Hint id="mb-direction-hint">{t('Tap the side you want to go to. It matches the place written on the front of the bus.')}</Hint>
        <div role="radiogroup" aria-label={t('Which way is the bus going?')} className="mb-dir-options">
          {directions.map((d) => {
            const on = direction === d.value
            return <label key={d.value} className={`mb-dir${on ? ' is-on' : ''}`}>
              <input type="radio" name="mb-direction" value={d.value} checked={on} onChange={() => { setDirection(d.value); setLocateNote('') }} />
              <span className="mb-dir-radio" aria-hidden="true">{on && <Check size={13} strokeWidth={3.2} />}</span>
              <span className="mb-dir-text">
                <small><Navigation size={12} aria-hidden="true" /> {t('Towards')}</small>
                <b>{t(d.towards)}</b>
                <span className="mb-dir-path">{t('From {from}', { from: t(d.from) })}{d.via.length > 0 && <> · {t('via {stops}', { stops: d.via.map((s) => t(s)).join(', ') })}</>}</span>
              </span>
              {on && <span className="mb-dir-chosen">{t('Selected')}</span>}
            </label>
          })}
        </div>
      </fieldset>}
      {route && directions.length === 1 && <p className="mb-oneway"><Navigation size={14} aria-hidden="true" /> {t('This bus runs one way only: towards {place}.', { place: t(directions[0].towards) })}</p>}
      {route && direction && <div className="mb-field">
        <label className="mb-field">
          <span>{t('Your stop')}</span>
          <select value={stopId} aria-describedby="mb-stop-hint" onChange={(e) => { setStopId(e.target.value); setLocateNote('') }}>
            <option value="" hidden>{t('Choose your stop')}</option>
            {stops.map((s) => <option key={s.id} value={s.id}>{t(s.name)}</option>)}
          </select>
        </label>
        <Hint id="mb-stop-hint">{t('The stop where you are standing now.')}</Hint>
      </div>}
      {route && direction && <button type="button" className="mb-locate" onClick={useLocation} disabled={locating}>
        {locating ? <Loader2 size={15} className="mb-spin" /> : <Crosshair size={15} />} {t('Use my location to pick the nearest stop')}</button>}
      {locateNote && <p className="mb-locate-note" role="status"><MapPin size={13} aria-hidden="true" /> {locateNote}</p>}
    </div>

    {chance.status !== 'idle' && <ChanceCard state={chance} compact />}

    {route && stop && <label className="mb-switch">
      <input type="checkbox" checked={alerts} onChange={(e) => setAlerts(e.target.checked)} />
      <span className="mb-switch-ui" aria-hidden="true" />
      <span><b>{t('Alert me when my bus is close')}</b><small>{t('Only when a driver shares live GPS. You can turn it off any time.')}</small></span>
    </label>}

    {error && <ErrorNote>{error}</ErrorNote>}
    <button type="button" className="mb-primary" onClick={start} disabled={busy || !route || !stop} aria-describedby="mb-start-why">
      {busy ? <Loader2 size={18} className="mb-spin" /> : <Clock3 size={18} />} {t('Start waiting')}</button>
    <p className="mb-start-why" id="mb-start-why">{missing || t('Tap Start waiting when you are at the stop. Then tell us if you got on.')}</p>
  </section>
}

// ---------------------------------------------------------------- step 2: waiting

function HardTimes({ busId, token }) {
  const [open, setOpen] = useState(false)
  const [state, setState] = useState({ status: 'idle' })
  useEffect(() => {
    if (!open || state.status !== 'idle') return
    setState({ status: 'loading' })
    boardingApi.hardTimes(busId, token).then((data) => setState({ status: 'ready', data })).catch((e) => setState({ status: 'error', error: boardingError(e) }))
  }, [open]) // eslint-disable-line react-hooks/exhaustive-deps
  const hard = state.data?.windows?.filter((w) => w.difficulty !== 'Low') || []
  return <details className="mb-more" onToggle={(e) => setOpen(e.currentTarget.open)}>
    <summary><Clock3 size={15} aria-hidden="true" /> {t('When is this bus hard to board?')} <ChevronDown size={15} className="mb-more-chev" aria-hidden="true" /></summary>
    <p className="mb-muted">{t('Times when many passengers could not get on. Plan to leave earlier or later if you can.')}</p>
    {state.status === 'loading' && <Skeleton lines={2} />}
    {state.status === 'error' && <ErrorNote>{state.error}</ErrorNote>}
    {state.status === 'ready' && (hard.length ? <ul className="mb-hard">
      {hard.map((w) => <li key={`${w.dayType}-${w.startHour}`} className={`is-${w.difficulty.toLowerCase()}`}>
        <b>{t(DAY_TYPES[w.dayType] || w.dayType)} · {hourLabel(w.startHour)}–{hourLabel(w.endHour)}</b>
        <span>{t(w.difficulty === 'High' ? 'Hard to board' : 'Sometimes hard')} · {t('{p}% got on', { p: formatNumber(w.successRate, { maximumFractionDigits: 0 }) })} · {t(CONFIDENCE_LABEL[w.confidence])}</span></li>)}
    </ul> : <p className="mb-muted">{state.data.windows?.length ? t('No hard-to-board times found for this bus.') : t(state.data.message)}</p>)}
  </details>
}

function WhatNow({ alertsOn }) {
  return <section className="mb-whatnow" aria-labelledby="mb-whatnow-title">
    <h3 id="mb-whatnow-title"><Lightbulb size={16} aria-hidden="true" /> {t('What to do now')}</h3>
    <ol>
      <li>{t('Stay at the stop and keep this page open.')}{alertsOn && ` ${t('If a driver shares live GPS, we will alert you when the bus is close.')}`}</li>
      <li>{t('When the bus comes, try to get on.')}</li>
      <li>{t('Then tap Boarded or Couldn’t board below. It takes one tap and helps other passengers.')}</li>
    </ol>
  </section>
}

function Waiting({ token, session, eta, onReported, onCancelled, onSessionChange }) {
  const [chance, setChance] = useState({ status: 'loading' })
  const [asking, setAsking] = useState(false)
  const [busy, setBusy] = useState('')
  const [error, setError] = useState('')
  const loadChance = useCallback(() => {
    setChance({ status: 'loading' })
    boardingApi.prediction(session.busId, session.stopId, token)
      .then((data) => setChance({ status: 'ready', data }))
      .catch((e) => setChance({ status: 'error', error: boardingError(e) }))
  }, [session.busId, session.stopId, token])
  useEffect(() => { loadChance() }, [loadChance])

  const report = async (outcome, reason, crowdLevel) => {
    setBusy(outcome); setError('')
    try {
      const res = await boardingApi.report({ sessionId: session.id, outcome, reason, crowdLevel }, token)
      setAsking(false)
      onReported(outcome, res.message)
    } catch (e) { setError(boardingError(e)) } finally { setBusy('') }
  }
  const cancel = async () => {
    setBusy('cancel'); setError('')
    try { await boardingApi.cancel(session.id, token); onCancelled() } catch (e) { setError(boardingError(e)) } finally { setBusy('') }
  }
  const toggleAlerts = async () => {
    setBusy('notify'); setError('')
    try { const res = await boardingApi.setNotify(session.id, !session.notifyOnApproach, token); onSessionChange(res.data) } catch (e) { setError(boardingError(e)) } finally { setBusy('') }
  }

  return <>
    <section className="mb-card mb-waiting" aria-labelledby="mb-wait-title">
      <div className="mb-wait-head">
        <span className="mb-wait-icon" aria-hidden="true"><BusFront size={22} /></span>
        <div>
          <small>{t('Waiting for')}</small>
          <h2 id="mb-wait-title">{t(session.busName)}{session.routeNumber && <em>{session.routeNumber}</em>}</h2>
          <p><MapPin size={13} aria-hidden="true" />{t(session.stopName)} · {t('towards {place}', { place: t(session.towards) })}</p>
        </div>
      </div>
      <EtaLine eta={eta} />
      <button type="button" className={`mb-alert-toggle${session.notifyOnApproach ? ' is-on' : ''}`} onClick={toggleAlerts} disabled={busy === 'notify'} aria-pressed={session.notifyOnApproach}>
        {session.notifyOnApproach ? <Bell size={15} /> : <BellOff size={15} />}
        {session.notifyOnApproach ? t('Bus alert on (tap to turn off)') : t('Bus alert off (tap to turn on)')}
      </button>
    </section>

    <WhatNow alertsOn={session.notifyOnApproach} />

    <section className="mb-card mb-actions" aria-labelledby="mb-ask-title">
      <h2 id="mb-ask-title" className="mb-card-title"><span className="mb-step">2</span> {t('Did you get on the bus?')}</h2>
      <p className="mb-muted">{t('Answer when the bus has come and gone.')}</p>
      <div className="mb-big-buttons">
        <button type="button" className="mb-big is-yes" onClick={() => report(OUTCOME.boarded)} disabled={Boolean(busy)}>
          {busy === OUTCOME.boarded ? <Loader2 size={26} className="mb-spin" /> : <CheckCircle2 size={26} />}<b>{t('Boarded')}</b><small>{t('I got on')}</small></button>
        <button type="button" className="mb-big is-no" onClick={() => setAsking(true)} disabled={Boolean(busy)}>
          <XCircle size={26} /><b>{t("Couldn't board")}</b><small>{t('I missed it')}</small></button>
      </div>
      {error && <ErrorNote>{error}</ErrorNote>}
      <button type="button" className="mb-link" onClick={cancel} disabled={Boolean(busy)}>{busy === 'cancel' ? t('Cancelling…') : t('Stop waiting without reporting')}</button>
      <p className="mb-fine"><Info size={13} aria-hidden="true" /> {t('If you do not answer, this wait ends by itself after 90 minutes.')}</p>
    </section>

    <ChanceCard state={chance} />
    <HardTimes busId={session.busId} token={token} />
    {asking && <ReasonSheet busy={busy === OUTCOME.failed} error={error} onClose={() => { setAsking(false); setError('') }}
      onSubmit={(reason, crowd) => report(OUTCOME.failed, reason, crowd)} />}
  </>
}

// ---------------------------------------------------------------- step 3: why not

function ReasonSheet({ onSubmit, onClose, busy, error }) {
  const [reason, setReason] = useState('')
  const [crowd, setCrowd] = useState('')
  const first = useRef(null)
  useEffect(() => {
    first.current?.focus()
    const esc = (e) => { if (e.key === 'Escape') onClose() }
    document.addEventListener('keydown', esc)
    return () => document.removeEventListener('keydown', esc)
  }, [onClose])
  return <div className="mb-sheet-backdrop" onClick={(e) => { if (e.target === e.currentTarget) onClose() }}>
    <div className="mb-sheet" role="dialog" aria-modal="true" aria-labelledby="mb-reason-title" aria-describedby="mb-reason-help">
      <div className="mb-sheet-head">
        <h2 id="mb-reason-title">{t('Why couldn’t you board?')}</h2>
        <button type="button" className="mb-icon" onClick={onClose} aria-label={t('Close')}><X size={18} /></button>
      </div>
      <p className="mb-muted" id="mb-reason-help">{t('Pick one reason. It helps other passengers, and next we show you other ways to get on.')}</p>
      <div className="mb-reasons" role="radiogroup" aria-label={t('Reason')}>
        {REASONS.map((r, i) => <label key={r.value} className={reason === r.value ? 'is-on' : ''}>
          <input ref={i === 0 ? first : undefined} type="radio" name="mb-reason" value={r.value} checked={reason === r.value} onChange={() => setReason(r.value)} />
          <span><b>{t(r.label)}</b><small>{t(r.hint)}</small></span>
          {reason === r.value && <Check size={18} aria-hidden="true" />}
        </label>)}
      </div>
      <fieldset className="mb-crowd">
        <legend><Users size={14} aria-hidden="true" /> {t('How crowded was it?')} <em>{t('optional')}</em></legend>
        <div>{CROWD_CHOICES.map((c) => <button key={c.value} type="button" className={crowd === c.value ? 'is-on' : ''} aria-pressed={crowd === c.value}
          onClick={() => setCrowd(crowd === c.value ? '' : c.value)}>{t(c.label)}</button>)}</div>
      </fieldset>
      {error && <ErrorNote>{error}</ErrorNote>}
      <button type="button" className="mb-primary" disabled={!reason || busy} onClick={() => onSubmit(reason, crowd || undefined)}>
        {busy ? <Loader2 size={18} className="mb-spin" /> : null} {t('Send and show other options')}</button>
      {!reason && <p className="mb-start-why">{t('Choose a reason first.')}</p>}
    </div>
  </div>
}

// ---------------------------------------------------------------- step 4: what next

function OptionChance({ p }) {
  if (p.mode === 'predicted' && p.probability != null) {
    return <span className={`mb-option-chance is-${chanceTone(p.probability)}`}>
      {t('{p}% boarding success', { p: formatNumber(p.probability, { maximumFractionDigits: 0 }) })} · {t(CONFIDENCE_LABEL[p.confidence])} · {t('{n} reports', { n: formatNumber(p.sampleSize) })}</span>
  }
  return <span className="mb-option-chance is-none">{p.sampleSize > 0
    ? t('Not enough data · {b} of {n} boarded', { b: formatNumber(p.observedBoarded), n: formatNumber(p.sampleSize) })
    : t('No reports yet')}</span>
}

const chanceOf = (p) => p?.mode === 'predicted' && p.probability != null ? p.probability : -1

function Suggestions({ token, from, onWaitFor, onDone }) {
  const [state, setState] = useState({ status: 'loading' })
  const load = useCallback(() => {
    setState({ status: 'loading' })
    boardingApi.suggestions(from.busId, from.stopId, from.direction, token)
      .then((data) => setState({ status: 'ready', data }))
      .catch((e) => setState({ status: 'error', error: boardingError(e) }))
  }, [from.busId, from.stopId, from.direction, token])
  useEffect(() => { load() }, [load])
  const d = state.data
  const buses = d?.nextBuses.slice(0, MAX_NEXT_BUSES) || []
  const stops = d?.alternativeStops || []
  // The single best option: the highest known chance across both lists (none when no option has enough data).
  const best = useMemo(() => {
    const all = [...buses.map((b) => ({ key: `bus-${b.busId}-${b.stopId}`, p: chanceOf(b.prediction) })), ...stops.map((s) => ({ key: `stop-${s.stopId}`, p: chanceOf(s.prediction) }))]
    const top = all.sort((a, b) => b.p - a.p)[0]
    return top && top.p >= 0 ? top.key : ''
  }, [d]) // eslint-disable-line react-hooks/exhaustive-deps
  const BestTag = ({ k }) => k === best ? <span className="mb-best"><Sparkles size={12} aria-hidden="true" /> {t('Best option')}</span> : null

  return <section className="mb-card mb-suggest" aria-labelledby="mb-suggest-title">
    <h2 id="mb-suggest-title" className="mb-card-title"><span className="mb-step">3</span> {t('Other ways to get on a bus')}</h2>
    <p className="mb-muted">{t('Pick one: wait here for another bus, or walk to a nearby stop where it is easier to get on. Tap its button to start a new wait.')}</p>
    {state.status === 'loading' && <Skeleton lines={5} />}
    {state.status === 'error' && <ErrorNote onRetry={load}>{state.error}</ErrorNote>}
    {state.status === 'ready' && <>
      <h3 className="mb-sub"><BusFront size={15} aria-hidden="true" /> {t('Wait here for another bus')}</h3>
      {buses.length ? <ul className="mb-options">
        {buses.map((b) => <li key={`${b.busId}-${b.stopId}`} className={best === `bus-${b.busId}-${b.stopId}` ? 'is-best' : ''}>
          <div className="mb-option-main">
            <BestTag k={`bus-${b.busId}-${b.stopId}`} />
            <b>{t(b.busName)}{b.routeNumber && <em>{b.routeNumber}</em>}{b.sameRoute && <span className="mb-tag">{t('Same bus')}</span>}</b>
            <small>{b.sameRoute ? t('The next {bus} at {stop}', { bus: t(b.busName), stop: t(b.stopName) }) : t('Also stops at {stop} and goes your way', { stop: t(b.stopName) })}
              {' · '}{b.eta ? t('about {n} min (live)', { n: formatNumber(b.eta.minutes) }) : t('arrival time not available')}</small>
            <OptionChance p={b.prediction} />
          </div>
          <button type="button" className="mb-secondary" onClick={() => onWaitFor({ busId: b.busId, stopId: b.stopId, busName: b.busName, direction: b.direction })}>{t('Wait for this bus')}</button>
        </li>)}
      </ul> : <p className="mb-muted">{t('No other bus from here goes the same way.')}</p>}

      <h3 className="mb-sub"><Footprints size={15} aria-hidden="true" /> {t('Or walk to a nearby stop')}</h3>
      {stops.length ? <ul className="mb-options">
        {stops.map((s) => <li key={s.stopId} className={best === `stop-${s.stopId}` ? 'is-best' : ''}>
          <div className="mb-option-main">
            <BestTag k={`stop-${s.stopId}`} />
            <b>{t(s.stopName)}<span className="mb-tag">{s.position === 'before' ? t('Bus reaches it first') : t('After your stop')}</span></b>
            <small><Footprints size={12} aria-hidden="true" /> {t('{dist} · about {n} min walk', { dist: walkLabel(s.walkingKm), n: formatNumber(s.walkingMinutes) })}
              {s.eta && <> · {t('bus in about {n} min (live)', { n: formatNumber(s.eta.minutes) })}</>}</small>
            <small className="mb-why">{t(s.position === 'before' ? 'The bus stops there before your stop, so it is often less full.' : 'The bus stops there after your stop. Some passengers get off first.')}</small>
            <OptionChance p={s.prediction} />
          </div>
          <button type="button" className="mb-secondary" onClick={() => onWaitFor({ busId: from.busId, stopId: s.stopId, busName: from.busName, direction: from.direction })}>{t('Walk here and wait')}</button>
        </li>)}
      </ul> : <p className="mb-muted">{t('No other stop of this route is within walking distance.')}</p>}
      <p className="mb-fine"><Info size={13} aria-hidden="true" /> {t(d.note)}</p>
    </>}
    <button type="button" className="mb-link" onClick={onDone}><ArrowLeft size={14} /> {t('Done, back to the start')}</button>
  </section>
}

// ---------------------------------------------------------------- page

export function BoardingAssistantPage({ token, signedIn, openAuth, notify }) {
  const [current, setCurrent] = useState({ status: 'loading' })
  // After a report: { outcome, message, from: { busId, stopId, direction, busName } }
  const [done, setDone] = useState(null)
  const [preset, setPreset] = useState(null)
  const [guideOpen, setGuideOpen] = useState(() => !readStore(GUIDE_KEY, false))
  const flow = useRef(null)
  const closeGuide = () => { setGuideOpen(false); writeStore(GUIDE_KEY, true) }

  const load = useCallback(async (quiet = false) => {
    if (!quiet) setCurrent((c) => c.status === 'ready' ? c : { status: 'loading' })
    try {
      const res = await boardingApi.current(token)
      setCurrent({ status: 'ready', session: res.data, eta: res.eta })
    } catch (e) { if (!quiet) setCurrent({ status: 'error', error: boardingError(e) }) }
  }, [token])
  useEffect(() => { if (signedIn) load() }, [signedIn, load])
  const session = current.session
  // While waiting, keep the live arrival time fresh.
  useEffect(() => {
    if (!session) return undefined
    const timer = window.setInterval(() => load(true), WAIT_POLL_MS)
    return () => window.clearInterval(timer)
  }, [session?.id, load]) // eslint-disable-line react-hooks/exhaustive-deps
  // Each new step (waiting, suggestions, back to choosing) starts at its top, not wherever the last one was scrolled.
  const step = done ? `done-${done.outcome}` : session ? `wait-${session.id}` : 'choose'
  const firstStep = useRef(true)
  useEffect(() => {
    if (firstStep.current) { firstStep.current = false; return }
    const top = flow.current?.getBoundingClientRect?.().top
    // Instant, not smooth: the next step's content is still loading and changes height, which would cut a smooth scroll short.
    if (top !== undefined && top < 80) flow.current.scrollIntoView?.({ block: 'start' })
  }, [step])

  const hero = <header className="mb-hero">
    <span className="mb-eyebrow"><Clock3 size={13} aria-hidden="true" /> {t('MISSED BOARDING ASSISTANT')}</span>
    <h1>{t('Boarding assistant')}</h1>
    <p>{t('See how likely you are to get on, get told when your bus is close, and find another way if it passes you by.')}</p>
    {signedIn && !guideOpen && <button type="button" className="mb-hero-help" onClick={() => setGuideOpen(true)}><CircleHelp size={15} /> {t('How it works')}</button>}
  </header>
  if (!signedIn) return <div className="page inner-page mb-page">{hero}
    <section className="mb-guide is-static" aria-labelledby="mb-guide-title">
      <h2 id="mb-guide-title"><CircleHelp size={18} aria-hidden="true" /> {t('How the boarding assistant works')}</h2>
      <ol className="mb-guide-steps">{GUIDE_STEPS.map((s, i) => <li key={s.title}><span className="mb-guide-icon" aria-hidden="true"><s.icon size={18} /><i>{i + 1}</i></span><span><b>{t(s.title)}</b><small>{t(s.text)}</small></span></li>)}</ol>
    </section>
    <RequireSignIn openAuth={openAuth} /></div>

  let body
  let stepIndex = 0
  if (done) {
    stepIndex = done.outcome === OUTCOME.boarded ? 4 : 3
    body = done.outcome === OUTCOME.boarded
      ? <section className="mb-card mb-done" role="status">
        <CheckCircle2 size={36} aria-hidden="true" />
        <h2>{t('Have a good trip!')}</h2>
        <p>{t(done.message || 'Thanks! Your report helps other commuters.')}</p>
        <p className="mb-muted">{t('Next time you wait for a bus, open this page again. The more people report, the better the estimates get.')}</p>
        <button type="button" className="mb-primary" onClick={() => setDone(null)}>{t('Done')}</button>
      </section>
      : <>
        <p className="mb-thanks" role="status"><Check size={16} aria-hidden="true" /> {t(done.message || 'Thanks for reporting.')}</p>
        <Suggestions token={token} from={done.from} onDone={() => setDone(null)}
          onWaitFor={(next) => { setPreset(next); setDone(null) }} />
      </>
  } else if (current.status === 'loading') {
    body = <section className="mb-card" aria-busy="true"><Skeleton lines={4} /></section>
  } else if (current.status === 'error') {
    body = <section className="mb-card"><ErrorNote onRetry={() => load()}>{current.error}</ErrorNote></section>
  } else if (session) {
    stepIndex = 1
    body = <Waiting token={token} session={session} eta={current.eta}
      onSessionChange={(s) => setCurrent((c) => ({ ...c, session: s }))}
      onCancelled={() => { setCurrent({ status: 'ready', session: null }); notify?.(t('Stopped waiting.')) }}
      onReported={(outcome, message) => {
        setDone({ outcome, message, from: { busId: session.busId, stopId: session.stopId, direction: session.direction, busName: session.busName } })
        setCurrent({ status: 'ready', session: null })
      }} />
  } else {
    body = <>
      {preset && <p className="mb-thanks" role="status"><MessageSquareText size={16} aria-hidden="true" /> {t('We filled in your new choice. Check it, then tap Start waiting.')}</p>}
      <Chooser key={preset ? `${preset.busId}-${preset.stopId}` : 'new'} token={token} preset={preset} notify={notify}
        onStarted={(s) => { setPreset(null); setCurrent({ status: 'ready', session: s, eta: null }); load(true) }} />
    </>
  }
  return <div className="page inner-page mb-page">{hero}
    <HowItWorks open={guideOpen} onClose={closeGuide} />
    <div className="mb-flow" ref={flow}><StepBar current={stepIndex} />{body}</div>
  </div>
}
