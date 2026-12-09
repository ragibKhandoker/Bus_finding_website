import React, { useCallback, useEffect, useState } from 'react'
import {
  ArrowRight, BadgeCheck, Building2, BusFront, CheckCircle2, CircleAlert, CircleX, Clock3, FileText, Headset, Loader2, Mail, MapPin, Phone, Plus, RefreshCw, UserCheck,
} from 'lucide-react'
import { t } from '../../models/i18n'
import { dayTime } from '../../models/driver'
import { OWNER_DOCUMENT_LABELS, OWNER_STATUS_LABELS, busOwnerApi } from '../../models/busOwner'
import { SignInPrompt } from '../components/common'

const VIEW = {
  PENDING: { icon: Clock3, tone: 'amber', title: 'Waiting for verification', message: 'Your bus owner registration has been submitted. An administrator is checking your organisation details and documents.' },
  APPROVED: { icon: BadgeCheck, tone: 'green', title: 'Verified', message: 'Congratulations! Your organisation has been verified. The bus owner area is open.' },
  REJECTED: { icon: CircleX, tone: 'red', title: 'Not approved', message: 'Unfortunately, your bus owner application was not approved.' },
}

export function OwnerStatusBadge({ status, large = false }) {
  const Icon = status === 'APPROVED' ? BadgeCheck : status === 'REJECTED' ? CircleX : Clock3
  return <span className={`dv-badge is-${String(status || 'PENDING').toLowerCase()}${large ? ' large' : ''}`}>
    <Icon size={large ? 16 : 13} aria-hidden="true" /> {t(OWNER_STATUS_LABELS[status] || status || 'Pending')}
  </span>
}

// /bus-owner/status: where a bus owner's application stands. Once approved it is also the bus owner area, loaded
// from the approved-only API (so what it shows is exactly what the server lets an approved owner see).
export function BusOwnerStatusPage({ token, user, signedIn, openAuth, navigate }) {
  const [state, setState] = useState({ status: 'loading' })
  const [area, setArea] = useState(null)
  const load = useCallback(async () => {
    setState((s) => (s.status === 'ready' ? s : { status: 'loading' }))
    try {
      const res = await busOwnerApi.status(token)
      setState({ status: 'ready', s: res.data })
      if (res.data?.canUseOwnerArea) busOwnerApi.dashboard(token).then((d) => setArea(d.data)).catch(() => setArea(null))
    } catch (e) { setState({ status: 'error', error: t(e.message || 'Could not load your application.') }) }
  }, [token])
  const isOwner = signedIn && user?.role === 'bus_owner'
  useEffect(() => { if (isOwner) load() }, [isOwner, load])

  const wrap = (content) => <div className="page inner-page dv-page">{content}</div>
  if (!signedIn) return wrap(<SignInPrompt openAuth={openAuth} message={t('Sign in with your bus owner account to see your verification status.')} />)
  if (!isOwner) return wrap(<div className="dv-panel dv-empty"><span><Building2 size={24} /></span><b>{t('This page is for bus owners')}</b>
    <small>{t('Register as a bus owner to apply for a bus owner account.')}</small>
    <button type="button" className="button button-green" onClick={() => navigate('Register')}>{t('Choose account type')} <ArrowRight size={15} /></button></div>)
  if (state.status === 'loading') return wrap(<div className="dv-panel dv-center"><Loader2 size={20} className="dv-spin" /> {t('Loading your application…')}</div>)
  if (state.status === 'error') return wrap(<div className="dv-alert danger" role="alert"><CircleAlert size={18} /><span>{state.error}</span>
    <button type="button" className="dv-chip" onClick={load}><RefreshCw size={13} /> {t('Try again')}</button></div>)

  const s = state.s
  // Signed up with the basic form but the organisation details are not filled in yet: that comes before verification.
  if (!s.registered) return wrap(<div className="dv-panel dv-empty"><span><CircleAlert size={24} /></span><b>{t('Complete your bus owner profile')}</b><small>{t(s.nextStep)}</small>
    <button type="button" className="button button-green" onClick={() => navigate('Bus owner registration')}>{t('Complete your profile')} <ArrowRight size={15} /></button>
    <button type="button" className="button button-outline" onClick={() => navigate('Support')}><Headset size={15} /> {t('Contact support')}</button></div>)

  const view = VIEW[s.verificationStatus] || VIEW.PENDING
  const Icon = view.icon
  const decided = s.verificationStatus !== 'PENDING'

  return wrap(<div className="dv-status">
    <section className={`dv-status-hero tone-${view.tone}`}>
      <span className="dv-status-icon"><Icon size={30} /></span>
      <div>
        <small>{t('Bus owner verification')}</small>
        <h1>{t(view.title)}</h1>
        <p>{t(view.message)}</p>
      </div>
      <OwnerStatusBadge status={s.verificationStatus} large />
    </section>

    <ol className="dv-track" aria-label={t('Verification progress')}>
      {['Submitted', 'Reviewed by admin', 'Verified'].map((label, i) => {
        const failed = i === 2 && s.verificationStatus === 'REJECTED'
        const done = i === 0 || (i === 1 && decided) || (i === 2 && s.verificationStatus === 'APPROVED')
        const current = !done && !failed && i === (decided ? 2 : 1)
        const cls = failed ? 'failed' : done ? 'done' : current ? 'current' : 'todo'
        return <li key={label} className={`is-${cls}`}><span>{cls === 'done' ? <CheckCircle2 size={16} /> : cls === 'failed' ? <CircleAlert size={16} /> : i + 1}</span>{t(label)}</li>
      })}
    </ol>

    {s.verificationStatus === 'PENDING' && <div className="dv-reason warn" role="status">
      <b><Clock3 size={15} aria-hidden="true" /> {t('Please wait for admin verification')}</b>
      <p>{t('The bus owner area opens once an administrator approves your organisation. You will get a notification as soon as they decide — you can close this page meanwhile.')}</p>
    </div>}

    {s.verificationStatus === 'REJECTED' && <div className="dv-reason danger" role="status">
      <b>{t('Reason from the administrator')}</b>
      <p>{s.rejectionReason || t('No reason was given.')}</p>
    </div>}

    <div className="dv-status-grid">
      <div className="dv-panel">
        <h3>{t('Application details')}</h3>
        <dl className="dv-facts">
          <div><dt>{t('Application ID')}</dt><dd className="dv-mono">{s.applicationCode}</dd></div>
          <div><dt>{t('Organisation')}</dt><dd>{s.organizationName}</dd></div>
          <div><dt>{t('Type')}</dt><dd>{t(s.organizationType)}</dd></div>
          <div><dt>{t('Submission date')}</dt><dd>{dayTime(s.submittedAt)}</dd></div>
          <div><dt>{t('Current status')}</dt><dd><OwnerStatusBadge status={s.verificationStatus} /></dd></div>
          {s.reviewedAt && <div><dt>{t('Reviewed')}</dt><dd>{dayTime(s.reviewedAt)}</dd></div>}
          <div><dt>{t('Documents sent')}</dt><dd>{s.documents.map((d) => t(OWNER_DOCUMENT_LABELS[d] || d)).join(', ') || '—'}</dd></div>
        </dl>
      </div>
      <div className="dv-panel">
        <h3>{t('Expected next step')}</h3>
        <p className="dv-next">{t(s.nextStep)}</p>
        <div className="dv-row">
          <button type="button" className="button button-outline button-small" onClick={load}><RefreshCw size={14} /> {t('Refresh')}</button>
          <button type="button" className="button button-outline button-small" onClick={() => navigate('Support')}><Headset size={14} /> {t('Contact support')}</button>
        </div>
      </div>
    </div>

    {s.canUseOwnerArea && <section className="dv-panel bo-area" aria-labelledby="bo-area-title">
      <header className="bo-area-head">
        <span className="dv-big-icon green"><Building2 size={24} /></span>
        <div><small>{t('Bus owner area')}</small><h2 id="bo-area-title">{area?.organizationName || s.organizationName}</h2>
          <p>{t('Your organisation is verified. You can now add and manage your buses.')}</p></div>
      </header>
      <div className="dv-row">
        <button type="button" className="button button-green" onClick={() => navigate('Owner buses')}><BusFront size={16} /> {t('My buses')}</button>
        <button type="button" className="button button-outline" onClick={() => navigate('Owner bus new')}><Plus size={16} /> {t('Add new bus')}</button>
      </div>
      {area ? <dl className="dv-facts">
        <div><dt><MapPin size={13} aria-hidden="true" /> {t('Office address')}</dt><dd>{area.officeAddress}</dd></div>
        <div><dt><Phone size={13} aria-hidden="true" /> {t('Organisation phone')}</dt><dd>{area.organizationPhone}</dd></div>
        <div><dt><Mail size={13} aria-hidden="true" /> {t('Organisation email')}</dt><dd>{area.organizationEmail}</dd></div>
        <div><dt><UserCheck size={13} aria-hidden="true" /> {t('Representative')}</dt><dd>{area.representativeName} · {area.representativeDesignation}</dd></div>
        <div><dt><FileText size={13} aria-hidden="true" /> {t('Trade licence number')}</dt><dd>{area.tradeLicenseNumber || '—'}</dd></div>
        <div><dt>{t('Representative NID')}</dt><dd className="dv-mono">{area.nidNumberMasked}</dd></div>
      </dl> : <div className="dv-center"><Loader2 size={18} className="dv-spin" /> {t('Loading…')}</div>}
    </section>}
  </div>)
}
