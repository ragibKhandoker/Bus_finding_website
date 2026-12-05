import React, { useCallback, useEffect, useRef, useState } from 'react'
import {
  ArrowLeft, Armchair, BusFront, CalendarDays, ChevronLeft, ChevronRight, CircleAlert, CircleCheck, CirclePause, Eye, FileImage, FileText, Hash, ImageOff, Loader2,
  Camera, Lock, Pencil, Plus, RefreshCw, Save, Search, Snowflake, Trash2, X, ZoomIn,
} from 'lucide-react'
import { formatNumber, t } from '../../models/i18n'
import { dayTime } from '../../models/driver'
import {
  BUS_DOCUMENTS, BUS_STATUSES, BUS_STATUS_LABELS, BUS_TYPES, FIRST_YEAR, MAX_CAPACITY, MAX_DESCRIPTION, busProblems, busToForm, emptyBus, ownerBusApi, toBusBody,
} from '../../models/ownerBus'
import { SignInPrompt } from '../components/common'
import { DvField, SectionCard } from '../components/driver/DriverFormSections'
import { DocumentUploadField } from '../components/driver/DocumentUploadField'
import { ConfirmDialog, DocumentPreviewModal, usePrivateImage } from '../components/driver/DriverModals'
import { OwnerBusDriverSection } from '../components/FleetDriverLink'

// A bus owner's bus management: My buses, add, edit, details and delete. Only for verified bus owners; the server
// decides that for every request, and only ever returns the signed-in owner's own buses.

function OwnerOnly({ signedIn, user, openAuth, navigate, children }) {
  if (!signedIn) return <div className="page inner-page dv-page"><SignInPrompt openAuth={openAuth} message={t('Sign in with your bus owner account to manage your buses.')} /></div>
  if (user?.role !== 'bus_owner') {
    return <div className="page inner-page dv-page"><div className="dv-panel dv-empty"><span><BusFront size={24} /></span><b>{t('This page is for bus owners')}</b>
      <small>{t('Register as a bus owner to apply for a bus owner account.')}</small>
      <button type="button" className="button button-green" onClick={() => navigate('Register')}>{t('Choose account type')}</button></div></div>
  }
  return <div className="page inner-page dv-page">{children}</div>
}

// What went wrong while loading. 403: the organisation is not verified yet, so point to its status.
function LoadProblem({ error, onRetry, navigate }) {
  if (error.status === 403) {
    return <div className="dv-panel dv-empty"><span><Lock size={24} /></span><b>{t('Your organisation is not verified yet')}</b>
      <small>{t('You can add and manage buses once an administrator approves your organisation.')}</small>
      <button type="button" className="button button-green" onClick={() => navigate('Bus owner status')}>{t('See verification status')}</button></div>
  }
  if (error.status === 404) {
    return <div className="dv-panel dv-empty"><span><BusFront size={24} /></span><b>{t('Bus not found')}</b><small>{t('It may have been deleted, or it is not one of your buses.')}</small>
      <button type="button" className="button button-green" onClick={() => navigate('Owner buses')}>{t('Back to my buses')}</button></div>
  }
  return <div className="dv-alert danger" role="alert"><CircleAlert size={18} /><span>{t(error.message || 'Could not load your buses.')}</span>
    <button type="button" className="dv-chip" onClick={onRetry}><RefreshCw size={13} /> {t('Try again')}</button></div>
}

const BackToBuses = ({ navigate }) => <button type="button" className="dv-back dark" onClick={() => navigate('Owner buses')}><ArrowLeft size={15} /> {t('My buses')}</button>

function BusStatusBadge({ status }) {
  const active = status === 'ACTIVE'
  const Icon = active ? CircleCheck : CirclePause
  return <span className={`dv-badge ${active ? 'is-approved' : 'bo-inactive'}`}><Icon size={13} aria-hidden="true" /> {t(BUS_STATUS_LABELS[status] || status)}</span>
}

// The photo is private, so it is fetched with the owner's sign-in.
function BusPhoto({ bus, token }) {
  const image = usePrivateImage(bus.imageUrl, token)
  return <span className="bo-bus-photo">
    {image.status === 'ready' ? <img src={image.src} alt={t('Photo of {bus}', { bus: bus.registrationNumber })} />
      : image.status === 'loading' ? <Loader2 size={20} className="dv-spin" aria-label={t('Loading…')} />
        : <span className="bo-bus-nophoto"><ImageOff size={24} aria-hidden="true" /><small>{t('Photo unavailable. Edit the bus to upload it again.')}</small></span>}
  </span>
}

function DeleteBusDialog({ bus, token, notify, onDeleted, onClose }) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const go = async () => {
    setBusy(true); setError('')
    try {
      await ownerBusApi.remove(bus.id, token)
      notify(t('{bus} was deleted.', { bus: bus.registrationNumber }))
      onDeleted()
    } catch (e) { setError(t(e.message)); setBusy(false) }
  }
  return <ConfirmDialog title={t('Delete this bus?')} tone="danger" busy={busy} confirmLabel={t('Yes, delete')} onConfirm={go} onClose={onClose}
    message={t('{bus} ({model}) will be removed from your buses.', { bus: bus.registrationNumber, model: bus.model })}>
    {error && <p className="dv-alert danger" role="alert"><CircleAlert size={16} /> {error}</p>}
  </ConfirmDialog>
}

// ---- My buses ----

export function OwnerBusesPage(props) {
  return <OwnerOnly {...props}><BusList {...props} /></OwnerOnly>
}

function BusList({ token, navigate, notify }) {
  const [typed, setTyped] = useState('')
  const [filters, setFilters] = useState({ search: '', status: '', page: 1 })
  const [list, setList] = useState({ loading: true, rows: [], total: 0, totalPages: 0, stats: null, error: null })
  const [deleting, setDeleting] = useState(null)
  const latest = useRef(0)

  // The search runs a moment after typing stops.
  useEffect(() => {
    const id = window.setTimeout(() => setFilters((f) => (f.search === typed.trim() ? f : { ...f, search: typed.trim(), page: 1 })), 300)
    return () => window.clearTimeout(id)
  }, [typed])
  const load = useCallback(async () => {
    const request = ++latest.current
    setList((l) => ({ ...l, loading: true, error: null }))
    try {
      const res = await ownerBusApi.list(filters, token)
      if (request !== latest.current) return
      // The last bus on the last page was deleted: show the page before it.
      if (!res.data.length && res.total && filters.page > 1) { setFilters((f) => ({ ...f, page: Math.max(1, res.totalPages) })); return }
      setList({ loading: false, rows: res.data, total: res.total, totalPages: res.totalPages, stats: res.stats, error: null })
    } catch (error) { if (request === latest.current) setList((l) => ({ ...l, loading: false, error })) }
  }, [filters, token])
  useEffect(() => { load(); return () => { latest.current += 1 } }, [load])

  const closeDelete = useCallback(() => setDeleting(null), [])
  const add = <button type="button" className="button button-green" onClick={() => navigate('Owner bus new')}><Plus size={16} /> {t('Add new bus')}</button>
  if (list.error?.status === 403) return <LoadProblem error={list.error} navigate={navigate} />
  const filtered = Boolean(filters.search || filters.status)

  return <>
    <header className="bo-buses-head">
      <span className="dv-big-icon"><BusFront size={26} /></span>
      <div><small>{t('Bus owner')}</small><h1>{t('My buses')}</h1><p>{t('Add your buses and keep their details and documents up to date.')}</p></div>
      {add}
    </header>
    {list.stats && <dl className="bo-bus-stats">
      {[['All buses', list.stats.total], ['Active', list.stats.active], ['Inactive', list.stats.inactive]].map(([label, n]) => <div key={label}><dt>{t(label)}</dt><dd>{n}</dd></div>)}
    </dl>}

    <section className="dv-panel" aria-label={t('My buses')}>
      <div className="dv-toolbar">
        <label className="dv-search"><Search size={17} aria-hidden="true" />
          <input type="search" value={typed} onChange={(e) => setTyped(e.target.value)} placeholder={t('Search by registration number')} aria-label={t('Search by registration number')} maxLength={60} /></label>
        <label className="dv-filter"><span>{t('Status')}</span>
          <select className="dv-input" value={filters.status} onChange={(e) => setFilters((f) => ({ ...f, status: e.target.value, page: 1 }))}>
            <option value="">{t('All statuses')}</option>
            {BUS_STATUSES.map((s) => <option key={s} value={s}>{t(BUS_STATUS_LABELS[s])}</option>)}
          </select></label>
      </div>
      {list.error ? <LoadProblem error={list.error} onRetry={load} navigate={navigate} />
        : list.loading && !list.rows.length ? <div className="dv-center" role="status"><Loader2 size={20} className="dv-spin" /> {t('Loading your buses…')}</div>
          : !list.rows.length ? <div className="dv-empty"><span><BusFront size={24} /></span>
            <b>{filtered ? t('No buses match') : t('No buses yet')}</b>
            <small>{filtered ? t('Try a different registration number or status.') : t('Add your first bus with its photo and registration certificate.')}</small>
            {filtered ? <button type="button" className="button button-outline" onClick={() => { setTyped(''); setFilters({ search: '', status: '', page: 1 }) }}><X size={15} /> {t('Clear filters')}</button> : add}</div>
            : <>
              <p className="dv-count" aria-live="polite">{t('{n} buses', { n: list.total })}</p>
              <ul className={`bo-bus-grid${list.loading ? ' is-loading' : ''}`}>
                {list.rows.map((bus) => <li key={bus.id} className="bo-bus-card">
                  <BusPhoto bus={bus} token={token} />
                  <BusStatusBadge status={bus.status} />
                  <div className="bo-bus-body">
                    <h2>{bus.registrationNumber}</h2>
                    <p>{bus.model}</p>
                    <ul className="bo-bus-facts">
                      <li><Armchair size={14} aria-hidden="true" /> {t('{n} seats', { n: bus.capacity })}</li>
                      <li><Snowflake size={14} aria-hidden="true" /> {t(bus.busType)}</li>
                      {bus.manufacturingYear && <li><CalendarDays size={14} aria-hidden="true" /> {bus.manufacturingYear}</li>}
                    </ul>
                    <div className="bo-bus-actions">
                      <button type="button" className="button button-green button-small" aria-label={t('View details for {name}', { name: bus.registrationNumber })} onClick={() => navigate('Owner bus', { route: bus.id })}><Eye size={14} /> {t('View details')}</button>
                      <button type="button" className="dv-icon-button" title={t('Edit')} aria-label={t('Edit {bus}', { bus: bus.registrationNumber })} onClick={() => navigate('Owner bus edit', { route: bus.id })}><Pencil size={16} /></button>
                      <button type="button" className="dv-icon-button bo-delete" title={t('Delete')} aria-label={t('Delete {bus}', { bus: bus.registrationNumber })} onClick={() => setDeleting(bus)}><Trash2 size={16} /></button>
                    </div>
                  </div>
                </li>)}
              </ul>
              {list.totalPages > 1 && <nav className="dv-pager" aria-label={t('Pages')}>
                <button type="button" className="dv-chip" disabled={filters.page <= 1} onClick={() => setFilters((f) => ({ ...f, page: f.page - 1 }))}><ChevronLeft size={14} /> {t('Previous')}</button>
                <span>{t('Page {p} of {n}', { p: filters.page, n: list.totalPages })}</span>
                <button type="button" className="dv-chip" disabled={filters.page >= list.totalPages} onClick={() => setFilters((f) => ({ ...f, page: f.page + 1 }))}>{t('Next')} <ChevronRight size={14} /></button>
              </nav>}
            </>}
    </section>
    {deleting && <DeleteBusDialog bus={deleting} token={token} notify={notify} onClose={closeDelete} onDeleted={() => { setDeleting(null); load() }} />}
  </>
}

// One of the owner's buses, by id.
function useBus(id, token) {
  const [state, setState] = useState({ status: 'loading' })
  const load = useCallback(async () => {
    setState({ status: 'loading' })
    try { setState({ status: 'ready', bus: (await ownerBusApi.get(id, token)).data }) } catch (error) { setState({ status: 'error', error }) }
  }, [id, token])
  useEffect(() => { load() }, [load])
  return [state, load]
}

const LoadingBus = () => <div className="dv-panel dv-center" role="status"><Loader2 size={20} className="dv-spin" /> {t('Loading the bus…')}</div>

// ---- Bus details ----

export function OwnerBusDetailsPage(props) {
  return <OwnerOnly {...props}><BusDetails {...props} /></OwnerOnly>
}

function BusDetails({ busId, token, navigate, notify }) {
  const [state, load] = useBus(busId, token)
  const [preview, setPreview] = useState(null)
  const [deleting, setDeleting] = useState(false)
  const closePreview = useCallback(() => setPreview(null), [])
  const closeDelete = useCallback(() => setDeleting(false), [])
  if (state.status === 'loading') return <LoadingBus />
  if (state.status === 'error') return <LoadProblem error={state.error} onRetry={load} navigate={navigate} />
  const bus = state.bus
  return <>
    <BackToBuses navigate={navigate} />
    <section className="dv-panel bo-bus-details">
      <BusPhoto bus={bus} token={token} />
      <div className="bo-bus-summary">
        <BusStatusBadge status={bus.status} />
        <h1>{bus.registrationNumber}</h1>
        <p>{bus.model}</p>
        <dl className="dv-facts">
          <div><dt><Armchair size={14} aria-hidden="true" /> {t('Capacity')}</dt><dd>{t('{n} seats', { n: bus.capacity })}</dd></div>
          <div><dt><Snowflake size={14} aria-hidden="true" /> {t('Bus type')}</dt><dd>{t(bus.busType)}</dd></div>
          <div><dt><CalendarDays size={14} aria-hidden="true" /> {t('Manufacturing year')}</dt><dd>{bus.manufacturingYear || '—'}</dd></div>
          <div><dt>{t('Added on')}</dt><dd>{dayTime(bus.createdAt)}</dd></div>
          <div><dt>{t('Last updated')}</dt><dd>{dayTime(bus.updatedAt)}</dd></div>
        </dl>
        <div className="dv-row">
          <button type="button" className="button button-green" onClick={() => navigate('Owner bus edit', { route: bus.id })}><Pencil size={15} /> {t('Edit bus')}</button>
          <button type="button" className="button dv-button-danger" onClick={() => setDeleting(true)}><Trash2 size={15} /> {t('Delete')}</button>
        </div>
      </div>
    </section>
    <OwnerBusDriverSection busId={bus.id} token={token} notify={notify} navigate={navigate} />
    {bus.description && <section className="dv-panel"><h3><FileText size={17} /> {t('Description')}</h3><p className="bo-bus-text">{bus.description}</p></section>}
    <section className="dv-panel"><h3><FileImage size={17} /> {t('Documents')}</h3>
      <div className="dv-doc-grid">{BUS_DOCUMENTS.map(({ type, label }) => {
        const doc = bus.documents.find((d) => d.type === type)
        return <BusDocument key={type} doc={doc} label={label} token={token} onOpen={() => setPreview({ doc, label })} />
      })}</div>
      <p className="dv-small"><Lock size={14} /> {t('Documents are private. Only you can open them, while signed in.')}</p>
    </section>
    {preview && <DocumentPreviewModal document={preview.doc} label={preview.label} subtitle="Private document · visible to you only" token={token} onClose={closePreview} />}
    {deleting && <DeleteBusDialog bus={bus} token={token} notify={notify} onClose={closeDelete} onDeleted={() => navigate('Owner buses', { replace: true })} />}
  </>
}

function BusDocument({ doc, label, token, onOpen }) {
  const image = usePrivateImage(doc?.url, token)
  if (!doc) return <div className="dv-doc missing"><span className="dv-doc-thumb"><FileImage size={22} /></span><b>{t(label)}</b><small>{t('Not uploaded')}</small></div>
  return <button type="button" className="dv-doc" onClick={onOpen} aria-label={t('Open {doc}', { doc: t(label) })}>
    <span className="dv-doc-thumb">{image.status === 'ready' ? <img src={image.src} alt="" /> : image.status === 'error' ? <CircleAlert size={20} /> : <Loader2 size={18} className="dv-spin" />}
      <i><ZoomIn size={16} /></i></span>
    <b>{t(label)}</b><small>{image.status === 'error' ? t('File unavailable. Upload it again.') : dayTime(doc.uploadedAt)}</small>
  </button>
}

// ---- Add and edit ----

export function OwnerBusFormPage(props) {
  return <OwnerOnly {...props}>{props.busId ? <EditBus {...props} /> : <BusForm {...props} />}</OwnerOnly>
}

function EditBus(props) {
  const [state, load] = useBus(props.busId, props.token)
  if (state.status === 'loading') return <LoadingBus />
  if (state.status === 'error') return <LoadProblem error={state.error} onRetry={load} navigate={props.navigate} />
  return <BusForm {...props} saved={state.bus} />
}

// Shown beside the photo picker.
const PHOTO_TIPS = [
  'Take it in daylight, from the front corner, so the front and one side show',
  'Fit the whole bus in the frame',
  'Keep the number plate readable',
  'Hold the phone sideways (landscape)',
]

function BusForm({ saved = null, token, navigate, notify }) {
  const [form, setForm] = useState(() => (saved ? busToForm(saved) : emptyBus()))
  const [errors, setErrors] = useState({})
  const [problem, setProblem] = useState(null)
  const [busy, setBusy] = useState(false)
  const box = useRef(null)
  const set = (key, value) => { setForm((f) => ({ ...f, [key]: value })); setErrors((e) => ({ ...e, [key]: '' })) }
  const bind = (key) => ({ value: form[key], onChange: (e) => set(key, e.target.value) })
  const setDocument = (type, value) => { setForm((f) => ({ ...f, documents: { ...f.documents, [type]: value } })); setErrors((e) => ({ ...e, [type]: '' })) }
  const toggleRemoved = (type) => setForm((f) => ({ ...f, removedDocuments: f.removedDocuments.includes(type) ? f.removedDocuments.filter((d) => d !== type) : [...f.removedDocuments, type] }))
  const cancel = () => (saved ? navigate('Owner bus', { route: saved.id }) : navigate('Owner buses'))

  // After a refused submit, take the owner to the first field that needs attention.
  useEffect(() => { if (problem) box.current?.querySelector('[aria-invalid="true"]')?.focus() }, [problem])

  const submit = async (event) => {
    event.preventDefault()
    if (busy) return
    const found = busProblems(form, saved)
    setErrors(found)
    if (Object.keys(found).length) { setProblem({ message: t('Please correct the marked fields.') }); return }
    setBusy(true); setProblem(null)
    try {
      const body = toBusBody(form)
      const res = saved ? await ownerBusApi.update(saved.id, body, token) : await ownerBusApi.add(body, token)
      notify(t(saved ? '{bus} was updated.' : '{bus} was added to your buses.', { bus: res.data.registrationNumber }))
      navigate('Owner bus', { route: res.data.id, replace: true })
    } catch (e) {
      if (e.status === 409) setErrors({ registrationNumber: t(e.message) })
      setProblem({ message: t(e.message) })
      setBusy(false)
    }
  }

  return <>
    <BackToBuses navigate={navigate} />
    <header className="bo-buses-head">
      <span className="dv-big-icon"><BusFront size={26} /></span>
      <div><small>{t('Bus owner')}</small><h1>{saved ? t('Edit bus') : t('Add new bus')}</h1>
        <p>{saved ? t('Change what you need. Photos and documents you do not replace stay as they are.') : t('The bus is added to your own organisation.')}</p></div>
    </header>
    <form ref={box} className="dv-form bo-form" onSubmit={submit} noValidate>
      <SectionCard number="A" icon={BusFront} title="Bus information" text="As on the number plate and the registration certificate.">
        <DvField label="Bus registration number" icon={Hash} error={errors.registrationNumber}>
          <input className="dv-input" autoComplete="off" maxLength={40} placeholder={t('e.g. Dhaka Metro-Ba 11-1234')} {...bind('registrationNumber')} /></DvField>
        <DvField label="Bus model" icon={BusFront} error={errors.model}><input className="dv-input" maxLength={100} placeholder={t('e.g. Hino AK1J')} {...bind('model')} /></DvField>
        <DvField label="Capacity (total seats)" icon={Armchair} error={errors.capacity}>
          <input className="dv-input" type="number" inputMode="numeric" min="1" max={MAX_CAPACITY} step="1" placeholder={t('e.g. 40')} {...bind('capacity')} /></DvField>
        <DvField label="Bus type" icon={Snowflake} error={errors.busType}>
          <select className="dv-input" {...bind('busType')}><option value="">{t('Choose…')}</option>{BUS_TYPES.map((v) => <option key={v} value={v}>{t(v)}</option>)}</select></DvField>
        <DvField label="Status" icon={CircleCheck}>
          <select className="dv-input" {...bind('status')}>{BUS_STATUSES.map((v) => <option key={v} value={v}>{t(BUS_STATUS_LABELS[v])}</option>)}</select></DvField>
        <DvField label="Manufacturing year" icon={CalendarDays} error={errors.manufacturingYear} optional>
          <input className="dv-input" type="number" inputMode="numeric" min={FIRST_YEAR} step="1" placeholder={t('e.g. 2020')} {...bind('manufacturingYear')} /></DvField>
        <DvField label="Description" optional wide hint={`${formatNumber(form.description.length)} / ${formatNumber(MAX_DESCRIPTION)}`}><textarea className="dv-input dv-textarea dv-textarea-short" maxLength={MAX_DESCRIPTION} placeholder={t('Anything worth noting about this bus')} {...bind('description')} /></DvField>
      </SectionCard>

      <SectionCard number="B" icon={FileImage} title="Bus photo" text="A clear photo of the whole bus.">
        <div className="bo-photo">
          <div className="bo-photo-pick">
            {saved && <div className="bo-current"><b>{t('Current photo')}</b><BusPhoto bus={saved} token={token} /></div>}
            <DocumentUploadField label={saved ? 'Replace the photo' : 'Photo of the bus'} required={!saved} value={form.image} onChange={(v) => set('image', v)} error={errors.image} />
          </div>
          <aside className="bo-photo-tips" aria-label={t('Tips for a good photo')}>
            <b><Camera size={16} aria-hidden="true" /> {t('Tips for a good photo')}</b>
            <ul>{PHOTO_TIPS.map((tip) => <li key={tip}><CircleCheck size={15} aria-hidden="true" /> {t(tip)}</li>)}</ul>
            <small>{t('Passengers see this photo on your bus page, so a clear one helps them recognise the bus.')}</small>
          </aside>
        </div>
      </SectionCard>

      <SectionCard number="C" icon={FileText} title="Documents" text="Photos or scans. They are private: only you can open them.">
        {BUS_DOCUMENTS.map(({ type, label, hint, required }) => {
          const stored = saved?.documents.find((d) => d.type === type)
          const removed = form.removedDocuments.includes(type)
          return <div key={type} className="bo-doc-field">
            <DocumentUploadField compact label={label} hint={hint} required={Boolean(required) && !stored} value={form.documents[type]} onChange={(v) => setDocument(type, v)} error={errors[type]} />
            {stored && !form.documents[type] && <p className={`bo-stored${removed ? ' is-removed' : ''}`}>
              <FileText size={14} aria-hidden="true" /> <span>{removed ? t('Will be removed when you save') : t('Uploaded {date}. Choose a file to replace it.', { date: dayTime(stored.uploadedAt) })}</span>
              {!required && <button type="button" className={`dv-chip${removed ? '' : ' danger'}`} aria-label={`${removed ? t('Keep') : t('Remove')} · ${t(label)}`} onClick={() => toggleRemoved(type)}>{removed ? t('Keep') : t('Remove')}</button>}
            </p>}
          </div>
        })}
      </SectionCard>

      {problem && <div className="dv-alert danger" role="alert"><CircleAlert size={18} /><span>{problem.message}</span></div>}
      <div className="dv-actions">
        <button type="button" className="button button-outline" onClick={cancel} disabled={busy}>{t('Cancel')}</button>
        <button type="submit" className="button button-green" disabled={busy}>{busy ? <><Loader2 size={16} className="dv-spin" /> {t('Saving…')}</> : saved ? <><Save size={16} /> {t('Save changes')}</> : <><Plus size={16} /> {t('Add bus')}</>}</button>
      </div>
    </form>
  </>
}
