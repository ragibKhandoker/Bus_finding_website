import React, { useCallback, useEffect, useState } from 'react'
import {
  ArrowLeft, ArrowRight, BadgeCheck, Building2, ChevronLeft, ChevronRight, CircleAlert, CircleX, Clock3, FileImage, History, IdCard, Inbox, Loader2, Lock,
  RefreshCw, Search, ShieldCheck, UserCheck, XCircle, ZoomIn,
} from 'lucide-react'
import { formatNumber, t } from '../../models/i18n'
import { dayTime } from '../../models/driver'
import { OWNER_DOCUMENTS, OWNER_STATUSES, OWNER_STATUS_LABELS, adminBusOwnerApi } from '../../models/busOwner'
import { ConfirmDialog, DocumentPreviewModal, DvModal, usePrivateImage } from '../components/driver/DriverModals'
import { SignInPrompt } from '../components/common'
import { ADMIN_ALERT_EVENT } from '../../controllers/useAdminAlerts'
import { OwnerStatusBadge } from './BusOwnerStatusPage'

const PAGE_SIZE = 10

function AdminOnly({ signedIn, isAdmin, openAuth, children }) {
  if (!signedIn) return <div className="page inner-page dv-page"><SignInPrompt openAuth={openAuth} message={t('Sign in with an admin account to review bus owner applications.')} /></div>
  if (!isAdmin) return <div className="page inner-page dv-page"><div className="dv-panel dv-empty"><span><Lock size={22} /></span><b>{t('Admins only')}</b><small>{t('Your account does not have access to this page.')}</small></div></div>
  return children
}

// /admin/bus-owner-verification: every bus owner application with counts, search, a status filter and pages.
export function AdminBusOwnerVerificationPage({ token, signedIn, isAdmin, openAuth, navigate }) {
  const [stats, setStats] = useState(null)
  const [filters, setFilters] = useState({ search: '', status: '', page: 1 })
  const [list, setList] = useState({ rows: [], total: 0, totalPages: 1, loading: true, error: '' })
  const [typed, setTyped] = useState('')

  const loadStats = useCallback(() => adminBusOwnerApi.stats(token).then((res) => setStats(res.data)).catch(() => {}), [token])
  const loadList = useCallback(async (f) => {
    setList((l) => ({ ...l, loading: true, error: '' }))
    try {
      const res = await adminBusOwnerApi.list({ ...f, pageSize: PAGE_SIZE }, token)
      setList({ rows: res.data, total: res.total, totalPages: Math.max(1, res.totalPages), loading: false, error: '' })
    } catch (e) { setList({ rows: [], total: 0, totalPages: 1, loading: false, error: t(e.message || 'Could not load applications.') }) }
  }, [token])

  useEffect(() => { if (isAdmin) loadStats() }, [isAdmin, loadStats])
  useEffect(() => { if (isAdmin) loadList(filters) }, [isAdmin, filters, loadList])
  useEffect(() => {
    const timer = window.setTimeout(() => setFilters((f) => (f.search === typed.trim() ? f : { ...f, search: typed.trim(), page: 1 })), 300)
    return () => window.clearTimeout(timer)
  }, [typed])
  useEffect(() => {
    const refresh = () => { loadStats(); loadList(filters) }
    window.addEventListener(ADMIN_ALERT_EVENT, refresh)
    return () => window.removeEventListener(ADMIN_ALERT_EVENT, refresh)
  }, [filters, loadStats, loadList])

  const change = (patch) => setFilters((f) => ({ ...f, ...patch, page: patch.page ?? 1 }))
  const n = (v) => (stats ? formatNumber(v || 0) : '–')
  const cards = [
    { key: '', icon: Building2, label: 'All bus owner applications', value: n(stats?.total), tone: 'neutral' },
    { key: 'PENDING', icon: Clock3, label: 'Pending', value: n(stats?.pending), tone: stats?.pending ? 'amber' : 'neutral' },
    { key: 'APPROVED', icon: BadgeCheck, label: 'Approved', value: n(stats?.approved), tone: 'green' },
    { key: 'REJECTED', icon: CircleX, label: 'Rejected', value: n(stats?.rejected), tone: 'red' },
  ]

  return <AdminOnly signedIn={signedIn} isAdmin={isAdmin} openAuth={openAuth}><div className="page inner-page dv-page dv-admin">
    <section className="dv-hero">
      <div>
        <button type="button" className="dv-back" onClick={() => navigate('Admin')}><ArrowLeft size={15} /> {t('Admin panel')}</button>
        <span className="dv-eyebrow"><ShieldCheck size={14} /> {t('ADMIN · BUS OWNERS')}</span>
        <h1>{t('Bus owner verification.')}</h1>
        <p>{t('Review bus owner and transport company registrations, check their documents, and approve or reject them.')}</p>
      </div>
      <div className="dv-hero-side">
        <button type="button" className="button adm-ghost" onClick={() => { loadStats(); loadList(filters) }}><RefreshCw size={15} /> {t('Refresh')}</button>
      </div>
    </section>

    <div className="dv-stats bo-stats">
      {cards.map(({ key, icon: Icon, label, value, tone }) => <button key={label} type="button" className={`dv-stat tone-${tone}${filters.status === key ? ' current' : ''}`}
        onClick={() => change({ status: key })} aria-pressed={filters.status === key}>
        <span className="dv-stat-icon"><Icon size={19} /></span>
        <span><small>{t(label)}</small><b>{value}</b></span>
      </button>)}
    </div>

    <section className="dv-panel">
      <div className="dv-toolbar">
        <label className="dv-search"><Search size={16} aria-hidden="true" /><span className="sr-only">{t('Search')}</span>
          <input value={typed} onChange={(e) => setTyped(e.target.value)} placeholder={t('Search by organisation, representative or email')} /></label>
        <label className="dv-filter"><span>{t('Status')}</span>
          <select className="dv-input" value={filters.status} onChange={(e) => change({ status: e.target.value })}>
            <option value="">{t('All statuses')}</option>
            {OWNER_STATUSES.map((s) => <option key={s} value={s}>{t(OWNER_STATUS_LABELS[s])}</option>)}
          </select></label>
        {(filters.search || filters.status) && <button type="button" className="dv-link" onClick={() => { setTyped(''); setFilters({ search: '', status: '', page: 1 }) }}>{t('Clear filters')}</button>}
      </div>
      <p className="dv-count" aria-live="polite">{list.loading ? t('Loading…') : t('{n} applications', { n: list.total })}</p>
      {list.error && <div className="dv-alert danger" role="alert"><CircleAlert size={16} /><span>{list.error}</span></div>}
      {list.loading && !list.rows.length ? <div className="dv-center"><Loader2 size={20} className="dv-spin" /> {t('Loading applications…')}</div>
        : !list.rows.length ? <div className="dv-empty"><span><Inbox size={24} /></span><b>{t('No applications found')}</b>
          <small>{filters.search || filters.status ? t('Try a different search or filter.') : t('New bus owner registrations will appear here.')}</small></div>
        : <div className={`dv-table${list.loading ? ' is-loading' : ''}`} role="table" aria-label={t('Bus owner applications')}>
          <div className="dv-tr dv-thead" role="row">
            {['Organisation', 'Type', 'Application ID', 'Representative', 'Submitted', 'Status', ''].map((h, i) => <span key={i} role="columnheader">{h ? t(h) : <span className="sr-only">{t('Action')}</span>}</span>)}
          </div>
          {list.rows.map((row) => <div className="dv-tr" role="row" key={row.userId}>
            <span role="cell" className="dv-td-driver"><span className="dv-avatar">{(row.organizationName || '?')[0].toUpperCase()}</span>
              <span><b>{row.organizationName}</b><small>{row.email}</small></span></span>
            <span role="cell" data-label={t('Type')}>{t(row.organizationType)}</span>
            <span role="cell" data-label={t('Application ID')} className="dv-mono">{row.applicationCode}</span>
            <span role="cell" data-label={t('Representative')}>{row.representativeName}</span>
            <span role="cell" data-label={t('Submitted')}>{dayTime(row.submittedAt)}</span>
            <span role="cell" data-label={t('Status')}><OwnerStatusBadge status={row.verificationStatus} /></span>
            <span role="cell" className="dv-td-action"><button type="button" className="button button-outline button-small" onClick={() => navigate('Bus owner application', { route: row.userId })}
              aria-label={t('View details for {name}', { name: row.organizationName })}>{t('View details')} <ArrowRight size={14} /></button></span>
          </div>)}
        </div>}
      {list.totalPages > 1 && <nav className="dv-pager" aria-label={t('Pages')}>
        <button type="button" className="dv-chip" disabled={filters.page <= 1} onClick={() => change({ page: filters.page - 1 })}><ChevronLeft size={14} /> {t('Previous')}</button>
        <span>{t('Page {p} of {n}', { p: filters.page, n: list.totalPages })}</span>
        <button type="button" className="dv-chip" disabled={filters.page >= list.totalPages} onClick={() => change({ page: filters.page + 1 })}>{t('Next')} <ChevronRight size={14} /></button>
      </nav>}
    </section>
  </div></AdminOnly>
}

function Facts({ items }) {
  return <dl className="dv-facts">{items.map(([label, value, mono]) => <div key={label}><dt>{t(label)}</dt><dd className={mono ? 'dv-mono' : ''}>{value || '—'}</dd></div>)}</dl>
}

function DocumentTile({ doc, label, token, onOpen }) {
  const image = usePrivateImage(doc?.url, token)
  if (!doc) return <div className="dv-doc missing"><span className="dv-doc-thumb"><FileImage size={22} /></span><b>{t(label)}</b><small>{t('Not uploaded')}</small></div>
  return <button type="button" className="dv-doc" onClick={onOpen} aria-label={t('Open {doc}', { doc: t(label) })}>
    <span className="dv-doc-thumb">{image.status === 'ready' ? <img src={image.src} alt="" /> : image.status === 'error' ? <CircleAlert size={20} /> : <Loader2 size={18} className="dv-spin" />}
      <i><ZoomIn size={16} /></i></span>
    <b>{t(label)}</b><small>{dayTime(doc.uploadedAt)}</small>
  </button>
}

const REJECT_TEMPLATES = [
  'The trade licence document is unreadable. Please register again with a clear photo.',
  'The organisation details do not match the uploaded documents.',
  'The representative’s NID does not match the name given.',
]

function RejectModal({ name, busy, onSubmit, onClose }) {
  const [reason, setReason] = useState('')
  const [error, setError] = useState('')
  const [confirm, setConfirm] = useState(false)
  const go = () => { if (reason.trim().length < 5) { setError(t('Write a reason of at least 5 characters.')); return } setError(''); setConfirm(true) }
  if (confirm) {
    return <ConfirmDialog title={t('Reject this application?')} tone="danger" busy={busy} confirmLabel={t('Yes, reject')}
      message={t('{name} will be told the application was not approved, with your reason. This cannot be undone.', { name })}
      onConfirm={() => onSubmit(reason.trim())} onClose={() => setConfirm(false)}><blockquote className="dv-quote">{reason.trim()}</blockquote></ConfirmDialog>
  }
  return <DvModal title={t('Reject application')} subtitle={name} onClose={onClose} tone="danger">
    <div className="dv-field wide">
      <label htmlFor="bo-reject-reason">{t('Reason')} <em>{t('(the bus owner will see this)')}</em></label>
      <textarea id="bo-reject-reason" className="dv-input dv-textarea" rows={4} maxLength={1000} value={reason} onChange={(e) => { setReason(e.target.value); setError('') }}
        aria-invalid={Boolean(error)} placeholder={t('Explain clearly so the bus owner knows what was wrong.')} />
      <div className="dv-templates">{REJECT_TEMPLATES.map((text) => <button key={text} type="button" className="dv-chip" onClick={() => { setReason(t(text)); setError('') }}>{t(text)}</button>)}</div>
      <small className={error ? 'dv-error' : 'dv-hint'} role={error ? 'alert' : undefined}>{error || t('{n}/1000 characters', { n: reason.length })}</small>
    </div>
    <div className="dv-modal-actions">
      <button type="button" className="button button-outline" onClick={onClose}>{t('Cancel')}</button>
      <button type="button" className="button dv-button-danger" onClick={go}>{t('Continue')}</button>
    </div>
  </DvModal>
}

// /admin/bus-owner-verification/{userId}: the whole application, its private documents, the decision and history.
export function AdminBusOwnerApplicationPage({ userId, token, signedIn, isAdmin, openAuth, navigate, notify }) {
  const [state, setState] = useState({ status: 'loading' })
  const [preview, setPreview] = useState(null)
  const [dialog, setDialog] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const load = useCallback(() => adminBusOwnerApi.get(userId, token).then((res) => setState({ status: 'ready', a: res.data }))
    .catch((e) => setState({ status: 'error', error: t(e.message || 'Could not load the application.') })), [userId, token])
  useEffect(() => { if (isAdmin) load() }, [isAdmin, load])

  const act = async (run) => {
    setBusy(true); setError('')
    try {
      const res = await run()
      setState({ status: 'ready', a: res.data }); setDialog('')
      notify(t(res.message))
    } catch (e) { setError(t(e.message || 'Something went wrong. Please try again.')); setDialog('') } finally { setBusy(false) }
  }

  const back = <button type="button" className="dv-back dark" onClick={() => navigate('Bus owner verification')}><ArrowLeft size={15} /> {t('All bus owner applications')}</button>
  const page = (content) => <AdminOnly signedIn={signedIn} isAdmin={isAdmin} openAuth={openAuth}><div className="page inner-page dv-page dv-details">{back}{content}</div></AdminOnly>
  if (state.status === 'loading') return page(<div className="dv-panel dv-center"><Loader2 size={20} className="dv-spin" /> {t('Loading application…')}</div>)
  if (state.status === 'error') return page(<div className="dv-alert danger" role="alert"><CircleAlert size={18} /><span>{state.error}</span></div>)

  const a = state.a
  const can = (s) => a.allowedActions.includes(s)
  const docOf = (type) => a.documents.find((d) => d.type === type)
  const logo = docOf('organization_logo')

  return page(<>
    <header className="dv-details-head">
      <Logo doc={logo} token={token} name={a.organizationName} />
      <div>
        <small className="dv-mono">{a.applicationCode}</small>
        <h1>{a.organizationName}</h1>
        <p>{t(a.organizationType)} · {a.accountEmail} · {t('submitted {date}', { date: dayTime(a.submittedAt) })}</p>
      </div>
      <OwnerStatusBadge status={a.verificationStatus} large />
    </header>

    {error && <div className="dv-alert danger" role="alert"><CircleAlert size={18} /><span>{error}</span></div>}
    {a.verificationStatus === 'REJECTED' && a.rejectionReason && <div className="dv-reason danger"><b>{t('Rejection reason')}</b><p>{a.rejectionReason}</p></div>}

    <div className="dv-details-grid">
      <div className="dv-details-main">
        <section className="dv-panel"><h3><Building2 size={17} /> {t('Organisation information')}</h3>
          <Facts items={[['Organisation name', a.organizationName], ['Organisation type', t(a.organizationType)],
            ['Registration number', a.registrationNumber, true], ['Trade licence number', a.tradeLicenseNumber, true],
            ['Office address', a.officeAddress], ['Organisation phone', a.organizationPhone], ['Organisation email', a.organizationEmail]]} /></section>
        <section className="dv-panel"><h3><UserCheck size={17} /> {t('Authorised representative')}</h3>
          <Facts items={[['Full name', a.representativeName], ['Designation', a.representativeDesignation], ['Phone', a.representativePhone],
            ['Email', a.representativeEmail], ['NID number', a.nidNumberMasked, true], ['Sign-in email', a.accountEmail]]} />
          <p className="dv-small"><IdCard size={14} /> {t('The NID is stored encrypted. Compare the last digits with the identification document.')}</p></section>
        <section className="dv-panel"><h3><FileImage size={17} /> {t('Documents')}</h3>
          <div className="dv-doc-grid">{OWNER_DOCUMENTS.map((d) => <DocumentTile key={d.type} doc={docOf(d.type)} label={d.label} token={token}
            onOpen={() => setPreview({ doc: docOf(d.type), label: d.label })} />)}</div>
          <p className="dv-small"><ShieldCheck size={14} /> {t('Documents are private. They are loaded with your admin sign-in and never cached.')}</p></section>
      </div>

      <aside className="dv-details-side">
        <section className="dv-panel dv-decide">
          <h3><ShieldCheck size={17} /> {t('Decision')}</h3>
          {a.allowedActions.length === 0 ? <p className="dv-next">{a.verificationStatus === 'APPROVED' ? t('This bus owner is approved.') : t('This application was rejected.')}</p>
            : <div className="dv-decide-buttons">
              {can('APPROVED') && <button type="button" className="button button-green" disabled={busy} onClick={() => setDialog('approve')}><BadgeCheck size={15} /> {t('Approve bus owner')}</button>}
              {can('REJECTED') && <button type="button" className="button dv-button-danger" disabled={busy} onClick={() => setDialog('reject')}><XCircle size={15} /> {t('Reject application')}</button>}
            </div>}
        </section>
        <section className="dv-panel"><h3><History size={17} /> {t('Verification history')}</h3>
          <ol className="dv-timeline">{[...a.history].reverse().map((h) => <li key={h.id} className={`to-${h.newStatus.toLowerCase()}`}>
            <b>{h.previousStatus ? `${t(OWNER_STATUS_LABELS[h.previousStatus])} → ` : ''}{t(OWNER_STATUS_LABELS[h.newStatus] || h.newStatus)}</b>
            <small>{dayTime(h.createdAt)} · {h.byAdmin ? t('by {name}', { name: h.adminName || t('an admin') }) : t('by the bus owner')}</small>
            {h.reason && <p>{h.reason}</p>}
          </li>)}</ol>
        </section>
      </aside>
    </div>

    {preview && <DocumentPreviewModal document={preview.doc} label={preview.label} token={token} onClose={() => setPreview(null)} />}
    {dialog === 'approve' && <ConfirmDialog title={t('Approve this bus owner?')} busy={busy} confirmLabel={t('Yes, approve')}
      message={t('{name} will get access to the bus owner area.', { name: a.organizationName })}
      onConfirm={() => act(() => adminBusOwnerApi.approve(userId, token))} onClose={() => setDialog('')} />}
    {dialog === 'reject' && <RejectModal name={a.organizationName} busy={busy} onSubmit={(reason) => act(() => adminBusOwnerApi.reject(userId, reason, token))} onClose={() => setDialog('')} />}
  </>)
}

function Logo({ doc, token, name }) {
  const image = usePrivateImage(doc?.url, token)
  return <span className="dv-details-avatar">{doc && image.status === 'ready' ? <img src={image.src} alt={t('Logo of {name}', { name })} /> : (name || '?')[0].toUpperCase()}</span>
}
