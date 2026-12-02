import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Activity, BusFront, Check, Clock3, MousePointerClick, RotateCcw, SlidersHorizontal, Crosshair, Flame, Info, Loader2, MapPin, Navigation, Radio, Route as RouteIcon, Search, TrendingUp, X } from 'lucide-react'
import DemandMap from '../components/DemandMap'
import { RequireSignIn } from '../components/PageParts'
import { useBusRoutes } from '../../controllers/useBusRoutes'
import { formatDateTime, formatNumber, formatTime, t } from '../../models/i18n'
import { errorText } from '../../models/messages'
import { LEVELS, LEVEL_LABEL, MARKS, RANGE_FILTERS, TIME_FILTERS, demandApi, hourLabel, hourRange, inDhaka, levelColor, locate } from '../../models/demand'

// Bus demand heatmap (passengers) and Passenger demand (drivers): where people want buses, from real pickup bookings
// and boardings. GPS is optional: with it the map opens around the user; without it, all of Dhaka, and search always
// works. Drivers also see demand near them on their own route; it only informs, it never changes their route.

// ---------------------------------------------------------------- search

function PlaceSearch({ token, onPick }) {
  const [text, setText] = useState('')
  const [open, setOpen] = useState(false)
  const [list, setList] = useState([])
  const [asked, setAsked] = useState('') // the text the stop suggestions are for
  const [busy, setBusy] = useState(false)
  const [note, setNote] = useState('')
  const box = useRef(null)
  // Live suggestions come from the app's own checkpoints; other places are searched when Enter is pressed.
  useEffect(() => {
    const query = text.trim()
    if (query.length < 2) { setList([]); setAsked(''); return undefined }
    const id = window.setTimeout(() => {
      demandApi.search(query, token).then((res) => { setList(res.data || []); setAsked(query) }).catch(() => { setList([]); setAsked(query) })
    }, 250)
    return () => window.clearTimeout(id)
  }, [text, token])
  useEffect(() => {
    if (!open) return undefined
    const away = (e) => { if (!box.current?.contains(e.target)) setOpen(false) }
    document.addEventListener('pointerdown', away)
    return () => document.removeEventListener('pointerdown', away)
  }, [open])
  const choose = (item) => { setText(t(item.name)); setOpen(false); setNote(''); onPick(item) }
  const submit = async (e) => {
    e?.preventDefault()
    const query = text.trim()
    if (query.length < 2) return
    if (list.length) { choose(list[0]); return }
    setBusy(true); setNote('')
    try {
      const res = await demandApi.places(query, token)
      const places = (res.data || []).map((p) => ({ kind: 'place', name: String(p.displayName || p.display_name || query).split(',').slice(0, 2).join(','), lat: Number(p.lat), lng: Number(p.lon ?? p.lng) }))
        .filter((p) => inDhaka(p))
      if (places.length) { setList(places); setOpen(true); if (places.length === 1) choose(places[0]) }
      else setNote(t('No place in Dhaka matches "{text}". Try a bus stop or area name.', { text: query }))
    } catch (err) { setNote(errorText(err)) } finally { setBusy(false) }
  }
  return <form className="dm-search" ref={box} onSubmit={submit} role="search">
    <div className="dm-search-box">
      <Search size={17} aria-hidden="true" />
      <input value={text} onChange={(e) => { setText(e.target.value); setOpen(true); setNote('') }} onFocus={() => setOpen(true)}
        placeholder={t('Search a Dhaka area, road or bus stop, e.g. Merul Badda')} aria-label={t('Search a place')} autoComplete="off"
        role="combobox" aria-expanded={open && list.length > 0} aria-controls="dm-search-list" />
      {text && <button type="button" className="dm-icon" onClick={() => { setText(''); setList([]); setNote('') }} aria-label={t('Clear')}><X size={14} /></button>}
      <button type="submit" className="dm-go" disabled={busy || text.trim().length < 2}>{busy ? <Loader2 size={15} className="dm-spin" /> : t('Search')}</button>
    </div>
    {open && (list.length > 0 || (asked && asked === text.trim() && !busy)) && <ul className="dm-options" id="dm-search-list" role="listbox">
      {!list.length && <li role="option" aria-selected="false" className="dm-option-search" onPointerDown={(e) => e.preventDefault()} onClick={() => submit()}>
        <Search size={14} /><span>{t('No bus stop named "{text}". Press Search to find it in Dhaka.', { text: text.trim() })}</span></li>}
      {list.map((item) => <li key={`${item.kind}-${item.name}-${item.lat}`} role="option" aria-selected="false" onPointerDown={(e) => e.preventDefault()} onClick={() => choose(item)}>
        {item.kind === 'checkpoint' ? <BusFront size={14} /> : <MapPin size={14} />}<span>{t(item.name)}</span><small>{item.kind === 'checkpoint' ? t('Checkpoint') : t('Place')}</small></li>)}
    </ul>}
    {note && <p className="dm-note" role="status">{note}</p>}
  </form>
}

// ---------------------------------------------------------------- small pieces

const filterLabel = (list, id) => t(list.find(([key]) => key === id)?.[1] || '')

// The map filters, in the order people decide: when, which days, which route. Nothing is picked at first, and each one
// is optional: tap a chosen time or date again to unselect it (no time = the whole day, no date = every record), and
// the route has its own clear button. A line underneath says in words what the map is showing, and Reset clears all.
function Filters({ time, onTime, range, onRange, routeId, onRoute, routeOptions, driver }) {
  const route = routeOptions.find((r) => r.id === routeId)
  const changed = Boolean(time) || Boolean(range) || Boolean(routeId)
  const when = time ? filterLabel(TIME_FILTERS, time) : t('All day')
  const days = time === 'current' ? t('the last 2 hours') : range ? filterLabel(RANGE_FILTERS, range) : t('All dates')
  const where = route ? route.label : driver ? t('All Dhaka') : t('All routes')
  return <section className="dm-filters" aria-label={t('Map filters')}>
    <header className="dm-filter-head">
      <span className="dm-filter-icon" aria-hidden="true"><SlidersHorizontal size={16} /></span>
      <div><b>{t('Filter the map')}</b><small>{t('Choose a time, dates and a route. Tap a chosen button again to unselect it.')}</small></div>
      {changed && <button type="button" className="dm-reset" onClick={() => { onTime(''); onRange(''); onRoute('') }}><RotateCcw size={14} /> {t('Reset filters')}</button>}
    </header>

    <div className="dm-filter-group">
      <span className="dm-step"><i>1</i> {t('Time of day')} <em>{t('optional')}</em></span>
      <div className="dm-chips" role="group" aria-label={t('Time of day')}>
        {TIME_FILTERS.map(([id, text]) => <button key={id} type="button" className={time === id ? 'is-on' : ''} aria-pressed={time === id}
          title={time === id ? t('Tap again to unselect') : undefined} onClick={() => onTime(time === id ? '' : id)}>
          {time === id && <Check size={14} aria-hidden="true" />}{t(text)}{time === id && <X size={13} className="dm-chip-x" aria-hidden="true" />}</button>)}
      </div>
    </div>

    <div className="dm-filter-group">
      <span className="dm-step"><i>2</i> {t('Dates')} <em>{t('optional')}</em></span>
      {time === 'current'
        ? <p className="dm-filter-note"><Clock3 size={13} /> {t('“Right now” always uses the last 2 hours, so no date is needed.')}</p>
        : <div className="dm-chips" role="group" aria-label={t('Dates')}>
          {RANGE_FILTERS.map(([id, text]) => <button key={id} type="button" className={range === id ? 'is-on' : ''} aria-pressed={range === id}
            title={range === id ? t('Tap again to unselect') : undefined} onClick={() => onRange(range === id ? '' : id)}>
            {range === id && <Check size={14} aria-hidden="true" />}{t(text)}{range === id && <X size={13} className="dm-chip-x" aria-hidden="true" />}</button>)}
        </div>}
    </div>

    <div className="dm-filter-group">
      <span className="dm-step"><i>3</i> {t('Bus route')} <em>{t('optional')}</em></span>
      <div className={`dm-route${routeId ? ' is-on' : ''}`}>
        <RouteIcon size={15} aria-hidden="true" />
        <select value={routeId} onChange={(e) => onRoute(e.target.value)} aria-label={t('Bus route')}>
          <option value="">{driver ? t('All Dhaka') : t('All routes')}</option>
          {routeOptions.map((r) => <option key={r.id} value={r.id}>{r.label}</option>)}
        </select>
        {routeId && <button type="button" className="dm-route-clear" onClick={() => onRoute('')} aria-label={t('Clear route')} title={t('Clear route')}><X size={14} /></button>}
      </div>
    </div>

    <p className="dm-filter-summary" aria-live="polite"><Info size={14} aria-hidden="true" />
      <span>{t('Showing demand for')} <b>{when}</b> · <b>{days}</b> · <b>{where}</b></span></p>
  </section>
}

const Level = ({ level }) => <span className={`dm-level is-${level}`}><i style={{ background: levelColor(level) }} aria-hidden="true" />{t(LEVEL_LABEL[level] || level)}</span>

// How to read the map, in plain words, right above it: what a circle is, what its size and colour mean, what to tap.
const MapGuide = () => <div className="dm-guide">
  <b className="dm-guide-title"><Info size={15} aria-hidden="true" /> {t('How to read this map')}</b>
  <ol>
    <li><i className="dm-guide-dot" style={{ background: MARKS.quietFill, borderColor: MARKS.quietStroke }} aria-hidden="true" />{t('Each circle is a bus stop.')}</li>
    <li><i className="dm-guide-dot is-big" style={{ background: levelColor('very-high') }} aria-hidden="true" />{t('A bigger, redder circle means more people booked a bus there.')}</li>
    <li><i className="dm-guide-tap" aria-hidden="true"><MousePointerClick size={13} /></i>{t('Tap a circle to see its numbers.')}</li>
  </ol>
</div>

// Under the map: every mark the map draws, in two labelled groups, each drawn exactly as on the map (see MARKS).
const PlacePinIcon = () => <svg width="12" height="16" viewBox="0 0 28 38" aria-hidden="true"><path d="M14 1C7 1 1.5 6.4 1.5 13.3 1.5 22.6 14 37 14 37s12.5-14.4 12.5-23.7C26.5 6.4 21 1 14 1z" fill={MARKS.place} /><circle cx="14" cy="13.5" r="5" fill="#fff" /></svg>
export const Legend = () => <div className="dm-key">
  <div className="dm-key-group">
    <span className="dm-key-title"><Flame size={14} aria-hidden="true" />{t('Demand levels')}</span>
    <ul className="dm-legend" aria-label={t('Demand levels')}>
      {LEVELS.map(([id, label]) => <li key={id}><span className="dm-swatch"><i className={`is-${id}`} style={{ background: levelColor(id) }} aria-hidden="true" /></span>{t(label)}</li>)}
      <li><span className="dm-swatch"><i className="is-none" style={{ background: MARKS.quietFill, borderColor: MARKS.quietStroke }} aria-hidden="true" /></span>{t('No bookings yet')}</li>
    </ul>
  </div>
  <div className="dm-key-group">
    <span className="dm-key-title"><MapPin size={14} aria-hidden="true" />{t('Map symbols')}</span>
    <ul className="dm-legend" aria-label={t('Map symbols')}>
      <li><span className="dm-swatch"><i className="is-selected" style={{ borderColor: MARKS.selected }} aria-hidden="true" /></span>{t('The stop you tapped')}</li>
      <li><span className="dm-swatch"><i className="is-me" style={{ background: MARKS.me }} aria-hidden="true" /></span>{t('You are here')}</li>
      <li><span className="dm-swatch"><PlacePinIcon /></span>{t('The place you searched')}</li>
    </ul>
  </div>
</div>

// Demand by hour of day: one series, so no legend box; each bar has its own tooltip and the numbers are also in a
// table for screen readers.
export function HourChart({ hours, peak }) {
  const max = Math.max(1, ...hours.map((h) => h.count))
  const total = hours.reduce((s, h) => s + h.count, 0)
  if (!total) return <p className="dm-muted">{t('No bookings or boardings in this period yet.')}</p>
  return <figure className="dm-chart">
    <figcaption>{t('Demand by hour of day')}{peak != null && <b> · {t('Peak {time}', { time: hourRange(peak) })}</b>}</figcaption>
    <div className="dm-bars" aria-hidden="true">
      {hours.map((h) => <div key={h.hour} className={`dm-bar${h.hour === peak ? ' is-peak' : ''}`} title={`${hourRange(h.hour)}: ${h.count}`}>
        <i style={{ height: `${Math.max(h.count ? 4 : 0, (h.count / max) * 100)}%` }} /><span className="dm-tip">{hourRange(h.hour)} · {formatNumber(h.count)}</span>
      </div>)}
    </div>
    <div className="dm-axis" aria-hidden="true"><span>12 AM</span><span>6 AM</span><span>12 PM</span><span>6 PM</span><span>11 PM</span></div>
    <table className="sr-only"><caption>{t('Demand by hour of day')}</caption><tbody>
      {hours.map((h) => <tr key={h.hour}><th scope="row">{hourRange(h.hour)}</th><td>{h.count}</td></tr>)}</tbody></table>
  </figure>
}

function Stat({ icon: Icon, label, value, hint }) {
  return <div className="dm-stat"><Icon size={17} /><span><small>{label}</small><b>{value}</b>{hint && <em>{hint}</em>}</span></div>
}

// ---------------------------------------------------------------- predictions

export function Predictions({ token, routeId, checkpoint }) {
  const [state, setState] = useState({ status: 'loading' })
  useEffect(() => {
    let live = true
    setState({ status: 'loading' })
    demandApi.predictions({ routeId, checkpointId: checkpoint?.id, name: checkpoint?.name }, token)
      .then((res) => live && setState({ status: 'ready', data: res.data }))
      .catch((e) => live && setState({ status: 'error', error: errorText(e) }))
    return () => { live = false }
  }, [token, routeId, checkpoint?.id, checkpoint?.name])
  const scope = checkpoint ? t(checkpoint.name) : routeId ? t('the selected route') : t('all of Dhaka')
  return <section className="dm-card dm-predict" aria-label={t('Predicted demand')}>
    <h3><TrendingUp size={17} /> {t('Predicted demand')} <span className="dm-tag is-predicted">{t('Prediction')}</span></h3>
    <p className="dm-muted">{t('For {scope}. Expected bookings and boardings, from the same weekday and hours in past weeks. This is an estimate, not actual demand.', { scope })}</p>
    {state.status === 'loading' ? <p className="dm-muted"><Loader2 size={14} className="dm-spin" /> {t('Loading…')}</p>
      : state.status === 'error' ? <p className="dm-error">{state.error}</p>
        : <div className="dm-predict-grid">{state.data.windows.map((w) => <div key={w.key} className={`dm-predict-item${w.sufficient ? '' : ' is-empty'}`}>
          <small>{t(w.label)}</small>
          {w.sufficient ? <><b>≈ {formatNumber(w.expected, { maximumFractionDigits: 1 })}</b>
            <span>{t('Past weeks: {low}–{high} · {n} weeks', { low: w.low, high: w.high, n: w.weeksUsed })}</span></>
            : <span className="dm-insufficient">{t(w.message)}</span>}
        </div>)}</div>}
  </section>
}

// ---------------------------------------------------------------- the explorer (shared)

const DHAKA_VIEW = { lat: 23.7808, lng: 90.4093, zoom: 12 }

export function DemandExplorer({ token, routeOptions, driver = false, onLocated, children }) {
  // No time of day picked means all day. The date choice always has one option picked.
  const [pickedTime, setPickedTime] = useState('')
  const time = pickedTime || 'all'
  // No date picked means every record (the server's 'all').
  const [pickedRange, setPickedRange] = useState('')
  const range = pickedRange || 'all'
  const [routeId, setRouteId] = useState('')
  const [bounds, setBounds] = useState(null)
  const [map, setMap] = useState({ status: 'loading', data: null })
  const [me, setMe] = useState(null)
  const [place, setPlace] = useState(null)
  const [focus, setFocus] = useState(null)
  const [gps, setGps] = useState({ status: 'asking', message: '' }) // asking | on | off
  const [selected, setSelected] = useState(null)
  const [detail, setDetail] = useState({ status: 'idle' })
  const [trend, setTrend] = useState(null)
  const [route, setRoute] = useState({ status: 'idle' })
  const asked = useRef(false)

  // GPS once when the page opens (never asked again by itself); denied or unavailable: all of Dhaka.
  const useMyLocation = useCallback(async (manual) => {
    setGps((g) => ({ ...g, status: 'asking' }))
    try {
      const here = await locate()
      if (!inDhaka(here)) {
        setGps({ status: 'off', message: t('You are outside Dhaka, so the map shows all of Dhaka.') })
        if (manual) setFocus({ ...DHAKA_VIEW, key: Date.now() })
        return
      }
      setMe(here); setGps({ status: 'on', message: '' }); onLocated?.(here)
      setFocus({ ...here, zoom: 15, key: Date.now() })
    } catch (e) {
      setGps({ status: 'off', message: e.message })
      if (manual) setFocus({ ...DHAKA_VIEW, key: Date.now() })
    }
  }, [onLocated])
  useEffect(() => { if (!asked.current) { asked.current = true; useMyLocation(false) } }, [useMyLocation])

  const filter = useMemo(() => ({ time, range, routeId: routeId || undefined }), [time, range, routeId])
  useEffect(() => {
    let live = true
    setMap((m) => ({ ...m, status: m.data ? 'refreshing' : 'loading' }))
    demandApi.heatmap({ ...filter, bounds }, token)
      .then((res) => live && setMap({ status: 'ready', data: res.data }))
      .catch((e) => live && setMap((m) => ({ ...m, status: 'error', error: errorText(e) })))
    return () => { live = false }
  }, [filter, bounds, token])
  useEffect(() => {
    let live = true
    demandApi.trends(filter, token).then((res) => live && setTrend(res.data)).catch(() => live && setTrend(null))
    return () => { live = false }
  }, [filter, token])
  useEffect(() => {
    if (!selected) { setDetail({ status: 'idle' }); return undefined }
    let live = true
    setDetail({ status: 'loading' })
    demandApi.checkpoint(selected, { time, range }, token)
      .then((res) => live && setDetail({ status: 'ready', data: res.data }))
      .catch((e) => live && setDetail({ status: 'error', error: errorText(e) }))
    return () => { live = false }
  }, [selected, time, range, token])
  useEffect(() => {
    if (!routeId) { setRoute({ status: 'idle' }); return undefined }
    let live = true
    setRoute({ status: 'loading' })
    demandApi.route(routeId, { time, range }, token)
      .then((res) => live && setRoute({ status: 'ready', data: res.data }))
      .catch((e) => live && setRoute({ status: 'error', error: errorText(e) }))
    return () => { live = false }
  }, [routeId, time, range, token])

  const pick = (item) => {
    setPlace(item.kind === 'place' ? item : null)
    setFocus({ lat: item.lat, lng: item.lng, zoom: 15, key: Date.now() })
    if (item.kind === 'checkpoint') setSelected(item.name.trim().toLowerCase().replace(/\s+/g, ' '))
  }
  const points = map.data?.checkpoints || []
  const shown = points
  const top = points.find((p) => p.score > 0)
  const selectedPoint = points.find((p) => p.id === selected) || detail.data?.demand

  return <div className="dm-explorer">
    <PlaceSearch token={token} onPick={pick} />
    <Filters time={pickedTime} onTime={setPickedTime} range={pickedRange} onRange={setPickedRange} routeId={routeId} onRoute={setRouteId}
      routeOptions={routeOptions} driver={driver} />

    <div className="dm-layout">
      <div className="dm-map-wrap">
        <MapGuide />
        <div className="dm-map-area">
          <DemandMap points={shown} selected={selected} onSelect={setSelected} me={me} place={place} focus={focus} onView={setBounds} />
          <button type="button" className={`dm-mylocation${gps.status === 'on' ? ' is-on' : ''}`} onClick={() => useMyLocation(true)} disabled={gps.status === 'asking'}>
            {gps.status === 'asking' ? <Loader2 size={16} className="dm-spin" /> : <Crosshair size={16} />} {t('My location')}</button>
          {map.status === 'loading' && <div className="dm-map-loading"><Loader2 size={18} className="dm-spin" /> {t('Loading demand…')}</div>}
        </div>
        <div className="dm-map-foot"><Legend />
          <span className="dm-updated">{map.status === 'refreshing' ? <Loader2 size={12} className="dm-spin" /> : <Clock3 size={12} />} {map.data ? t('Updated {time}', { time: formatTime(map.data.updatedAt) }) : t('Loading…')}</span></div>
      </div>

      <aside className="dm-side">
        {gps.status === 'off' && gps.message && <p className="dm-note"><Info size={15} /> {gps.message}</p>}
        {map.status === 'error' && <p className="dm-error" role="alert">{map.error}</p>}
        <div className="dm-stats">
          <Stat icon={Activity} label={t('Demand in view')} value={formatNumber(map.data?.totalScore ?? 0)} hint={t('bookings + boardings')} />
          <Stat icon={MapPin} label={t('Busy checkpoints')} value={formatNumber(map.data?.checkpointsWithDemand ?? 0)} />
          <Stat icon={Flame} label={t('Busiest here')} value={top ? t(top.name) : '—'} />
          <Stat icon={Clock3} label={t('Peak time')} value={trend?.peakHour != null ? hourLabel(trend.peakHour) : '—'} />
        </div>

        {selected ? <CheckpointPanel detail={detail} point={selectedPoint} onClose={() => setSelected(null)} />
          : <p className="dm-hint"><MapPin size={15} /> {t('Tap any circle on the map to see how busy that bus stop is.')}</p>}

        {routeId && <RoutePanel state={route} />}
        {children}
      </aside>

      {/* Under the map, in the same grid, so a tall side panel never leaves an empty space below the map. */}
      <div className="dm-lower">
        <section className="dm-card"><h3><BarIcon /> {t('Actual demand')} <span className="dm-tag is-actual">{t('Actual')}</span></h3>
          {trend ? <HourChart hours={trend.hours} peak={trend.peakHour} /> : <p className="dm-muted">{t('Loading…')}</p>}
        </section>
        {/* The server predicts for one scope: a tapped checkpoint wins over the route filter. */}
        <Predictions token={token} routeId={selected && selectedPoint ? undefined : routeId || undefined}
          checkpoint={selected && selectedPoint ? { id: selected, name: selectedPoint.name } : null} />
      </div>
    </div>
    <p className="dm-method"><Info size={13} /> {t('Demand counts real pickup bookings and real boardings. Levels compare each checkpoint with the busiest one for the same filters. Individual passengers are never shown.')}</p>
  </div>
}

const BarIcon = () => <Activity size={17} />

function CheckpointPanel({ detail, point, onClose }) {
  return <section className="dm-card dm-detail" aria-label={t('Checkpoint demand')}>
    <div className="dm-detail-head"><div><small>{t('Checkpoint')}</small><h3>{point ? t(point.name) : '…'}</h3></div>
      <button type="button" className="dm-icon" onClick={onClose} aria-label={t('Close')}><X size={15} /></button></div>
    {detail.status === 'loading' ? <p className="dm-muted"><Loader2 size={14} className="dm-spin" /> {t('Loading…')}</p>
      : detail.status === 'error' ? <p className="dm-error">{detail.error}</p>
        : detail.status === 'ready' && <>
          <Level level={detail.data.demand.level} />
          <dl className="dm-facts">
            <div><dt>{t('Booking requests')}</dt><dd>{formatNumber(detail.data.demand.requests)}</dd></div>
            <div><dt>{t('Successful bookings')}</dt><dd>{formatNumber(detail.data.demand.successful)}</dd></div>
            <div><dt>{t('Cancelled bookings')}</dt><dd>{formatNumber(detail.data.demand.cancelled)}</dd></div>
            <div><dt>{t('Boardings')}</dt><dd>{formatNumber(detail.data.demand.boardings)}</dd></div>
            <div><dt>{t('Buses live now')}</dt><dd>{formatNumber(detail.data.liveBuses ?? 0)}</dd></div>
            <div><dt>{t('Last updated')}</dt><dd>{formatDateTime(detail.data.updatedAt)}</dd></div>
          </dl>
          {detail.data.routes.length > 0 && <p className="dm-routes"><BusFront size={14} /> {t('Routes here')}: {detail.data.routes.slice(0, 6).map((r) => t(r.busName) + (r.routeNumber ? ` (${r.routeNumber})` : '')).join(', ')}{detail.data.routes.length > 6 ? ` +${detail.data.routes.length - 6}` : ''}</p>}
        </>}
  </section>
}

export function RoutePanel({ state, title }) {
  if (state.status === 'loading') return <section className="dm-card"><p className="dm-muted"><Loader2 size={14} className="dm-spin" /> {t('Loading…')}</p></section>
  if (state.status === 'error') return <section className="dm-card"><p className="dm-error">{state.error}</p></section>
  if (state.status !== 'ready') return null
  const r = state.data
  return <section className="dm-card dm-route-card" aria-label={t('Route demand')}>
    <div className="dm-detail-head"><div><small>{title || t('Route demand')}</small><h3>{t(r.busName)}{r.routeNumber ? ` · ${r.routeNumber}` : ''}</h3></div><Level level={r.level} /></div>
    <dl className="dm-facts">
      <div><dt>{t('Booking requests')}</dt><dd>{formatNumber(r.requests)}</dd></div>
      <div><dt>{t('Boardings')}</dt><dd>{formatNumber(r.boardings)}</dd></div>
      <div><dt>{t('Peak time')}</dt><dd>{r.peakHour != null ? hourRange(r.peakHour) : '—'}</dd></div>
      <div><dt>{t('Buses live now')}</dt><dd>{formatNumber(r.liveBuses ?? 0)}</dd></div>
    </dl>
    <h4>{t('Most demanded checkpoints')}</h4>
    {!r.topCheckpoints.length ? <p className="dm-muted">{t('No demand on this route for these filters yet.')}</p>
      : <ol className="dm-top">{r.topCheckpoints.map((c) => <li key={c.id}><span>{t(c.name)}</span><Level level={c.level} /><b>{formatNumber(c.score)}</b></li>)}</ol>}
  </section>
}

// ---------------------------------------------------------------- passenger page

const Hero = ({ eyebrow, title, text }) => <section className="dm-hero">
  <span className="dm-eyebrow"><Flame size={14} /> {eyebrow}</span><h1>{title}</h1><p>{text}</p>
</section>

export function DemandHeatmapPage({ token, signedIn, openAuth }) {
  const [routes] = useBusRoutes()
  const options = useMemo(() => (routes.status === 'ready' ? routes.buses : [])
    .map((b) => ({ id: b._id, label: `${t(b.busName)}${b.routeNumber ? ` · ${b.routeNumber}` : ''}` }))
    .sort((a, b) => a.label.localeCompare(b.label)), [routes])
  const hero = <Hero eyebrow={t('LIVE FROM REAL BOOKINGS')} title={t('Bus demand heatmap')}
    text={t('See where people in Dhaka are waiting for buses, when demand peaks, and what to expect next.')} />
  if (!signedIn) return <div className="page inner-page dm-page">{hero}<RequireSignIn openAuth={openAuth} /></div>
  return <div className="page inner-page dm-page">{hero}<DemandExplorer token={token} routeOptions={options} /></div>
}

export { Hero as DemandHero, Navigation, Radio }
