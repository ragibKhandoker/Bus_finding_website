import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Info, Loader2, Navigation } from 'lucide-react'
import { DriverLayout } from '../../components/driver/ops/DriverShell'
import { formatNumber, t } from '../../../models/i18n'
import { errorText } from '../../../models/messages'
import { LEVEL_LABEL, demandApi, hourRange, levelColor } from '../../../models/demand'
import { DemandExplorer, RoutePanel } from '../DemandHeatmap'

// /driver/demand: passenger demand for drivers. Demand near the driver on their own assigned route(s), and those
// routes' analysis, besides the same Dhaka map passengers see. Decision support only: it never assigns, changes or
// authorises leaving a route.
export function DriverDemandPage(props) {
  return <DriverLayout page="Driver demand" title={t('Passenger demand')} {...props}><Body {...props} /></DriverLayout>
}

function Body({ token }) {
  const [assigned, setAssigned] = useState({ status: 'loading', items: [] })
  const [here, setHere] = useState(null)
  const [nearby, setNearby] = useState({ status: 'idle', items: [] })
  useEffect(() => {
    demandApi.assignedRoutes({ time: 'all', range: '7d' }, token)
      .then((res) => setAssigned({ status: 'ready', items: res.data || [] }))
      .catch((e) => setAssigned({ status: 'error', items: [], error: errorText(e) }))
  }, [token])
  useEffect(() => {
    if (!here) return undefined
    let live = true
    setNearby({ status: 'loading', items: [] })
    demandApi.nearby({ lat: here.lat, lng: here.lng, time: 'all', range: '7d' }, token)
      .then((res) => live && setNearby({ status: 'ready', items: res.data || [], assignedRoutes: res.assignedRoutes }))
      .catch((e) => live && setNearby({ status: 'error', items: [], error: errorText(e) }))
    return () => { live = false }
  }, [here, token])
  const located = useCallback((p) => setHere(p), [])
  const options = useMemo(() => assigned.items.map((r) => ({ id: r.routeId, label: `${t(r.busName)}${r.routeNumber ? ` · ${r.routeNumber}` : ''}` })), [assigned.items])

  return <div className="do-content dm-driver">
    <p className="do-note"><Info size={15} /> {t('Demand is shown to help you plan. Always follow your assigned route; this page never changes it.')}</p>
    <DemandExplorer token={token} routeOptions={options} driver onLocated={located}>
      <section className="dm-card" aria-label={t('High demand near you')}>
        <h3><Navigation size={16} /> {t('High demand near you')}</h3>
        {!here ? <p className="dm-muted">{t('Share your location (My location on the map) to see demand near you on your route.')}</p>
          : nearby.status === 'loading' ? <p className="dm-muted"><Loader2 size={14} className="dm-spin" /> {t('Loading…')}</p>
            : nearby.status === 'error' ? <p className="dm-error">{nearby.error}</p>
              : nearby.assignedRoutes === 0 ? <p className="dm-muted">{t('No route is assigned to you yet.')}</p>
                : !nearby.items.length ? <p className="dm-muted">{t('No checkpoint of your route within 5 km of you.')}</p>
                  : <ol className="dm-top">{nearby.items.map((n) => <li key={n.checkpoint.id}>
                    <span>{t(n.checkpoint.name)}<small>{t('{km} km away', { km: formatNumber(n.distanceKm, { maximumFractionDigits: 1 }) })}{n.peakHour != null ? ` · ${t('peak {time}', { time: hourRange(n.peakHour) })}` : ''}</small></span>
                    <span className={`dm-level is-${n.checkpoint.level}`}><i style={{ background: levelColor(n.checkpoint.level) }} aria-hidden="true" />{t(LEVEL_LABEL[n.checkpoint.level])}</span>
                    <b title={t('Bookings + boardings, last 7 days')}>{formatNumber(n.checkpoint.score)}</b></li>)}</ol>}
      </section>
      {assigned.status === 'ready' && assigned.items.map((r) => <RoutePanel key={r.routeId} state={{ status: 'ready', data: r }} title={t('Your route · last 7 days')} />)}
      {assigned.status === 'error' && <p className="dm-error">{assigned.error}</p>}
    </DemandExplorer>
  </div>
}
