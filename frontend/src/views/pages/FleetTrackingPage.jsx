import React, { Suspense, lazy, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import {
  AlertTriangle, BellRing, BusFront, CheckCircle2, CircleAlert, Clock3, Crosshair, Gauge, Link2, Loader2, Lock, MapPin, Navigation, RefreshCw, Route,
  Search, SignalHigh, SignalLow, UserRound, Wifi, WifiOff,
} from 'lucide-react'
import { formatNumber, t } from '../../models/i18n'
import { ago } from '../../models/liveLocation'
import {
  ALERT_TYPES, FLEET_CARDS, FLEET_FILTERS, FLEET_SELECT_KEY, POLL_MS, clockText, connectFleet, dateTimeText, fleetApi, fleetStats, matchesFilter, mergeAlert, mergeBus, metres,
  secondsSince, speedText, statusOf,
} from '../../models/fleet'
import { SignInPrompt } from '../components/common'

const FleetMap = lazy(() => import('../components/FleetMap'))

// Live fleet tracking for a verified bus owner: every bus of the organisation on a map with its live status, route
// progress and alerts. Positions come from the drivers' phones (shared during their trips) and arrive over a live
// connection; while it is down, the page reloads every 15 seconds instead.

export function FleetTrackingPage({ signedIn, user, token, openAuth, navigate, notify }) {
  if (!signedIn) return <div className="page inner-page dv-page fleet-page"><SignInPrompt openAuth={openAuth} message={t('Sign in with your bus owner account to track your buses.')} /></div>
  if (user?.role !== 'bus_owner') {
    return <div className="page inner-page dv-page fleet-page"><div className="dv-panel dv-empty"><span><BusFront size={24} /></span><b>{t('This page is for bus owners')}</b>
      <small>{t('Register as a bus owner to apply for a bus owner account.')}</small>
      <button type="button" className="button button-green" onClick={() => navigate('Register')}>{t('Choose account type')}</button></div></div>
  }
  return <div className="page inner-page dv-page fleet-page"><FleetDashboard token={token} navigate={navigate} notify={notify} /></div>
}

function useNow(ms = 5000) {
  const [now, setNow] = useState(Date.now())
  useEffect(() => { const id = setInterval(() => setNow(Date.now()), ms); return () => clearInterval(id) }, [ms])
  return now
}

function FleetDashboard({ token, navigate, notify }) {
  const [state, setState] = useState({ status: 'loading', buses: [], error: null, settings: null })
  const [connection, setConnection] = useState('connecting')
  const [filter, setFilter] = useState('all')
  const [search, setSearch] = useState('')
  const [selected, setSelected] = useState(() => { try { return sessionStorage.getItem(FLEET_SELECT_KEY) || null } catch { return null } })
  const [recenter, setRecenter] = useState(0)
  const [alerts, setAlerts] = useState({ items: [], open: 0, loaded: false })
  const offset = useRef(0)
  useNow(5000)

  const load = useCallback(async (quiet = false) => {
    if (!quiet) setState((s) => ({ ...s, status: s.buses.length ? 'ready' : 'loading', error: null }))
    try {
      const data = await fleetApi.buses(token)
      if (data.serverTime) offset.current = new Date(data.serverTime).getTime() - Date.now()
      setState({ status: 'ready', buses: data.data || [], error: null, settings: data.settings })
    } catch (error) {
      setState((s) => (quiet && s.buses.length ? s : { ...s, status: 'error', error }))
    }
  }, [token])

  const loadAlerts = useCallback(async () => {
    try {
      const data = await fleetApi.alerts({ state: 'all', pageSize: 50 }, token)
      setAlerts({ items: data.data || [], open: data.open || 0, loaded: true })
    } catch { setAlerts((a) => ({ ...a, loaded: true })) }
  }, [token])

  useEffect(() => { load(); loadAlerts() }, [load, loadAlerts])
  useEffect(() => { try { sessionStorage.removeItem(FLEET_SELECT_KEY) } catch { /* private mode */ } }, [])

  // Live updates. On (re)connect everything is reloaded, so nothing missed while away is lost.
  useEffect(() => {
    const close = connectFleet(token, {
      onBus: (bus) => setState((s) => ({ ...s, buses: mergeBus(s.buses, bus) })),
      onAlert: (alert) => {
        setAlerts((a) => {
          const isNew = !a.items.some((x) => x.id === alert.id)
          if (isNew && alert.ongoing && !alert.resolved) notify?.(t(alert.message))
          const items = mergeAlert(a.items, alert)
          return { ...a, items, open: items.filter((x) => !x.resolved).length }
        })
      },
      onState: (s) => {
        setConnection(s)
        if (s === 'live') { load(true); loadAlerts() }
      },
    })
    return close
  }, [token, load, loadAlerts, notify])

  // While the live connection is down, reload every POLL_MS.
  useEffect(() => {
    if (connection === 'live' || connection === 'connecting') return undefined
    const id = setInterval(() => { load(true); loadAlerts() }, POLL_MS)
    return () => clearInterval(id)
  }, [connection, load, loadAlerts])

  const buses = state.buses
  const stats = useMemo(() => fleetStats(buses), [buses])
  const shown = useMemo(() => {
    const term = search.trim().toLowerCase()
    return buses.filter((b) => matchesFilter(b, filter)
      && (!term || [b.registrationNumber, b.model, b.driver?.name, b.trip?.routeName, b.trip?.routeNumber].some((v) => v && v.toLowerCase().includes(term))))
  }, [buses, filter, search])
  const current = buses.find((b) => b.id === selected) || null
  const mapBuses = useMemo(() => buses.filter((b) => b.location && matchesFilter(b, filter)).map((b) => ({
    id: b.id, lat: b.location.lat, lng: b.location.lng, heading: b.location.heading, status: b.status,
    label: `${b.registrationNumber} · ${t(statusOf(b.status).label)}`,
  })), [buses, filter])

  const track = useBusTrack(current, token)

  const pick = useCallback((id) => { setSelected(id); setRecenter((n) => n + 1) }, [])

  const resolve = async (alert) => {
    try {
      const data = await fleetApi.resolve(alert.id, token)
      setAlerts((a) => { const items = mergeAlert(a.items, data.data); return { ...a, items, open: items.filter((x) => !x.resolved).length } })
      notify?.(t('Alert marked as resolved.'))
    } catch (e) { notify?.(t(e.message), 'error') }
  }

  if (state.status === 'loading') return <><FleetHeader connection={connection} onRefresh={() => load()} /><div className="fleet-loading"><Loader2 size={22} className="dv-spin" /> {t('Loading your fleet…')}</div></>
  if (state.status === 'error') {
    if (state.error?.status === 403) {
      return <div className="dv-panel dv-empty"><span><Lock size={24} /></span><b>{t('Your organisation is not verified yet')}</b>
        <small>{t('Live fleet tracking opens once an administrator approves your organisation.')}</small>
        <button type="button" className="button button-green" onClick={() => navigate('Bus owner status')}>{t('See verification status')}</button></div>
    }
    return <><FleetHeader connection={connection} onRefresh={() => load()} /><div className="dv-alert danger" role="alert"><CircleAlert size={18} />
      <span>{state.error?.status === 404
        ? t('Live fleet tracking is not available on the server yet. Please try again in a few minutes.')
        : t(state.error?.message || 'Could not load your fleet.')}</span>
      <button type="button" className="dv-chip" onClick={() => load()}><RefreshCw size={13} /> {t('Try again')}</button></div></>
  }

  const linked = buses.filter((b) => b.driver?.linkStatus === 'ACCEPTED').length
  return <>
    <FleetHeader connection={connection} onRefresh={() => { load(); loadAlerts() }} />
    <div className="fleet-stats" role="list">
      {FLEET_CARDS.map((card) => {
        const active = card.status ? filter === card.status : filter === 'all'
        return <button type="button" role="listitem" key={card.key} className={`fleet-stat is-${card.status ? statusOf(card.status).tone : 'total'}${active ? ' is-active' : ''}`}
          onClick={() => setFilter(card.status && filter !== card.status ? card.status : 'all')} aria-pressed={active}>
          <b>{formatNumber(stats[card.key])}</b><span>{t(card.label)}</span>
        </button>
      })}
    </div>

    {buses.length === 0 ? <EmptyFleet navigate={navigate} />
      : <>
        {linked === 0 && <HowToLink navigate={navigate} />}
        <div className="fleet-main">
          <section className="dv-panel fleet-list-panel" aria-label={t('Your buses')}>
            <label className="fleet-search"><Search size={15} aria-hidden="true" />
              <input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t('Bus number, driver or route')} aria-label={t('Search buses')} /></label>
            <div className="fleet-filters" role="group" aria-label={t('Filter by status')}>
              {FLEET_FILTERS.map((f) => <button type="button" key={f.key} className={filter === f.key ? 'is-active' : ''} aria-pressed={filter === f.key} onClick={() => setFilter(f.key)}>{t(f.label)}</button>)}
            </div>
            <ul className="fleet-list">
              {shown.length === 0 && <li className="fleet-list-empty">{t('No bus matches.')}</li>}
              {shown.map((bus) => <li key={bus.id}><BusRow bus={bus} selected={bus.id === selected} onPick={() => pick(bus.id)} offset={offset.current} /></li>)}
            </ul>
          </section>
          <section className="dv-panel fleet-map-panel">
            <Suspense fallback={<div className="fleet-map fleet-map-loading"><Loader2 size={22} className="dv-spin" /></div>}>
              <FleetMap buses={mapBuses} selected={selected} onPick={pick} recenter={recenter} stops={track.stops} trail={track.trail} />
            </Suspense>
            <MapLegend />
          </section>
        </div>
        {current && <BusDetails key={current.id} bus={current} offset={offset.current} settings={state.settings} trackError={track.status === 'error'}
          onClose={() => setSelected(null)} onCenter={() => setRecenter((n) => n + 1)} navigate={navigate} />}
      </>}

    <AlertsPanel alerts={alerts} onResolve={resolve} onShow={(a) => pick(a.busId)} />
  </>
}

function FleetHeader({ connection, onRefresh }) {
  const live = connection === 'live'
  const label = live ? 'Live updates on' : connection === 'connecting' ? 'Connecting…' : connection === 'reconnecting' ? 'Reconnecting…' : 'Updating every 15 s'
  return <header className="fleet-header">
    <div>
      <span className="fleet-kicker"><Navigation size={14} aria-hidden="true" /> {t('Bus owner')}</span>
      <h1>{t('Live fleet tracking')}</h1>
      <p>{t('Where your buses are, whether they keep to their routes and schedules, and anything that needs your attention.')}</p>
    </div>
    <div className="fleet-header-actions">
      <span className={`fleet-connection is-${live ? 'live' : connection === 'connecting' ? 'connecting' : 'polling'}`} role="status">
        {live ? <Wifi size={14} aria-hidden="true" /> : <WifiOff size={14} aria-hidden="true" />} {t(label)}</span>
      <button type="button" className="dv-chip" onClick={onRefresh}><RefreshCw size={13} /> {t('Refresh')}</button>
    </div>
  </header>
}

function StatusBadge({ status }) {
  const s = statusOf(status)
  return <span className={`fleet-badge is-${s.tone}`}><i aria-hidden="true" /> {t(s.label)}</span>
}

function BusRow({ bus, selected, onPick, offset }) {
  const age = secondsSince(bus.location?.lastUpdatedAt, offset)
  return <button type="button" className={`fleet-row${selected ? ' is-selected' : ''}`} onClick={onPick} aria-pressed={selected}>
    <span className={`fleet-row-icon is-${statusOf(bus.status).tone}`}><BusFront size={17} aria-hidden="true" /></span>
    <span className="fleet-row-body">
      <b>{bus.registrationNumber}</b>
      <small>{bus.driver?.linkStatus === 'ACCEPTED' ? bus.driver.name : bus.driver ? t('Waiting for {name} to accept', { name: bus.driver.name }) : t('No driver linked')}
        {bus.trip && <> · {t(bus.trip.routeName)}{bus.trip.routeNumber ? ` (${bus.trip.routeNumber})` : ''}</>}</small>
      {bus.location && <small className="fleet-row-age"><Clock3 size={11} aria-hidden="true" /> {ago(age)}</small>}
    </span>
    <span className="fleet-row-side"><StatusBadge status={bus.status} />{bus.deviation?.active && <span className="fleet-flag" title={t('Off route')}><AlertTriangle size={13} aria-label={t('Off route')} /></span>}</span>
  </button>
}

function MapLegend() {
  return <div className="fleet-legend" aria-label={t('Map legend')}>
    {['RUNNING', 'STOPPED', 'DELAYED', 'GPS_OFFLINE'].map((s) => <span key={s}><i className={`is-${statusOf(s).tone}`} aria-hidden="true" /> {t(statusOf(s).label)}</span>)}
    <span><i className="is-trail" aria-hidden="true" /> {t('Path on this trip')}</span>
  </div>
}

function EmptyFleet({ navigate }) {
  return <div className="dv-panel dv-empty"><span><BusFront size={24} /></span><b>{t('No buses yet')}</b>
    <small>{t('Add your buses first. Then link a driver to each bus to follow it live.')}</small>
    <button type="button" className="button button-green" onClick={() => navigate('Owner bus new')}>{t('Add a bus')}</button></div>
}

function HowToLink({ navigate }) {
  return <section className="dv-panel fleet-howto">
    <h3><Link2 size={17} /> {t('How to start tracking')}</h3>
    <ol>
      <li>{t('Open a bus in My buses and link its driver with their e-mail or mobile number.')}</li>
      <li>{t('The driver accepts the request on their driver dashboard.')}</li>
      <li>{t('When the driver starts a trip and turns on location sharing, the bus appears here live.')}</li>
    </ol>
    <button type="button" className="button button-green" onClick={() => navigate('Owner buses')}><BusFront size={15} /> {t('Go to my buses')}</button>
  </section>
}

// The selected bus's route (stops in travel order) and its path on this trip, drawn on the main map. Loaded when the
// bus or its trip changes; pushed positions extend the path without reloading it.
function useBusTrack(bus, token) {
  const [track, setTrack] = useState({ status: 'idle', stops: [], trail: [] })
  const busId = bus?.id
  const tripId = bus?.trip?.id
  useEffect(() => {
    if (!busId) { setTrack({ status: 'idle', stops: [], trail: [] }); return undefined }
    let alive = true
    setTrack({ status: 'loading', stops: [], trail: [] })
    fleetApi.bus(busId, token)
      .then((data) => { if (alive) setTrack({ status: 'ready', stops: data.data.stops || [], trail: data.data.trail || [] }) })
      .catch(() => { if (alive) setTrack({ status: 'error', stops: [], trail: [] }) })
    return () => { alive = false }
  }, [busId, tripId, token])
  const loc = bus?.location
  useEffect(() => {
    if (!loc || bus?.trip?.status !== 'IN_PROGRESS') return
    setTrack((d) => {
      const last = d.trail[d.trail.length - 1]
      if (last && last.lat === loc.lat && last.lng === loc.lng) return d
      return { ...d, trail: [...d.trail, { lat: loc.lat, lng: loc.lng, at: loc.lastUpdatedAt }] }
    })
  }, [loc?.lat, loc?.lng]) // eslint-disable-line react-hooks/exhaustive-deps
  return track
}

// The selected bus: everything known about it. Its route and path are drawn on the main map.
function BusDetails({ bus, offset, settings, trackError, onClose, onCenter, navigate }) {
  const loc = bus.location
  const age = secondsSince(loc?.lastUpdatedAt, offset)
  const p = bus.progress
  const trip = bus.trip
  return <section className="dv-panel fleet-details" aria-label={t('Bus details')}>
    <header className="fleet-details-head">
      <div><StatusBadge status={bus.status} /><h2>{bus.registrationNumber}</h2><p>{bus.model} · {t(bus.busType)}</p></div>
      <div className="fleet-details-actions">
        {loc && <button type="button" className="dv-chip" onClick={onCenter}><Crosshair size={13} /> {t('Show on map')}</button>}
        <button type="button" className="dv-chip" onClick={() => navigate('Owner bus', { route: bus.id })}><BusFront size={13} /> {t('Bus page')}</button>
        <button type="button" className="dv-chip" onClick={onClose}>{t('Close')}</button>
      </div>
    </header>
    <p className="fleet-status-text">{t(statusOf(bus.status).text)}{bus.isDelayed && bus.delayMinutes != null ? ` · ${t('about {n} min behind schedule', { n: bus.delayMinutes })}` : ''}</p>

    <div className="fleet-details-grid">
      <dl className="fleet-facts">
        <div><dt><UserRound size={14} aria-hidden="true" /> {t('Driver')}</dt>
          <dd>{bus.driver ? (bus.driver.linkStatus === 'ACCEPTED' ? bus.driver.name : t('{name} (has not accepted yet)', { name: bus.driver.name })) : t('No driver linked')}</dd></div>
        <div><dt><MapPin size={14} aria-hidden="true" /> {t('Current location')}</dt>
          <dd>{loc ? <>{p?.currentStop ? t('At {stop}', { stop: t(p.currentStop) }) : p?.lastPassedStop && p?.nextStop ? t('Between {a} and {b}', { a: t(p.lastPassedStop), b: t(p.nextStop) }) : t('On the map')}
            <small>{loc.lat.toFixed(5)}, {loc.lng.toFixed(5)}</small></> : t('Location unavailable')}</dd></div>
        <div><dt><Clock3 size={14} aria-hidden="true" /> {t('Last updated')}</dt>
          <dd>{loc?.lastUpdatedAt ? <>{ago(age)}<small>{dateTimeText(loc.lastUpdatedAt)}</small></> : '—'}</dd></div>
        <div><dt><Gauge size={14} aria-hidden="true" /> {t('Current speed')}</dt><dd>{bus.gpsOffline ? '—' : speedText(loc?.speed)}</dd></div>
        <div><dt><Route size={14} aria-hidden="true" /> {t('Assigned route')}</dt>
          <dd>{trip ? <>{t(trip.routeName)}{trip.routeNumber ? ` (${trip.routeNumber})` : ''}<small>{t(trip.from)} → {t(trip.to)}</small></> : t('No trip today')}</dd></div>
        <div><dt><BusFront size={14} aria-hidden="true" /> {t('Trip status')}</dt>
          <dd>{trip ? <>{trip.code} · {t(trip.status === 'IN_PROGRESS' ? 'In progress' : 'Scheduled')}
            <small>{t('Scheduled {a} – {b}', { a: clockText(trip.scheduledDeparture), b: clockText(trip.scheduledArrival) })}{trip.actualDeparture ? ` · ${t('left {time}', { time: clockText(trip.actualDeparture) })}` : ''}</small></> : '—'}</dd></div>
        <div><dt>{bus.deviation?.active ? <AlertTriangle size={14} aria-hidden="true" /> : <CheckCircle2 size={14} aria-hidden="true" />} {t('Route deviation')}</dt>
          <dd className={bus.deviation?.active ? 'is-warning' : ''}>{bus.deviation?.active
            ? <>{t('Off route by {d}', { d: metres(bus.deviation.currentMeters ?? bus.deviation.distanceMeters) })}<small>{t('since {time}', { time: clockText(bus.deviation.since) })}</small></>
            : p ? <>{t('On route')}<small>{t('{d} from the route line', { d: metres(p.offRouteMeters) })}</small></> : '—'}</dd></div>
        <div><dt><Clock3 size={14} aria-hidden="true" /> {t('Estimated arrival')}</dt>
          <dd>{bus.estimatedArrival ? <>{clockText(bus.estimatedArrival)}<small>{t('Estimate from this trip’s average speed')}</small></> : <small className="fleet-muted">{t('Not enough driving yet for an estimate')}</small>}</dd></div>
      </dl>

      <div className="fleet-details-side">
        {p && <div className="fleet-progress">
          <div className="fleet-progress-top"><b>{t('{n}% of the route', { n: Math.round(p.percent) })}</b><small>{t('{km} km to go', { km: p.remainingKm.toFixed(1) })}</small></div>
          <div className="fleet-progress-bar" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(p.percent)}><i style={{ width: `${Math.min(100, Math.max(0, p.percent))}%` }} /></div>
          <small>{p.nextStop ? t('Next stop: {stop}', { stop: t(p.nextStop) }) : t('At the last stop')} · {t('{n} stops left', { n: p.remainingStops })}</small>
          <small className="fleet-muted">{t('Estimated along straight lines between the route’s stops.')}</small>
        </div>}
        {trackError && <p className="dv-alert danger" role="alert"><CircleAlert size={16} /> {t('Could not load the route.')}</p>}
        {!p && trip && <p className="fleet-muted">{bus.status === 'GPS_OFFLINE' ? t('Route progress appears once the driver’s location comes back.') : trip.status === 'SCHEDULED' ? t('Route progress appears once the trip starts.') : t('Route progress appears with the first location.')}</p>}
        {!trip && <p className="fleet-muted">{bus.driver?.linkStatus === 'ACCEPTED' ? t('The driver has no trip in progress or coming up today.') : t('Link a driver to this bus on its bus page to follow it live.')}</p>}
      </div>
    </div>
    {settings && <p className="fleet-muted fleet-rules">{t('Stopped after {m} min without moving · GPS offline after {s} s without a location · Off route beyond {d}.', {
      m: settings.stoppedMinutes, s: settings.offlineSeconds, d: metres(settings.deviationMeters) })}</p>}
  </section>
}

function AlertsPanel({ alerts, onResolve, onShow }) {
  const [tab, setTab] = useState('open')
  const items = alerts.items.filter((a) => (tab === 'open' ? !a.resolved : true))
  return <section className="dv-panel fleet-alerts" aria-label={t('Alerts')}>
    <header className="fleet-alerts-head">
      <h3><BellRing size={17} /> {t('Alerts')} {alerts.open > 0 && <span className="fleet-count">{formatNumber(alerts.open)}</span>}</h3>
      <div className="fleet-filters" role="tablist">
        <button type="button" role="tab" aria-selected={tab === 'open'} className={tab === 'open' ? 'is-active' : ''} onClick={() => setTab('open')}>{t('Needs attention')}</button>
        <button type="button" role="tab" aria-selected={tab === 'all'} className={tab === 'all' ? 'is-active' : ''} onClick={() => setTab('all')}>{t('History')}</button>
      </div>
    </header>
    {!alerts.loaded ? <div className="fleet-loading"><Loader2 size={18} className="dv-spin" /></div>
      : items.length === 0 ? <p className="fleet-list-empty">{tab === 'open' ? t('Nothing needs your attention.') : t('No alerts yet.')}</p>
        : <ul className="fleet-alert-list">{items.map((a) => <li key={a.id} className={`fleet-alert is-${ALERT_TYPES[a.type]?.tone || 'idle'}${a.resolved ? ' is-resolved' : ''}`}>
          <span className="fleet-alert-icon">{a.type === 'GPS_OFFLINE' ? <SignalLow size={16} /> : a.type === 'DELAYED' ? <Clock3 size={16} /> : <AlertTriangle size={16} />}</span>
          <div className="fleet-alert-body">
            <b>{t(ALERT_TYPES[a.type]?.label || a.type)} · {a.registrationNumber}</b>
            <p>{t(a.message)}</p>
            <small>{dateTimeText(a.startedAt)}{a.driverName ? ` · ${t('Driver: {name}', { name: a.driverName })}` : ''}
              {a.lat != null && a.lng != null ? ` · ${a.lat.toFixed(4)}, ${a.lng.toFixed(4)}` : ''}
              {' · '}{a.ongoing ? <em className="fleet-ongoing">{t('Still going on')}</em> : t('Ended {time}', { time: clockText(a.endedAt) })}
              {a.resolved ? ` · ${t('Resolved {time}', { time: clockText(a.resolvedAt) })}` : ''}</small>
          </div>
          <div className="fleet-alert-actions">
            <button type="button" className="dv-chip" onClick={() => onShow(a)}><MapPin size={13} /> {t('Show bus')}</button>
            {!a.resolved && <button type="button" className="dv-chip is-green" onClick={() => onResolve(a)}><CheckCircle2 size={13} /> {t('Mark resolved')}</button>}
          </div>
        </li>)}</ul>}
    <p className="fleet-muted"><SignalHigh size={13} aria-hidden="true" /> {t('An alert is raised once per event: a bus that stays off its route or offline does not raise it again until it is back to normal.')}</p>
  </section>
}
