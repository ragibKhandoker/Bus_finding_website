import React, { useEffect, useRef, useState } from 'react'
import {
  ArrowLeft, ArrowRight, BadgeCheck, Briefcase, Building2, Check, CircleAlert, Clock3, Eye, EyeOff, FileText, Hash, IdCard, Loader2, Lock, Mail,
  MapPin, Phone, Send, ShieldCheck, UserCheck, UserPlus, UserRound,
} from 'lucide-react'
import { t } from '../../models/i18n'
import { passwordRules } from '../../models/driver'
import {
  OWNER_DOCUMENTS, OWNER_STEPS, ORGANIZATION_TYPES, busOwnerApi, emptyOwnerApplication, needsTradeLicense, ownerStepProblems,
  requiredDocuments, toOwnerRegistrationBody,
} from '../../models/busOwner'
import { DvField, SectionCard } from '../components/driver/DriverFormSections'
import { GoogleContinueButton } from '../components/GoogleContinueButton'
import { DocumentUploadField } from '../components/driver/DocumentUploadField'

const bind = (form, set, key) => ({ value: form[key] ?? '', onChange: (e) => set(key, e.target.value) })

function OrganizationSection({ form, set, errors }) {
  const tradeRequired = needsTradeLicense(form.organizationType)
  return <SectionCard number="A" icon={Building2} title="Organisation information" text="As written on your trade licence or registration papers.">
    <DvField label="Organisation name" icon={Building2} error={errors.organizationName} wide hint="For an individual owner, your business or your own name.">
      <input className="dv-input" autoComplete="organization" placeholder={t('e.g. Dhaka Metro Transport Ltd.')} {...bind(form, set, 'organizationName')} />
    </DvField>
    <fieldset className="bo-types wide" aria-describedby="bo-type-note">
      <legend>{t('Organisation type')}</legend>
      <div className="bo-type-grid">
        {ORGANIZATION_TYPES.map((o) => <label key={o.value} className={`bo-type${form.organizationType === o.value ? ' checked' : ''}`}>
          <input type="radio" name="bo-organization-type" value={o.value} checked={form.organizationType === o.value} onChange={() => set('organizationType', o.value)} />
          <span><b>{t(o.value)}</b><small>{t(o.text)}</small></span>
          {form.organizationType === o.value && <Check size={16} className="bo-type-tick" aria-hidden="true" />}
        </label>)}
      </div>
      <small id="bo-type-note" className={errors.organizationType ? 'dv-error' : 'dv-hint'} role={errors.organizationType ? 'alert' : undefined}>{errors.organizationType || ''}</small>
    </fieldset>
    <DvField label="Organisation registration number" icon={Hash} optional error={errors.registrationNumber} hint="If your organisation is registered (RJSC, samity…).">
      <input className="dv-input" autoComplete="off" placeholder={t('e.g. C-123456/2020')} {...bind(form, set, 'registrationNumber')} />
    </DvField>
    <DvField label="Trade licence number" icon={FileText} optional={!tradeRequired} error={errors.tradeLicenseNumber}
      hint={tradeRequired ? 'Required for a company or association.' : 'If you have one.'}>
      <input className="dv-input" autoComplete="off" placeholder={t('e.g. TRAD/DNCC/012345/2024')} {...bind(form, set, 'tradeLicenseNumber')} />
    </DvField>
    <DvField label="Office address" icon={MapPin} error={errors.officeAddress} wide>
      <input className="dv-input" autoComplete="street-address" placeholder={t('House, road, area, city')} {...bind(form, set, 'officeAddress')} />
    </DvField>
    <DvField label="Organisation phone number" icon={Phone} error={errors.organizationPhone} hint="Bangladesh mobile, e.g. 01712-345678">
      <input className="dv-input" type="tel" inputMode="tel" placeholder="01712-345678" {...bind(form, set, 'organizationPhone')} />
    </DvField>
    <DvField label="Organisation email" icon={Mail} error={errors.organizationEmail}>
      <input className="dv-input" type="email" placeholder="office@example.com" {...bind(form, set, 'organizationEmail')} />
    </DvField>
  </SectionCard>
}

function RepresentativeSection({ form, set, errors }) {
  return <SectionCard number="B" icon={UserCheck} title="Authorised representative" text="The person who acts for the organisation. Their NID is checked by an administrator.">
    <DvField label="Full name" icon={UserRound} error={errors.representativeName} wide>
      <input className="dv-input" autoComplete="name" placeholder={t('As on the NID')} {...bind(form, set, 'representativeName')} />
    </DvField>
    <DvField label="Phone number" icon={Phone} error={errors.representativePhone} hint="Bangladesh mobile, e.g. 01712-345678">
      <input className="dv-input" type="tel" inputMode="tel" autoComplete="tel" placeholder="01812-345678" {...bind(form, set, 'representativePhone')} />
    </DvField>
    <DvField label="Email address" icon={Mail} error={errors.representativeEmail}>
      <input className="dv-input" type="email" autoComplete="email" placeholder="name@example.com" {...bind(form, set, 'representativeEmail')} />
    </DvField>
    <DvField label="Designation" icon={Briefcase} error={errors.representativeDesignation}>
      <input className="dv-input" list="bo-designations" placeholder={t('e.g. Managing Director')} {...bind(form, set, 'representativeDesignation')} />
    </DvField>
    <datalist id="bo-designations">{['Owner', 'Managing Director', 'Director', 'General Manager', 'President', 'Secretary'].map((d) => <option key={d} value={t(d)} />)}</datalist>
    <DvField label="NID number" icon={IdCard} error={errors.nidNumber} hint="10, 13 or 17 digits. Stored encrypted and never shown publicly.">
      <input className="dv-input" inputMode="numeric" autoComplete="off" placeholder="1990123456789" {...bind(form, set, 'nidNumber')} />
    </DvField>
  </SectionCard>
}

function DocumentsSection({ form, set, errors }) {
  const required = requiredDocuments(form)
  const setDoc = (type) => (v) => set('documents', { ...form.documents, [type]: v })
  // A licence or certificate is only asked for when its number was entered; the ID and the logo always show.
  const shown = OWNER_DOCUMENTS.filter((d) => required.includes(d.type) || d.type === 'organization_logo' || form.documents[d.type])
  const hidden = OWNER_DOCUMENTS.filter((d) => !shown.includes(d))
  return <SectionCard number="C" icon={FileText} title="Document upload" text="Clear photos or scans. Documents are private: only administrators see them.">
    {shown.map((d) => <div className="dv-field wide" key={d.type}>
      <DocumentUploadField label={d.label} hint={d.hint} required={required.includes(d.type)} value={form.documents[d.type]} onChange={setDoc(d.type)} error={errors[d.type]} />
    </div>)}
    {hidden.length > 0 && <p className="dv-small wide"><CircleAlert size={14} aria-hidden="true" /> {t('Not needed because you left the number empty: {docs}.', { docs: hidden.map((d) => t(d.label).toLowerCase()).join(', ') })}</p>}
  </SectionCard>
}

// withAccount false: the owner already signed up with the basic form, so only the declarations are asked here.
function AccountSection({ form, set, errors, withAccount = true }) {
  const [show, setShow] = useState(false)
  const rules = passwordRules(form.password || '')
  return <SectionCard number="D" icon={Lock} title={withAccount ? 'Account information' : 'Declarations'}
    text={withAccount ? 'You will sign in with this email and password, like any SmartCommute account.' : 'You already have an account. Confirm the declarations to send your application.'}>
    {withAccount && <><DvField label="Sign-in email" icon={Mail} error={errors.email} wide hint="Can be the same as the representative’s email.">
      <input className="dv-input" type="email" autoComplete="email" placeholder="you@example.com" {...bind(form, set, 'email')} />
    </DvField>
    <DvField label="Password" icon={Lock} error={errors.password}>
      <input className="dv-input" type={show ? 'text' : 'password'} autoComplete="new-password" placeholder={t('Create a password')} {...bind(form, set, 'password')} />
    </DvField>
    <DvField label="Confirm password" icon={Lock} error={errors.confirmPassword}>
      <input className="dv-input" type={show ? 'text' : 'password'} autoComplete="new-password" placeholder={t('Type it again')} {...bind(form, set, 'confirmPassword')} />
    </DvField>
    <div className="dv-pass-row wide">
      <ul className="dv-rules" aria-label={t('Password requirements')}>{rules.map((r) => <li key={r.text} className={r.ok ? 'ok' : ''}><BadgeCheck size={14} aria-hidden="true" /> {t(r.text)}</li>)}</ul>
      <button type="button" className="dv-chip" onClick={() => setShow(!show)} aria-pressed={show}>{show ? <EyeOff size={14} /> : <Eye size={14} />} {show ? t('Hide passwords') : t('Show passwords')}</button>
    </div></>}
    <div className="dv-consents wide">
      {[['confirmAccuracy', 'I confirm that the information and documents provided are accurate and that I am authorised to act for this organisation.'],
        ['acceptTerms', 'I agree to the Terms and Conditions and Privacy Policy.']].map(([key, text]) => <label key={key} className={`dv-consent${form[key] ? ' checked' : ''}`}>
        <input type="checkbox" checked={form[key]} onChange={(e) => set(key, e.target.checked)} />
        <span>{t(text)}</span>
      </label>)}
      {errors.consent && <small className="dv-error" role="alert">{errors.consent}</small>}
    </div>
  </SectionCard>
}

// The four-step bus owner form. Each step is checked before moving on; the last shows a summary. onSubmit(body)
// sends it; errors from the server are shown here. account: the signed-in owner who made their account with the
// basic sign-up form; the form then asks for no email or password, and starts with their name and email as the
// representative's.
export function BusOwnerRegistrationForm({ onSubmit, account = null }) {
  const [form, setForm] = useState(() => (account
    ? { ...emptyOwnerApplication(), representativeName: account.name || '', representativeEmail: account.email || '', email: account.email || '' }
    : emptyOwnerApplication()))
  const withAccount = !account
  const [step, setStep] = useState(0)
  const [visited, setVisited] = useState(0)
  const [errors, setErrors] = useState({})
  const [busy, setBusy] = useState(false)
  const [serverError, setServerError] = useState('')
  const top = useRef(null)
  const current = OWNER_STEPS[step]

  const set = (key, value) => {
    setForm((f) => ({ ...f, [key]: value }))
    setErrors((e) => {
      if (key === 'documents') return Object.fromEntries(Object.entries(e).filter(([k]) => !OWNER_DOCUMENTS.some((d) => d.type === k)))
      const { [key]: _, consent, ...rest } = e
      return rest
    })
  }

  const firstRender = useRef(true)
  useEffect(() => {
    if (firstRender.current) { firstRender.current = false; return }
    top.current?.scrollIntoView?.({ behavior: 'auto', block: 'start' })
  }, [step])

  const check = (index) => {
    const problems = ownerStepProblems(OWNER_STEPS[index].id, form, withAccount)
    setErrors(problems)
    return Object.keys(problems).length === 0
  }
  const next = () => {
    if (!check(step)) return
    const to = Math.min(step + 1, OWNER_STEPS.length - 1)
    setStep(to); setVisited((v) => Math.max(v, to))
  }
  const back = () => { setErrors({}); setStep((s) => Math.max(0, s - 1)) }
  const jump = (index) => {
    if (index === step) return
    if (index < step || index <= visited) { if (index > step && !check(step)) return; setErrors({}); setStep(index) }
  }

  const submit = async (event) => {
    event.preventDefault()
    if (step < OWNER_STEPS.length - 1) { next(); return }
    for (let i = 0; i < OWNER_STEPS.length; i += 1) {
      if (!check(i)) { setStep(i); return }
    }
    setBusy(true); setServerError('')
    const body = toOwnerRegistrationBody(form)
    if (!withAccount) { delete body.email; delete body.password; delete body.confirmPassword }
    try { await onSubmit(body) } catch (e) { setServerError(t(e.message || 'Something went wrong. Please try again.')) } finally { setBusy(false) }
  }

  const props = { form, set, errors }
  const uploaded = OWNER_DOCUMENTS.filter((d) => form.documents[d.type] && (requiredDocuments(form).includes(d.type) || d.type === 'organization_logo'))

  return <form className="dv-form" noValidate onSubmit={submit} ref={top}>
    {step === 0 && withAccount && <GoogleContinueButton orText="or fill in the form" />}
    <ol className="dv-steps" aria-label={t('Registration progress')}>
      {OWNER_STEPS.map((s, index) => {
        const state = index < step ? 'done' : index === step ? 'current' : index <= visited ? 'seen' : 'todo'
        return <li key={s.id} className={`is-${state}`}>
          <button type="button" onClick={() => jump(index)} disabled={index > visited} aria-current={index === step ? 'step' : undefined}>
            <span className="dv-step-dot">{index < step ? <Check size={14} /> : index + 1}</span>
            <span className="dv-step-text">{t(s.id === 'account' && !withAccount ? 'Review' : s.title)}</span>
          </button>
        </li>
      })}
    </ol>
    <div className="dv-progress" aria-hidden="true"><i style={{ width: `${((step + 1) / OWNER_STEPS.length) * 100}%` }} /></div>
    <p className="dv-step-caption">{t('Step {n} of {total}', { n: step + 1, total: OWNER_STEPS.length })} · <b>{t(current.id === 'account' && !withAccount ? 'Declaration & review' : current.long)}</b></p>

    <div className="dv-step-body" key={current.id}>
      {current.id === 'organization' && <OrganizationSection {...props} />}
      {current.id === 'representative' && <RepresentativeSection {...props} />}
      {current.id === 'documents' && <DocumentsSection {...props} />}
      {current.id === 'account' && <>
        <section className="dv-summary" aria-label={t('Application summary')}>
          <h3>{t('Check your application')}</h3>
          <dl>
            <div><dt>{t('Organisation')}</dt><dd>{form.organizationName}</dd></div>
            <div><dt>{t('Type')}</dt><dd>{t(form.organizationType)}</dd></div>
            <div><dt>{t('Registration number')}</dt><dd>{form.registrationNumber || '—'}</dd></div>
            <div><dt>{t('Trade licence number')}</dt><dd>{form.tradeLicenseNumber || '—'}</dd></div>
            <div className="wide"><dt>{t('Office address')}</dt><dd>{form.officeAddress}</dd></div>
            <div><dt>{t('Representative')}</dt><dd>{form.representativeName} · {form.representativeDesignation}</dd></div>
            <div><dt>{t('Representative phone')}</dt><dd>{form.representativePhone}</dd></div>
            <div className="wide"><dt>{t('Documents')}</dt><dd className="dv-summary-docs">{uploaded.map((d) => <span key={d.type}><Check size={13} /> {t(d.label)}</span>)}</dd></div>
          </dl>
          <button type="button" className="dv-link" onClick={() => jump(0)}>{t('Edit from the beginning')}</button>
        </section>
        <AccountSection {...props} withAccount={withAccount} />
      </>}
    </div>

    {serverError && <div className="dv-alert danger" role="alert"><CircleAlert size={18} /><span>{serverError}</span></div>}

    <div className="dv-actions">
      <button type="button" className="button button-outline" onClick={back} disabled={step === 0 || busy}><ArrowLeft size={16} /> {t('Back')}</button>
      {step < OWNER_STEPS.length - 1
        ? <button type="submit" className="button button-green">{t('Continue')} <ArrowRight size={16} /></button>
        : <button type="submit" className="button button-green" disabled={busy}>
          {busy ? <><Loader2 size={16} className="dv-spin" /> {t('Submitting…')}</> : <><Send size={16} /> {t('Submit application')}</>}
        </button>}
    </div>
  </form>
}

// /bus-owner/register: the bus owner's profile application, beside what is needed and how verification works.
// Everyone first makes an account with the basic sign-up form (name, email, password); a bus owner then completes
// the rest here, and an administrator approves it. Not signed in: openSignup('bus_owner') opens that basic form.
// The older one-step registration (account and application together) is still used when no account is given.
export function BusOwnerRegistrationPage({ signedIn, user, token, navigate, onRegistered, notify, openSignup, openSignIn }) {
  const isOwner = signedIn && user?.role === 'bus_owner'
  // Whether this owner already has an application on file: 'loading', 'none' or 'filed'.
  const [filed, setFiled] = useState(isOwner ? 'loading' : 'none')
  useEffect(() => {
    if (!isOwner) return undefined
    let live = true
    setFiled('loading')
    busOwnerApi.status(token).then((data) => { if (live) setFiled(data?.data?.registered ? 'filed' : 'none') })
      .catch(() => { if (live) setFiled('none') })
    return () => { live = false }
  }, [isOwner, token])

  const complete = async (body) => {
    const data = await busOwnerApi.complete(body, token)
    notify(t('Profile completed! Your application ID is {code}.', { code: data?.data?.applicationCode || '' }))
    navigate('Bus owner status')
  }
  const submit = async (body) => {
    const data = await busOwnerApi.register(body)
    // The account now exists, so nothing below may surface as a failed submission.
    if (!data?.token || !data?.user) {
      notify(t('Your bus owner registration has been submitted. Please sign in to follow the review.'), 'info')
      navigate('Home')
      return
    }
    onRegistered(data.user, data.token)
    notify(t('Registration submitted! Your application ID is {code}.', { code: data.data?.applicationCode || '' }))
    navigate('Bus owner status')
  }

  return <div className="page inner-page dv-page">
    <section className="dv-hero">
      <div>
        {!isOwner && <button type="button" className="dv-back" onClick={() => navigate('Register')}><ArrowLeft size={15} /> {t('Choose account type')}</button>}
        <span className="dv-eyebrow"><Building2 size={14} /> {isOwner ? t('COMPLETE YOUR BUS OWNER PROFILE') : t('BUS OWNER REGISTRATION')}</span>
        <h1>{t('Register your buses with SmartCommute Dhaka.')}</h1>
        <p>{t('For individual bus owners, transport companies and bus owners’ associations. An administrator verifies your organisation before the bus owner area opens.')}</p>
      </div>
      <ol className="dv-hero-steps">
        <li><b>1</b><span>{t('Create your account')}</span></li>
        <li><b>2</b><span>{t('Complete your organisation details & documents')}</span></li>
        <li><b>3</b><span>{t('Admin verifies, then the bus owner area opens')}</span></li>
      </ol>
    </section>

    {!signedIn && openSignup ? <div className="dv-panel dv-signed-in">
      <span className="dv-big-icon"><UserPlus size={26} /></span>
      <div><h2>{t('First, create your bus owner account')}</h2>
        <p>{t('Fill in the basic sign-up form: your name, email and a password. Then complete your organisation details here and send them for verification.')}</p></div>
      <button type="button" className="button button-green" onClick={() => openSignup('bus_owner')}>{t('Create bus owner account')} <ArrowRight size={15} /></button>
      {openSignIn && <button type="button" className="button button-outline" onClick={openSignIn}>{t('Sign in')}</button>}
    </div> : signedIn && (!isOwner || filed === 'filed') ? <div className="dv-panel dv-signed-in">
      <span className="dv-big-icon"><UserCheck size={26} /></span>
      <div><h2>{t('You are signed in as {name}.', { name: user?.name || user?.email || '' })}</h2>
        <p>{isOwner ? t('Your bus owner application is already on file.') : t('Sign out first to register a separate bus owner account.')}</p></div>
      {isOwner && <button type="button" className="button button-green" onClick={() => navigate('Bus owner status')}>{t('See my application')}</button>}
    </div> : isOwner && filed === 'loading' ? <div className="dv-panel dv-center"><Loader2 size={20} className="dv-spin" /> {t('Loading your application…')}</div>
      : <div className="dv-layout">
      {isOwner ? <BusOwnerRegistrationForm onSubmit={complete} account={user} /> : <BusOwnerRegistrationForm onSubmit={submit} />}
      <aside className="dv-aside" aria-label={t('What you need')}>
        <div className="dv-panel">
          <h3>{t('What you need')}</h3>
          <ul className="dv-needs">
            <li><Building2 size={18} /><span><b>{t('Organisation details')}</b><small>{t('Name, type, office address, phone and email')}</small></span></li>
            <li><FileText size={18} /><span><b>{t('Trade licence')}</b><small>{t('Number and a clear photo (required for companies and associations)')}</small></span></li>
            <li><IdCard size={18} /><span><b>{t('Representative’s NID')}</b><small>{t('Number and a clear photo of the front')}</small></span></li>
          </ul>
        </div>
        <div className="dv-panel dv-panel-soft">
          <h3><Lock size={16} /> {t('Your privacy')}</h3>
          <p>{t('The NID number is encrypted. Documents are stored privately and are never public. Only administrators can view them to verify you.')}</p>
        </div>
        <div className="dv-panel dv-panel-soft">
          <h3><Clock3 size={16} /> {t('After you submit')}</h3>
          <p>{t('You get an application ID and your account starts as pending verification. Sign in any time to follow the review; you will be notified of the decision.')}</p>
          <p className="dv-small"><ShieldCheck size={14} /> {t('Only approved bus owners can use the bus owner area.')}</p>
        </div>
      </aside>
    </div>}
  </div>
}
