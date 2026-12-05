import React, { useCallback, useEffect, useState } from 'react'
import { BusFront, CheckCircle2, CircleAlert, Clock3, Loader2, LogOut, MapPinned, Navigation, Send, ShieldCheck, UserMinus, UserRound, X } from 'lucide-react'
import { t } from '../../models/i18n'
import { FLEET_SELECT_KEY, dateTimeText, fleetApi, statusOf } from '../../models/fleet'

// Live fleet tracking: who drives a bus. The owner asks a verified driver by e-mail or mobile number; the driver accepts
// on their dashboard. Until then the owner sees only the driver's name and that the request is waiting.

// On the owner's bus page.
export function OwnerBusDriverSection({ busId, token, notify, navigate }) {
  const [state, setState] = useState({ status: 'loading', bus: null, error: null })
  const [contact, setContact] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [confirmRemove, setConfirmRemove] = useState(false)

  const load = useCallback(async () => {
    try {
      const data = await fleetApi.bus(busId, token)
      setState({ status: 'ready', bus: data.data.bus, error: null })
    } catch (e) { setState({ status: 'error', bus: null, error: e }) }
  }, [busId, token])
  useEffect(() => { load() }, [load])

  const ask = async (event) => {
    event.preventDefault()
    if (!contact.trim()) { setError(t('Enter the driver’s e-mail address or mobile number.')); return }
    setBusy(true); setError('')
    try {
      const data = await fleetApi.requestDriver(busId, contact.trim(), token)
      setState({ status: 'ready', bus: data.data, error: null })
      setContact('')
      notify?.(t(data.message))
    } catch (e) { setError(t(e.message)) }
    setBusy(false)
  }

  const remove = async () => {
    setBusy(true); setError('')
    try {
      const data = await fleetApi.removeDriver(busId, token)
      setState({ status: 'ready', bus: data.data, error: null })
      setConfirmRemove(false)
      notify?.(t(data.message))
    } catch (e) { setError(t(e.message)) }
    setBusy(false)
  }

  const track = () => {
    try { sessionStorage.setItem(FLEET_SELECT_KEY, busId) } catch { /* private mode */ }
    navigate('Fleet tracking')
  }

  if (state.status === 'loading') return <section className="dv-panel fleet-link"><h3><UserRound size={17} /> {t('Driver & live tracking')}</h3><Loader2 size={18} className="dv-spin" /></section>
  if (state.status === 'error') return <section className="dv-panel fleet-link"><h3><UserRound size={17} /> {t('Driver & live tracking')}</h3>
    <p className="dv-alert danger" role="alert"><CircleAlert size={16} /> {t(state.error?.message || 'Could not load the driver.')}</p></section>

  const bus = state.bus
  const driver = bus.driver
  return <section className="dv-panel fleet-link">
    <h3><UserRound size={17} /> {t('Driver & live tracking')}</h3>
    {!driver && <>
      <p className="dv-small">{t('Link the verified driver of this bus. They accept on their driver dashboard; after that you see this bus live whenever they share their location during a trip.')}</p>
      <form className="fleet-link-form" onSubmit={ask} noValidate>
        <label htmlFor={`fleet-driver-${busId}`}>{t('Driver’s e-mail or mobile number')}</label>
        <div className="fleet-link-row">
          <input id={`fleet-driver-${busId}`} className="dv-input" value={contact} maxLength={255} autoComplete="off" inputMode="email"
            onChange={(e) => setContact(e.target.value)} placeholder={t('e.g. 01712-345678 or driver@example.com')} />
          <button type="submit" className="button button-green" disabled={busy}>{busy ? <Loader2 size={15} className="dv-spin" /> : <Send size={15} />} {t('Send request')}</button>
        </div>
      </form>
    </>}
    {driver && <div className="fleet-link-driver">
      <span className="fleet-row-icon is-idle"><UserRound size={18} aria-hidden="true" /></span>
      <div>
        <b>{driver.name}</b>
        {driver.linkStatus === 'ACCEPTED'
          ? <small><CheckCircle2 size={12} aria-hidden="true" /> {t('Driver of this bus since {time}', { time: dateTimeText(driver.acceptedAt) })}</small>
          : <small><Clock3 size={12} aria-hidden="true" /> {t('Request sent {time}. Waiting for the driver to accept.', { time: dateTimeText(driver.requestedAt) })}</small>}
        {driver.linkStatus === 'ACCEPTED' && <small>{t('Now')}: {t(statusOf(bus.status).label)}</small>}
      </div>
      <div className="fleet-link-actions">
        {driver.linkStatus === 'ACCEPTED' && <button type="button" className="button button-green" onClick={track}><MapPinned size={15} /> {t('Track live')}</button>}
        {!confirmRemove
          ? <button type="button" className="dv-chip" onClick={() => setConfirmRemove(true)}><UserMinus size={13} /> {driver.linkStatus === 'ACCEPTED' ? t('Remove driver') : t('Cancel request')}</button>
          : <span className="fleet-confirm">{t('Sure?')}
            <button type="button" className="dv-chip is-danger" onClick={remove} disabled={busy}>{busy ? <Loader2 size={13} className="dv-spin" /> : null} {t('Yes')}</button>
            <button type="button" className="dv-chip" onClick={() => setConfirmRemove(false)}>{t('No')}</button></span>}
      </div>
    </div>}
    {error && <p className="dv-alert danger" role="alert"><CircleAlert size={16} /> {error}</p>}
    <p className="dv-small"><ShieldCheck size={14} /> {t('You see the driver’s name and the bus’s location during trips, never their phone number or other private details.')}</p>
  </section>
}

// On the driver's dashboard: requests from bus owners, and the bus they drive.
export function DriverOwnerLinkCard({ token, notify }) {
  const [links, setLinks] = useState(null)
  const [busy, setBusy] = useState('')
  const load = useCallback(async () => {
    try { setLinks((await fleetApi.driverLinks(token)).data || []) } catch { setLinks([]) }
  }, [token])
  useEffect(() => { load() }, [load])

  const act = async (link, kind) => {
    setBusy(`${link.busId}:${kind}`)
    try {
      const data = kind === 'leave' ? await fleetApi.leave(link.busId, token) : await fleetApi.respond(link.busId, kind === 'accept', token)
      notify?.(t(data.message))
      await load()
    } catch (e) { notify?.(t(e.message), 'error') }
    setBusy('')
  }

  if (!links || links.length === 0) return null
  return <section className="dv-panel fleet-driver-card" aria-label={t('Bus owner')}>
    {links.map((link) => <div key={link.busId} className="fleet-driver-link">
      <span className="fleet-row-icon is-running"><BusFront size={18} aria-hidden="true" /></span>
      {link.linkStatus === 'PENDING' ? <>
        <div>
          <b>{t('{org} asks you to drive {bus}', { org: link.organizationName, bus: link.registrationNumber })}</b>
          <small>{link.model} · {dateTimeText(link.requestedAt)}</small>
          <small><Navigation size={12} aria-hidden="true" /> {t('If you accept, they see your bus’s location while you share it during trips, and your name. Nothing else.')}</small>
        </div>
        <div className="fleet-link-actions">
          <button type="button" className="button button-green" disabled={Boolean(busy)} onClick={() => act(link, 'accept')}>
            {busy === `${link.busId}:accept` ? <Loader2 size={15} className="dv-spin" /> : <CheckCircle2 size={15} />} {t('Accept')}</button>
          <button type="button" className="dv-chip" disabled={Boolean(busy)} onClick={() => act(link, 'decline')}><X size={13} /> {t('Decline')}</button>
        </div>
      </> : <>
        <div>
          <b>{t('You drive {bus} for {org}', { bus: link.registrationNumber, org: link.organizationName })}</b>
          <small>{t('The owner sees this bus live while you share your location during a trip.')}</small>
        </div>
        <div className="fleet-link-actions">
          <button type="button" className="dv-chip" disabled={Boolean(busy)} onClick={() => act(link, 'leave')}>
            {busy === `${link.busId}:leave` ? <Loader2 size={13} className="dv-spin" /> : <LogOut size={13} />} {t('Leave this bus')}</button>
        </div>
      </>}
    </div>)}
  </section>
}
