import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { AlertTriangle, ArrowLeft, Bell, BellOff, BusFront, Check, CheckCircle2, ChevronDown, Clock3, Footprints, Info, Loader2, MapPin, Navigation, Radio, RotateCcw, ShieldQuestion, Users, X, XCircle } from 'lucide-react'
import { BusNameSearch } from '../components/BusNameSearch'
import { RequireSignIn } from '../components/PageParts'
import { useBusRoutes } from '../../controllers/useBusRoutes'
import { formatNumber, t } from '../../models/i18n'
import { errorText } from '../../models/messages'
import { BASIS_LABEL, CONFIDENCE_LABEL, CROWD_CHOICES, DAY_TYPES, OUTCOME, REASONS, ago, boardableStops, boardingApi, chanceTone, directionsOf, hourLabel, walkLabel } from '../../models/boarding'

// F20 Missed Boarding Assistant. Pick the bus and the stop you are waiting at; while you wait the page shows how
// likely boarding usually is there (from other passengers' reports, only when there are enough of them) and when a
// bus sharing live GPS will arrive. Then say whether you got on. If you could not, it suggests the next likely buses
// and nearby stops. Nothing is invented: no probability without enough reports, no arrival time without live GPS.

// While waiting, the page checks for a live bus this often.
export const WAIT_POLL_MS = 20000

// Suggestions shown, best first (the server ranks them), so the list stays short on a phone.
const MAX_NEXT_BUSES = 4

// ---------------------------------------------------------------- small pieces

const Skeleton = ({ lines = 3 }) => <div className="mb-skeleton" aria-hidden="true">{Array.from({ length: lines }, (_, i) => <i key={i} />)}</div>

const ErrorNote = ({ children, onRetry }) => <p className="mb-error" role="alert"><AlertTriangle size={15} aria-hidden="true" /><span>{children}</span>
  {onRetry && <button type="button" onClick={onRetry}><RotateCcw size={13} /> {t('Try again')}</button>}</p>

// The chance of boarding, or why there is none yet.
export function ChanceCard({ state, compact = false }) {
  if (state.status === 'loading') return <section className="mb-chance is-loading" aria-busy="true" aria-label={t('Estimated boarding success')}><Skeleton lines={compact ? 2 : 3} /></section>
  if (state.status === 'error') return <section className="mb-chance"><ErrorNote>{state.error}</ErrorNote></section>
  const p = state.data
  if (!p) return null
  const predicted = p.mode === 'predicted' && p.probability != null
  return <section className={`mb-chance is-${chanceTone(predicted ? p.probability : null)}${compact ? ' is-compact' : ''}`} aria-label={t('Estimated boarding success')}>
    <small className="mb-chance-label">{t('Estimated boarding success')}</small>
    {predicted ? <>
      <div className="mb-chance-main">
        <b className="mb-chance-value">{formatNumber(p.probability, { maximumFractionDigits: 0 })}%</b>
        <span className={`mb-badge is-${p.confidence.toLowerCase()}`}>{t(CONFIDENCE_LABEL[p.confidence] || p.confidence)}</span>
      </div>
      <div className="mb-meter" role="img" aria-label={t('{p}% chance', { p: formatNumber(p.probability, { maximumFractionDigits: 0 }) })}><i style={{ width: `${Math.max(3, Math.min(100, p.probability))}%` }} /></div>
      <p className="mb-chance-meta">{t('Based on {n} reports', { n: formatNumber(p.sampleSize) })}{p.lastUpdated && <> · {t('Updated {when}', { when: ago(p.lastUpdated) })}</>}</p>
      {!compact && <p className="mb-chance-basis"><Info size={13} aria-hidden="true" /> {t(BASIS_LABEL[p.basis] || '')} ({t(DAY_TYPES[p.dayType] || p.dayType)}, {hourLabel(p.hour)}). {t('An estimate, not a guarantee.')}</p>}
    </> : <div className="mb-lowdata">
      <ShieldQuestion size={compact ? 18 : 22} aria-hidden="true" />
      <div>
        <b>{p.sampleSize > 0 ? t('Not enough reports for a reliable estimate') : t('Not enough boarding reports yet')}</b>
        {p.sampleSize > 0 && <p>{t('{b} of {n} recent reports boarded.', { b: formatNumber(p.observedBoarded), n: formatNumber(p.sampleSize) })}</p>}
        {!compact && <p>{t('Your report will help improve future predictions.')}</p>}
      </div>
    </div>}
  </section>
}

function EtaLine({ eta, polling }) {
  if (eta) {
    return <p className="mb-eta is-live"><Radio size={16} aria-hidden="true" /><span>
      <b>{eta.minutes <= 1 ? t('A bus is arriving now') : t('Next bus in about {n} min', { n: formatNumber(eta.minutes) })}</b>
      <small>{t('{km} away · live GPS from the driver · {when}', { km: walkLabel(eta.distanceKm), when: ago(eta.lastUpdatedAt) })}</small></span></p>
  }
  return <p className="mb-eta"><Clock3 size={16} aria-hidden="true" /><span>
    <b>{t('Arrival time not available')}</b>
    <small>{t('No bus on this route is sharing live GPS right now.')}{polling ? ` ${t('We keep checking while you wait.')}` : ''}</small></span></p>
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
  const [direction, setDirection] = useState(preset?.direction || 'FORWARD')
  const stops = boardableStops(route, direction)
  const [stopId, setStopId] = useState(preset?.stopId || '')
  const stop = stops.find((s) => s.id === stopId)
  const [alerts, setAlerts] = useState(true)
  const [chance, setChance] = useState({ status: 'idle' })
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  useEffect(() => { if (route && !directions.some((d) => d.value === direction)) setDirection('FORWARD') }, [route]) // eslint-disable-line react-hooks/exhaustive-deps
  // A stop not served in the chosen route and direction is cleared (only once the routes have loaded).
  useEffect(() => { if (route && stopId && !stops.some((s) => s.id === stopId)) setStopId('') }, [route, direction]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!route || !stop) { setChance({ status: 'idle' }); return undefined }
    let live = true
    setChance({ status: 'loading' })
    boardingApi.prediction(route._id, stop.id, token)
      .then((data) => live && setChance({ status: 'ready', data }))
      .catch((e) => live && setChance({ status: 'error', error: errorText(e) }))
    return () => { live = false }
  }, [route?._id, stop?.id, token]) // eslint-disable-line react-hooks/exhaustive-deps

  const pickBus = (name) => { setPicked(name); setRouteId(''); setStopId(''); setError('') }
  const start = async () => {
    if (!route || !stop) { setError(t('Choose your bus and the stop where you are waiting.')); return }
    setBusy(true); setError('')
    try {
      const res = await boardingApi.start({ busId: route._id, stopId: stop.id, direction, notifyOnApproach: alerts }, token)
      notify?.(t('You are waiting for {bus} at {stop}.', { bus: t(route.busName), stop: t(stop.name) }))
      onStarted(res.data)
    } catch (e) { setError(errorText(e)) } finally { setBusy(false) }
  }

  return <section className="mb-card" aria-labelledby="mb-choose-title">
    <h2 id="mb-choose-title" className="mb-card-title"><span className="mb-step">1</span> {t('Which bus are you waiting for?')}</h2>
    {routes.status === 'error' && <ErrorNote onRetry={reloadRoutes}>{t('Could not load Dhaka buses.')}</ErrorNote>}
    <div className="mb-fields">
      <BusNameSearch value={busName} onChange={(v) => { setBusName(v); if (v !== picked) pickBus('') }} onPick={pickBus} />
      {options.length > 1 && <label className="mb-field">
        <span>{t('Route')}</span>
        <select value={routeId} onChange={(e) => { setRouteId(e.target.value); setStopId('') }}>
          <option value="" hidden>{t('Choose the route')}</option>
          {options.map((r) => <option key={r._id} value={r._id}>{r.routeNumber ? `${r.routeNumber} · ` : ''}{t(r.stops?.[0]?.name || '')} → {t(r.stops?.[r.stops.length - 1]?.name || '')}</option>)}
        </select>
      </label>}
      {route && directions.length > 1 && <fieldset className="mb-field mb-direction">
        <legend>{t('Going towards')}</legend>
        <div role="radiogroup">
          {directions.map((d) => <label key={d.value} className={direction === d.value ? 'is-on' : ''}>
            <input type="radio" name="mb-direction" value={d.value} checked={direction === d.value} onChange={() => setDirection(d.value)} />
            <Navigation size={14} aria-hidden="true" /> {t(d.towards)}</label>)}
        </div>
      </fieldset>}
      {route && <label className="mb-field">
        <span>{t('Your stop')}</span>
        <select value={stopId} onChange={(e) => setStopId(e.target.value)}>
          <option value="" hidden>{t('Choose your stop')}</option>
          {stops.map((s) => <option key={s.id} value={s.id}>{t(s.name)}</option>)}
        </select>
      </label>}
    </div>

    {chance.status !== 'idle' && <ChanceCard state={chance} compact />}

    {route && stop && <label className="mb-switch">
      <input type="checkbox" checked={alerts} onChange={(e) => setAlerts(e.target.checked)} />
      <span className="mb-switch-ui" aria-hidden="true" />
      <span><b>{t('Alert me when my bus is close')}</b><small>{t('Only when a driver shares live GPS. You can turn it off any time.')}</small></span>
    </label>}

    {error && <ErrorNote>{error}</ErrorNote>}
    <button type="button" className="mb-primary" onClick={start} disabled={busy || !route || !stop}>
      {busy ? <Loader2 size={18} className="mb-spin" /> : <Clock3 size={18} />} {t('Start waiting')}</button>
  </section>
}

// ---------------------------------------------------------------- step 2: waiting

function HardTimes({ busId, token }) {
  const [open, setOpen] = useState(false)
  const [state, setState] = useState({ status: 'idle' })
  useEffect(() => {
    if (!open || state.status !== 'idle') return
    setState({ status: 'loading' })
    boardingApi.hardTimes(busId, token).then((data) => setState({ status: 'ready', data })).catch((e) => setState({ status: 'error', error: errorText(e) }))
  }, [open]) // eslint-disable-line react-hooks/exhaustive-deps
  const hard = state.data?.windows?.filter((w) => w.difficulty !== 'Low') || []
  return <details className="mb-more" onToggle={(e) => setOpen(e.currentTarget.open)}>
    <summary><Clock3 size={15} aria-hidden="true" /> {t('When is this bus hard to board?')} <ChevronDown size={15} className="mb-more-chev" aria-hidden="true" /></summary>
    {state.status === 'loading' && <Skeleton lines={2} />}
    {state.status === 'error' && <ErrorNote>{state.error}</ErrorNote>}
    {state.status === 'ready' && (hard.length ? <ul className="mb-hard">
      {hard.map((w) => <li key={`${w.dayType}-${w.startHour}`} className={`is-${w.difficulty.toLowerCase()}`}>
        <b>{t(DAY_TYPES[w.dayType] || w.dayType)} · {hourLabel(w.startHour)}–{hourLabel(w.endHour)}</b>
        <span>{t(w.difficulty === 'High' ? 'Hard to board' : 'Sometimes hard')} · {formatNumber(w.successRate, { maximumFractionDigits: 0 })}% · {t(CONFIDENCE_LABEL[w.confidence])}</span></li>)}
    </ul> : <p className="mb-muted">{state.data.windows?.length ? t('No hard-to-board times found for this bus.') : t(state.data.message)}</p>)}
  </details>
}

function Waiting({ token, session, eta, onReported, onCancelled, onSessionChange, refreshing }) {
  const [chance, setChance] = useState({ status: 'loading' })
  const [asking, setAsking] = useState(false)
  const [busy, setBusy] = useState('')
  const [error, setError] = useState('')
  const loadChance = useCallback(() => {
    setChance({ status: 'loading' })
    boardingApi.prediction(session.busId, session.stopId, token)
      .then((data) => setChance({ status: 'ready', data }))
      .catch((e) => setChance({ status: 'error', error: errorText(e) }))
  }, [session.busId, session.stopId, token])
  useEffect(() => { loadChance() }, [loadChance])

  const report = async (outcome, reason, crowdLevel) => {
    setBusy(outcome); setError('')
    try {
      const res = await boardingApi.report({ sessionId: session.id, outcome, reason, crowdLevel }, token)
      setAsking(false)
      onReported(outcome, res.message)
    } catch (e) { setError(errorText(e)) } finally { setBusy('') }
  }
  const cancel = async () => {
    setBusy('cancel'); setError('')
    try { await boardingApi.cancel(session.id, token); onCancelled() } catch (e) { setError(errorText(e)) } finally { setBusy('') }
  }
  const toggleAlerts = async () => {
    setBusy('notify'); setError('')
    try { const res = await boardingApi.setNotify(session.id, !session.notifyOnApproach, token); onSessionChange(res.data) } catch (e) { setError(errorText(e)) } finally { setBusy('') }
  }

  return <>
    <section className="mb-card mb-waiting" aria-labelledby="mb-wait-title">
      <div className="mb-wait-head">
        <span className="mb-wait-icon" aria-hidden="true"><BusFront size={22} /></span>
        <div>
          <small>{t('Waiting for')}</small>
          <h2 id="mb-wait-title">{t(session.busName)}{session.routeNumber && <em>{session.routeNumber}</em>}</h2>
          <p><MapPin size={13} aria-hidden="true" /> {t(session.stopName)} <span aria-hidden="true">→</span> {t('towards {place}', { place: t(session.towards) })}</p>
        </div>
      </div>
      <EtaLine eta={eta} polling={refreshing !== false} />
      <button type="button" className={`mb-alert-toggle${session.notifyOnApproach ? ' is-on' : ''}`} onClick={toggleAlerts} disabled={busy === 'notify'} aria-pressed={session.notifyOnApproach}>
        {session.notifyOnApproach ? <Bell size={15} /> : <BellOff size={15} />}
        {session.notifyOnApproach ? t('Bus alert on') : t('Bus alert off')}
      </button>
    </section>

    <ChanceCard state={chance} />

    <section className="mb-card mb-actions" aria-labelledby="mb-ask-title">
      <h2 id="mb-ask-title" className="mb-card-title"><span className="mb-step">2</span> {t('Did you get on the bus?')}</h2>
      <div className="mb-big-buttons">
        <button type="button" className="mb-big is-yes" onClick={() => report(OUTCOME.boarded)} disabled={Boolean(busy)}>
          {busy === OUTCOME.boarded ? <Loader2 size={26} className="mb-spin" /> : <CheckCircle2 size={26} />}<b>{t('Boarded')}</b><small>{t('I got on')}</small></button>
        <button type="button" className="mb-big is-no" onClick={() => setAsking(true)} disabled={Boolean(busy)}>
          <XCircle size={26} /><b>{t("Couldn't board")}</b><small>{t('I missed it')}</small></button>
      </div>
      {error && <ErrorNote>{error}</ErrorNote>}
      <button type="button" className="mb-link" onClick={cancel} disabled={Boolean(busy)}>{busy === 'cancel' ? t('Cancelling…') : t('Stop waiting without reporting')}</button>
    </section>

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
    <div className="mb-sheet" role="dialog" aria-modal="true" aria-labelledby="mb-reason-title">
      <div className="mb-sheet-head">
        <h2 id="mb-reason-title">{t('Why couldn’t you board?')}</h2>
        <button type="button" className="mb-icon" onClick={onClose} aria-label={t('Close')}><X size={18} /></button>
      </div>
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
    </div>
  </div>
}

// ---------------------------------------------------------------- step 4: what next

function Suggestions({ token, from, onWaitFor, onDone }) {
  const [state, setState] = useState({ status: 'loading' })
  const load = useCallback(() => {
    setState({ status: 'loading' })
    boardingApi.suggestions(from.busId, from.stopId, from.direction, token)
      .then((data) => setState({ status: 'ready', data }))
      .catch((e) => setState({ status: 'error', error: errorText(e) }))
  }, [from.busId, from.stopId, from.direction, token])
  useEffect(() => { load() }, [load])
  const d = state.data
  return <section className="mb-card mb-suggest" aria-labelledby="mb-suggest-title">
    <h2 id="mb-suggest-title" className="mb-card-title"><span className="mb-step">3</span> {t('Other ways to get on a bus')}</h2>
    {state.status === 'loading' && <Skeleton lines={5} />}
    {state.status === 'error' && <ErrorNote onRetry={load}>{state.error}</ErrorNote>}
    {state.status === 'ready' && <>
      <h3 className="mb-sub"><BusFront size={15} aria-hidden="true" /> {t('Next likely bus')}</h3>
      {d.nextBuses.length ? <ul className="mb-options">
        {d.nextBuses.slice(0, MAX_NEXT_BUSES).map((b) => <li key={`${b.busId}-${b.stopId}`}>
          <div className="mb-option-main">
            <b>{t(b.busName)}{b.routeNumber && <em>{b.routeNumber}</em>}{b.sameRoute && <span className="mb-tag">{t('Same bus')}</span>}</b>
            <small>{b.sameRoute ? t('Next one at {stop}', { stop: t(b.stopName) }) : t('Also stops at {stop}', { stop: t(b.stopName) })}
              {' · '}{b.eta ? t('about {n} min (live)', { n: formatNumber(b.eta.minutes) }) : t('arrival time not available')}</small>
            <OptionChance p={b.prediction} />
          </div>
          <button type="button" className="mb-secondary" onClick={() => onWaitFor({ busId: b.busId, stopId: b.stopId, busName: b.busName, direction: b.direction })}>{t('Wait for this')}</button>
        </li>)}
      </ul> : <p className="mb-muted">{t('No other bus from here goes the same way.')}</p>}

      <h3 className="mb-sub"><Footprints size={15} aria-hidden="true" /> {t('Nearby stops on the same route')}</h3>
      {d.alternativeStops.length ? <ul className="mb-options">
        {d.alternativeStops.map((s) => <li key={s.stopId}>
          <div className="mb-option-main">
            <b>{t(s.stopName)}<span className="mb-tag">{s.position === 'before' ? t('Bus reaches it first') : t('After your stop')}</span></b>
            <small><Footprints size={12} aria-hidden="true" /> {t('{dist} · about {n} min walk', { dist: walkLabel(s.walkingKm), n: formatNumber(s.walkingMinutes) })}
              {s.eta && <> · {t('bus in about {n} min (live)', { n: formatNumber(s.eta.minutes) })}</>}</small>
            <OptionChance p={s.prediction} />
          </div>
          <button type="button" className="mb-secondary" onClick={() => onWaitFor({ busId: from.busId, stopId: s.stopId, busName: from.busName, direction: from.direction })}>{t('Wait here')}</button>
        </li>)}
      </ul> : <p className="mb-muted">{t('No other stop of this route is within walking distance.')}</p>}
      <p className="mb-fine"><Info size={13} aria-hidden="true" /> {t(d.note)}</p>
    </>}
    <button type="button" className="mb-link" onClick={onDone}><ArrowLeft size={14} /> {t('Done')}</button>
  </section>
}

function OptionChance({ p }) {
  if (p.mode === 'predicted' && p.probability != null) {
    return <span className={`mb-option-chance is-${chanceTone(p.probability)}`}>
      {t('{p}% boarding success', { p: formatNumber(p.probability, { maximumFractionDigits: 0 }) })} · {t(CONFIDENCE_LABEL[p.confidence])} · {t('{n} reports', { n: formatNumber(p.sampleSize) })}</span>
  }
  return <span className="mb-option-chance is-none">{p.sampleSize > 0
    ? t('Not enough data · {b} of {n} boarded', { b: formatNumber(p.observedBoarded), n: formatNumber(p.sampleSize) })
    : t('No reports yet')}</span>
}

// ---------------------------------------------------------------- page

export function BoardingAssistantPage({ token, signedIn, openAuth, notify }) {
  const [current, setCurrent] = useState({ status: 'loading' })
  // After a report: { outcome, message, from: { busId, stopId, direction, busName } }
  const [done, setDone] = useState(null)
  const [preset, setPreset] = useState(null)
  const flow = useRef(null)

  const load = useCallback(async (quiet = false) => {
    if (!quiet) setCurrent((c) => c.status === 'ready' ? c : { status: 'loading' })
    try {
      const res = await boardingApi.current(token)
      setCurrent({ status: 'ready', session: res.data, eta: res.eta })
    } catch (e) { if (!quiet) setCurrent({ status: 'error', error: errorText(e) }) }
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
  </header>
  if (!signedIn) return <div className="page inner-page mb-page">{hero}<RequireSignIn openAuth={openAuth} /></div>

  let body
  if (done) {
    body = done.outcome === OUTCOME.boarded
      ? <section className="mb-card mb-done" role="status">
        <CheckCircle2 size={36} aria-hidden="true" />
        <h2>{t('Have a good trip!')}</h2>
        <p>{t(done.message || 'Thanks! Your report helps other commuters.')}</p>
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
    body = <Waiting token={token} session={session} eta={current.eta}
      onSessionChange={(s) => setCurrent((c) => ({ ...c, session: s }))}
      onCancelled={() => { setCurrent({ status: 'ready', session: null }); notify?.(t('Stopped waiting.')) }}
      onReported={(outcome, message) => {
        setDone({ outcome, message, from: { busId: session.busId, stopId: session.stopId, direction: session.direction, busName: session.busName } })
        setCurrent({ status: 'ready', session: null })
      }} />
  } else {
    body = <Chooser key={preset ? `${preset.busId}-${preset.stopId}` : 'new'} token={token} preset={preset} notify={notify}
      onStarted={(s) => { setPreset(null); setCurrent({ status: 'ready', session: s, eta: null }); load(true) }} />
  }
  return <div className="page inner-page mb-page">{hero}<div className="mb-flow" ref={flow}>{body}</div></div>
}
