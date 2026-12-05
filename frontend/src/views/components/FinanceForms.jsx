import React, { useEffect, useState } from 'react'
import { Banknote, BusFront, CalendarDays, CircleAlert, Fuel, Gauge, Hash, Loader2, MapPin, Receipt, Route, Save, Tags, Wallet } from 'lucide-react'
import { t } from '../../models/i18n'
import {
  EXPENSE_CATEGORIES, FUEL_TYPES, FUEL_UNITS, REVENUE_SOURCES, TRIP_STATUS, amountProblems, dhakaNowLocal, dhakaToday, financeApi, fuelProblems,
  fuelTotal, taka, toLocalInput,
} from '../../models/finance'
import { DvField } from './driver/DriverFormSections'
import { DocumentUploadField } from './driver/DocumentUploadField'
import { ConfirmDialog, DvModal } from './driver/DriverModals'

// The add / edit forms of the finance pages, each in a dialog. The server re-checks everything and works out every
// total itself; a record that looks like one already saved is only saved again after the owner confirms it.

// The trips a record of this bus can be linked to (driven by the bus's linked driver).
export function useBusTrips(busId, token) {
  const [state, setState] = useState({ busId: '', trips: [], loading: false })
  useEffect(() => {
    if (!busId) { setState({ busId: '', trips: [], loading: false }); return undefined }
    let live = true
    setState((s) => ({ ...s, loading: true }))
    financeApi.trips(busId, {}, token).then((d) => live && setState({ busId, trips: d.data || [], loading: false }))
      .catch(() => live && setState({ busId, trips: [], loading: false }))
    return () => { live = false }
  }, [busId, token])
  return state
}

// Why the trip list holds what it holds, so an empty list never looks broken.
function tripHint(busId, bus, trips, loading) {
  if (!busId) return 'Choose the bus first to see its trips.'
  if (loading) return 'Loading trips…'
  if (!bus?.hasDriver && !trips.length) return 'Link a driver to this bus (My buses) to choose its trips.'
  if (!trips.length) return 'This bus has no trips yet. Leave it as a daily cost.'
  return 'Leave empty for a daily cost that is not for one trip.'
}

const tripText = (trip) => `${trip.code} · ${trip.date} ${trip.departure} · ${trip.route}${trip.status !== 'COMPLETED' ? ` · ${t(TRIP_STATUS[trip.status] || trip.status)}` : ''}`

function BusAndTrip({ form, set, errors, buses, token, optionalTrip = true }) {
  const { trips, loading } = useBusTrips(form.busId, token)
  const bus = buses.find((b) => b.id === form.busId)
  return <>
    <DvField label="Bus" icon={BusFront} error={errors.busId}>
      <select className={`dv-input${form.busId ? '' : ' is-empty'}`} value={form.busId} onChange={(e) => { set('busId', e.target.value); set('tripId', '') }}>
        <option value="" disabled>{t('Choose a bus…')}</option>
        {buses.map((b) => <option key={b.id} value={b.id}>{b.registrationNumber}{b.status === 'INACTIVE' ? ` (${t('Inactive')})` : ''}</option>)}
      </select>
    </DvField>
    <DvField label="Trip" icon={Route} optional={optionalTrip} hint={tripHint(form.busId, bus, trips, loading)}>
      <select className={`dv-input${form.tripId ? '' : ' is-empty'}`} value={form.tripId} disabled={!form.busId} onChange={(e) => set('tripId', e.target.value)}>
        <option value="">{loading ? t('Loading trips…') : t('Select a trip (optional)')}</option>
        {trips.map((trip) => <option key={trip.id} value={trip.id}>{tripText(trip)}</option>)}
      </select>
    </DvField>
  </>
}

// Sends the form; on "looks like a duplicate" asks first and sends again with allowDuplicate.
function useSubmit({ kind, record, token, onSaved, notify }) {
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState('')
  const [duplicate, setDuplicate] = useState(null)
  const send = async (body) => {
    setBusy(true); setProblem('')
    try {
      const res = record ? await financeApi.update(kind, record.id, body, token) : await financeApi.add(kind, body, token)
      notify?.(t(res.message))
      onSaved(res.data)
    } catch (e) {
      if (e.status === 409) setDuplicate({ body, message: e.message })
      else setProblem(t(e.message))
      setBusy(false)
    }
  }
  const dialog = duplicate && <ConfirmDialog title={t('Save a second record?')} confirmLabel={t('Yes, save it')} busy={busy}
    message={`${t(duplicate.message)} ${t('Save it only if this really is a second, separate payment.')}`}
    onClose={() => setDuplicate(null)} onConfirm={() => { const body = { ...duplicate.body, allowDuplicate: true }; setDuplicate(null); send(body) }} />
  return { busy, problem, send, dialog }
}

function Actions({ busy, onClose, saved }) {
  return <div className="dv-modal-actions">
    <button type="button" className="button button-outline" onClick={onClose} disabled={busy}>{t('Cancel')}</button>
    <button type="submit" className="button button-green" disabled={busy}>{busy ? <Loader2 size={15} className="dv-spin" /> : <Save size={15} />} {saved ? t('Save changes') : t('Save')}</button>
  </div>
}

function ReceiptField({ value, onChange, record, removed, setRemoved, onView }) {
  if (record?.hasReceipt && !value && !removed) {
    return <div className="fin-receipt-current wide"><Receipt size={16} aria-hidden="true" /><span>{t('A receipt is attached.')}</span>
      <button type="button" className="dv-chip" onClick={onView}>{t('View')}</button>
      <button type="button" className="dv-chip danger" onClick={() => setRemoved(true)}>{t('Remove')}</button></div>
  }
  return <div className="wide"><DocumentUploadField compact label="Receipt or invoice" hint="A photo of the receipt (JPG, PNG or WebP)." value={value}
    onChange={(v) => { onChange(v); setRemoved(false) }} /></div>
}

// ---- Fuel ----

export function FuelForm({ record, buses, token, notify, onSaved, onClose, onViewReceipt, defaultBusId = '' }) {
  const [form, setForm] = useState(() => record ? {
    busId: record.busId, tripId: record.tripId || '', fuelType: record.fuelType, unit: record.unit, quantity: String(record.quantity),
    unitPrice: String(record.unitPrice), purchasedAt: toLocalInput(record.purchasedAt), stationName: record.stationName, notes: record.notes || '',
  } : { busId: defaultBusId, tripId: '', fuelType: '', unit: '', quantity: '', unitPrice: '', purchasedAt: '', stationName: '', notes: '' })
  const [receipt, setReceipt] = useState()
  const [removed, setRemoved] = useState(false)
  const [errors, setErrors] = useState({})
  const set = (k, v) => { setForm((f) => ({ ...f, [k]: v })); setErrors((e) => ({ ...e, [k]: '' })) }
  const { busy, problem, send, dialog } = useSubmit({ kind: 'fuel', record, token, onSaved, notify })
  const total = fuelTotal(form.quantity, form.unitPrice)
  const unitShort = FUEL_UNITS[form.unit]?.short

  const submit = (event) => {
    event.preventDefault()
    const found = fuelProblems(form)
    if (form.purchasedAt > dhakaNowLocal()) found.purchasedAt = t('The purchase time cannot be in the future.')
    setErrors(found)
    if (Object.keys(found).length) return
    send({ ...form, tripId: form.tripId || null, quantity: Number(form.quantity), unitPrice: Number(form.unitPrice), receipt: receipt?.data, removeReceipt: removed })
  }

  return <DvModal title={record ? t('Edit fuel expense') : t('Add fuel expense')} subtitle={t('Fuel bought for one of your buses.')} onClose={onClose} wide>
    <form className="dv-grid fin-form" onSubmit={submit} noValidate>
      <BusAndTrip form={form} set={set} errors={errors} buses={buses} token={token} />
      <DvField label="Fuel type" icon={Fuel} error={errors.fuelType}>
        <select className={`dv-input${form.fuelType ? '' : ' is-empty'}`} value={form.fuelType} onChange={(e) => { const type = FUEL_TYPES.find((f) => f.value === e.target.value); set('fuelType', type?.value || ''); set('unit', type?.unit || '') }}>
          <option value="" disabled>{t('Choose the fuel type…')}</option>
          {FUEL_TYPES.map((f) => <option key={f.value} value={f.value}>{t(f.label)}</option>)}
        </select>
      </DvField>
      <DvField label="Unit" icon={Gauge} hint={!form.fuelType ? 'Choose the fuel type first.' : form.fuelType === 'OTHER' ? '' : 'Set by the fuel type.'}>
        <select className="dv-input" value={form.unit} disabled={!form.fuelType} onChange={(e) => set('unit', e.target.value)}>
          {!form.fuelType && <option value="">{t('Litre or m³')}</option>}
          {Object.entries(FUEL_UNITS).filter(([v]) => form.fuelType === 'OTHER' || v === FUEL_TYPES.find((f) => f.value === form.fuelType)?.unit)
            .map(([v, u]) => <option key={v} value={v}>{t(u.label)}</option>)}
        </select>
      </DvField>
      <DvField label="Quantity" icon={Hash} error={errors.quantity} hint={unitShort ? t('In {unit}', { unit: unitShort }) : ''}>
        <input className="dv-input" type="number" inputMode="decimal" min="0.01" max="2000" step="0.01" placeholder={t('e.g. 40')} value={form.quantity} onChange={(e) => set('quantity', e.target.value)} />
      </DvField>
      <DvField label="Price per unit (৳)" icon={Banknote} error={errors.unitPrice}>
        <input className="dv-input" type="number" inputMode="decimal" min="0.01" step="0.01" placeholder={t('e.g. 105')} value={form.unitPrice} onChange={(e) => set('unitPrice', e.target.value)} />
      </DvField>
      <div className="fin-total wide" aria-live="polite">
        <span>{t('Total fuel cost')}</span>
        <b>{total == null ? '—' : taka(total)}</b>
        {total != null && <small>{t('{q} {unit} × ৳{p}', { q: form.quantity, unit: unitShort, p: form.unitPrice })}</small>}
      </div>
      <DvField label="Purchase date and time" icon={CalendarDays} error={errors.purchasedAt}>
        <input className={`dv-input${form.purchasedAt ? '' : ' is-empty'}`} type="datetime-local" max={dhakaNowLocal()} value={form.purchasedAt} onChange={(e) => set('purchasedAt', e.target.value)} />
      </DvField>
      <DvField label="Fuel station" icon={MapPin} error={errors.stationName}>
        <input className="dv-input" maxLength={120} placeholder={t('e.g. Meghna Filling Station, Jatrabari')} value={form.stationName} onChange={(e) => set('stationName', e.target.value)} />
      </DvField>
      <DvField label="Notes" optional wide hint={`${form.notes.length} / 250`}>
        <textarea className="dv-input dv-textarea fin-textarea" rows={4} maxLength={250} placeholder={t('e.g. Full tank before the Chattogram trip')} value={form.notes} onChange={(e) => set('notes', e.target.value)} />
      </DvField>
      <ReceiptField value={receipt} onChange={setReceipt} record={record} removed={removed} setRemoved={setRemoved} onView={() => onViewReceipt?.('fuel', record)} />
      {problem && <p className="dv-alert danger wide" role="alert"><CircleAlert size={16} /> {problem}</p>}
      <div className="wide fin-actions-bar"><Actions busy={busy} onClose={onClose} saved={Boolean(record)} /></div>
    </form>
    {dialog}
  </DvModal>
}

// ---- Operating (trip) expense ----

export function ExpenseForm({ record, buses, token, notify, onSaved, onClose, onViewReceipt, defaultBusId = '', defaultTripId = '' }) {
  const [form, setForm] = useState(() => record ? {
    busId: record.busId, tripId: record.tripId || '', category: record.category, amount: String(record.amount), spentOn: record.spentOn, description: record.description || '',
  } : { busId: defaultBusId, tripId: defaultTripId, category: '', amount: '', spentOn: '', description: '' })
  const [receipt, setReceipt] = useState()
  const [removed, setRemoved] = useState(false)
  const [errors, setErrors] = useState({})
  const set = (k, v) => { setForm((f) => ({ ...f, [k]: v })); setErrors((e) => ({ ...e, [k]: '' })) }
  const { busy, problem, send, dialog } = useSubmit({ kind: 'expenses', record, token, onSaved, notify })

  const submit = (event) => {
    event.preventDefault()
    const found = amountProblems(form, 'spentOn')
    if (form.spentOn > dhakaToday()) found.spentOn = t('The date cannot be in the future.')
    setErrors(found)
    if (Object.keys(found).length) return
    send({ ...form, tripId: form.tripId || null, amount: Number(form.amount), receipt: receipt?.data, removeReceipt: removed })
  }

  return <DvModal title={record ? t('Edit expense') : t('Add trip expense')} subtitle={t('Crew, toll, repairs and other running costs.')} onClose={onClose} wide>
    <form className="dv-grid fin-form" onSubmit={submit} noValidate>
      <BusAndTrip form={form} set={set} errors={errors} buses={buses} token={token} />
      <DvField label="Category" icon={Tags} error={errors.category}>
        <select className={`dv-input${form.category ? '' : ' is-empty'}`} value={form.category} onChange={(e) => set('category', e.target.value)}>
          <option value="" disabled>{t('Choose a category…')}</option>
          {EXPENSE_CATEGORIES.map((c) => <option key={c.value} value={c.value}>{t(c.label)}</option>)}
        </select>
      </DvField>
      <DvField label="Amount (৳)" icon={Banknote} error={errors.amount}>
        <input className="dv-input" type="number" inputMode="decimal" min="0.01" step="0.01" placeholder={t('e.g. 450')} value={form.amount} onChange={(e) => set('amount', e.target.value)} />
      </DvField>
      <DvField label="Date" icon={CalendarDays} error={errors.spentOn}>
        <input className={`dv-input${form.spentOn ? '' : ' is-empty'}`} type="date" max={dhakaToday()} value={form.spentOn} onChange={(e) => set('spentOn', e.target.value)} />
      </DvField>
      <p className="fin-note"><Fuel size={14} aria-hidden="true" /> {t('Fuel is recorded under Fuel expenses (you can link it to a trip there), so it is never counted twice.')}</p>
      <DvField label="Description" optional={form.category !== 'OTHER'} wide error={errors.description} hint={`${form.description.length} / 250`}>
        <textarea className="dv-input dv-textarea fin-textarea" rows={4} maxLength={250} placeholder={t('e.g. Meghna–Gumti bridge toll')} value={form.description} onChange={(e) => set('description', e.target.value)} />
      </DvField>
      <ReceiptField value={receipt} onChange={setReceipt} record={record} removed={removed} setRemoved={setRemoved} onView={() => onViewReceipt?.('expenses', record)} />
      {problem && <p className="dv-alert danger wide" role="alert"><CircleAlert size={16} /> {problem}</p>}
      <div className="wide fin-actions-bar"><Actions busy={busy} onClose={onClose} saved={Boolean(record)} /></div>
    </form>
    {dialog}
  </DvModal>
}

// ---- Manual revenue ----

export function RevenueForm({ record, buses, token, notify, onSaved, onClose, defaultBusId = '' }) {
  const [form, setForm] = useState(() => record ? {
    busId: record.busId, tripId: record.tripId || '', source: record.source, amount: String(record.amount), receivedOn: record.receivedOn, description: record.description || '',
  } : { busId: defaultBusId, tripId: '', source: '', amount: '', receivedOn: '', description: '' })
  const [errors, setErrors] = useState({})
  const set = (k, v) => { setForm((f) => ({ ...f, [k]: v })); setErrors((e) => ({ ...e, [k]: '' })) }
  const { busy, problem, send, dialog } = useSubmit({ kind: 'revenue', record, token, onSaved, notify })

  const submit = (event) => {
    event.preventDefault()
    const found = amountProblems(form, 'receivedOn')
    if (form.receivedOn > dhakaToday()) found.receivedOn = t('The date cannot be in the future.')
    setErrors(found)
    if (Object.keys(found).length) return
    send({ ...form, tripId: form.tripId || null, amount: Number(form.amount) })
  }

  return <DvModal title={record ? t('Edit revenue') : t('Add revenue')} subtitle={t('Money received outside the app, such as cash fares or a contract.')} onClose={onClose} wide>
    <form className="dv-grid fin-form" onSubmit={submit} noValidate>
      <BusAndTrip form={form} set={set} errors={errors} buses={buses} token={token} />
      <DvField label="Source" icon={Wallet} error={errors.source}>
        <select className={`dv-input${form.source ? '' : ' is-empty'}`} value={form.source} onChange={(e) => set('source', e.target.value)}>
          <option value="" disabled>{t('Choose where the money came from…')}</option>
          {REVENUE_SOURCES.map((s) => <option key={s.value} value={s.value}>{t(s.label)}</option>)}
        </select>
      </DvField>
      <DvField label="Amount (৳)" icon={Banknote} error={errors.amount}>
        <input className="dv-input" type="number" inputMode="decimal" min="0.01" step="0.01" placeholder={t('e.g. 8500')} value={form.amount} onChange={(e) => set('amount', e.target.value)} />
      </DvField>
      <DvField label="Date received" icon={CalendarDays} error={errors.receivedOn}>
        <input className={`dv-input${form.receivedOn ? '' : ' is-empty'}`} type="date" max={dhakaToday()} value={form.receivedOn} onChange={(e) => set('receivedOn', e.target.value)} />
      </DvField>
      <p className="fin-note"><Wallet size={14} aria-hidden="true" /> {t('Paid app bookings are added automatically. Enter only money that did not come through the app.')}</p>
      <DvField label="Description" optional wide hint={`${form.description.length} / 250`}>
        <textarea className="dv-input dv-textarea fin-textarea" rows={4} maxLength={250} placeholder={t('e.g. Cash handed over by the conductor')} value={form.description} onChange={(e) => set('description', e.target.value)} />
      </DvField>
      {problem && <p className="dv-alert danger wide" role="alert"><CircleAlert size={16} /> {problem}</p>}
      <div className="wide fin-actions-bar"><Actions busy={busy} onClose={onClose} saved={Boolean(record)} /></div>
    </form>
    {dialog}
  </DvModal>
}
