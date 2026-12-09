import React, { useEffect, useState } from 'react'
import { ArrowLeft, ArrowRight, BadgeCheck, Check, ChevronRight, Building2, BusFront, ClipboardCheck, FileCheck2, LogOut, Map, Route, ShieldCheck, Ticket, UserRound, Users } from 'lucide-react'
import { t } from '../../models/i18n'
import { AuthModal } from '../components/AuthModal'
import commuterPhoto from '../../assets/register/commuter-dhaka-bus-passengers.jpg'
import driverPhoto from '../../assets/register/bus-driver-at-the-wheel.jpg'
import ownerPhoto from '../../assets/register/bus-fleet-mohakhali-terminal.jpg'

// Real, freely licensed photos from Wikimedia Commons. Their licences require the credit shown on each photo.
const CREDITS = {
  commuter: { by: 'Aashaa', license: 'CC BY-SA 4.0', url: 'https://commons.wikimedia.org/wiki/File:Dhaka_local_bus_and_passenger.jpg' },
  driver: { by: 'Aditya Mopur', license: 'CC BY 2.0', url: 'https://commons.wikimedia.org/wiki/File:APSRTC_Driver_Hyderabad.jpg' },
  owner: { by: 'Nahid Sultan', license: 'CC BY-SA 4.0', url: 'https://commons.wikimedia.org/wiki/File:Mohakhali_Bus_Terminal.jpg' },
}

const OPTIONS = [
  {
    id: 'commuter', icon: Users, photo: commuterPhoto, eyebrow:'For passengers', title: 'Register as Commuter',
    text: 'Join SmartCommute Dhaka to find buses, explore routes, manage trips, and enjoy commuter services.',
    points: [[Route, 'Find buses and routes across Dhaka'], [Ticket, 'Track trips, fares and rewards'], [Users, 'Ride sharing with other commuters']],
    button: 'Register as Commuter', note: 'Takes less than a minute',
  },
  {
    id: 'driver', icon: BusFront, photo: driverPhoto, eyebrow: 'For bus drivers', title: 'Register as Driver',
    text: 'Join SmartCommute Dhaka as a bus driver, manage your driving profile, submit verification documents, and access driver services.',
    points: [[FileCheck2, 'Submit your licence and NID securely'], [ShieldCheck, 'Verified by a SmartCommute administrator'], [Map, 'Driver dashboard once approved']],
    button: 'Register as Driver', note: 'Sign up first, then add your licence and NID from your profile',
  },
  {
    id: 'owner', icon: Building2, photo: ownerPhoto, eyebrow: 'For bus owners & companies', title: 'Register as Bus Owner',
    text: 'Register your bus company, owners’ association or your own buses with SmartCommute Dhaka. An administrator verifies your organisation first.',
    points: [[Building2, 'Organisation and representative details'], [ClipboardCheck, 'Trade licence and ID checked by an admin'], [ShieldCheck, 'Bus owner area once approved']],
    button: 'Register as Bus Owner', note: 'Sign up first, then add your trade licence and NID from your profile',
  },
]

// Where a signed-in account goes from here, by role.
const SIGNED_IN = {
  commuter: { label: 'Commuter', page: 'Home', go: 'Go to home', icon: Users },
  driver: { label: 'Driver', page: 'Driver dashboard', go: 'Go to driver dashboard', icon: BusFront },
  bus_owner: { label: 'Bus owner', page: 'Bus owner status', go: 'Go to bus owner area', icon: Building2 },
  admin: { label: 'Admin', page: 'Admin', go: 'Go to admin panel', icon: ShieldCheck },
}

// Shown instead of the sign-up form while an account is already open in this browser: who is signed in, where to go
// next, and how to make a different account.
function SignedInCard({ user, navigate, onSignOutAndRegister }) {
  const role = (user?.role || 'commuter').toLowerCase()
  const info = SIGNED_IN[role] || SIGNED_IN.commuter
  const RoleIcon = info.icon
  const name = user?.name || t('Your account')
  return <section className={`rg-signed is-${role}`} aria-labelledby="rg-signed-title">
    <span className="rg-signed-badge"><BadgeCheck size={15} /> {t('You are signed in')}</span>
    <span className="rg-signed-avatar" aria-hidden="true">{(name.trim()[0] || 'U').toUpperCase()}<i><Check size={13} strokeWidth={3} /></i></span>
    <h2 id="rg-signed-title">{name}</h2>
    {user?.email && <p className="rg-signed-email">{user.email}</p>}
    <span className="rg-signed-role"><RoleIcon size={15} /> {t(`${info.label} account`)}</span>
    <p className="rg-signed-text">{t('Your account is ready to use. To create a different account, sign out first.')}</p>
    <div className="rg-signed-actions">
      <button type="button" className="button button-green" onClick={() => navigate?.(info.page)}>{t(info.go)} <ArrowRight size={16} /></button>
      <button type="button" className="rg-signed-secondary" onClick={() => navigate?.('Profile')}><UserRound size={16} /> {t('View profile')}</button>
    </div>
    <button type="button" className="rg-signed-out" onClick={onSignOutAndRegister}><LogOut size={15} /> {t('Sign out and create another account')}</button>
  </section>
}

// Phones and narrow windows, where the account types and the form do not fit side by side (same width as register.css).
const MOBILE_QUERY = '(max-width: 980px)'
function useMobile() {
  const [mobile, setMobile] = useState(() => typeof window !== 'undefined' && !!window.matchMedia?.(MOBILE_QUERY).matches)
  useEffect(() => {
    const list = window.matchMedia?.(MOBILE_QUERY)
    if (!list) return undefined
    const onChange = () => setMobile(list.matches)
    list.addEventListener?.('change', onChange)
    return () => list.removeEventListener?.('change', onChange)
  }, [])
  return mobile
}

// Sign up. On a wide screen, one page: the three kinds of account on the left, the basic sign-up form on the right;
// picking an account sets the role the form creates, and clicking the picked one again clears it. On a phone, two
// steps: first only the account types, then (after tapping one) only the form, with a way back.
// Everyone fills in the same form (name, email, password); drivers and bus owners complete their verification details
// from their profile afterwards. onSuccess(user, token, info) is the same handler the sign-in dialog uses.
export function RegistrationTypeSelectionPage({ openSignIn, signedIn, onSuccess, initialRole = 'commuter', user, navigate, onSignOutAndRegister }) {
  const [role, setRole] = useState(initialRole === 'bus_owner' ? 'owner' : OPTIONS.some((o) => o.id === initialRole) ? initialRole : 'commuter')
  const signupRole = role === 'owner' ? 'bus_owner' : role || ''
  const mobile = useMobile()
  // Phone only: 'choose' shows the account types, 'form' the sign-up form.
  const [step, setStep] = useState('choose')
  const showStep = (next) => { setStep(next); window.scrollTo?.({ top: 0 }) }
  const pick = (id, checked) => {
    // On a phone a tap always picks the account and moves on to the form.
    if (mobile) { setRole(id); showStep('form'); return }
    setRole(checked ? id : null)
  }
  const stepClass = signedIn ? ' is-signed-in' : mobile ? (step === 'form' && role ? ' is-form-step' : ' is-choose-step') : ''
  const picked = OPTIONS.find((o) => o.id === role)
  return <div className={`page inner-page dv-page rg-page${stepClass}`}>
    <header className="rg-head">
      <span className="dv-eyebrow"><BadgeCheck size={14} /> {t(signedIn ? 'YOUR ACCOUNT' : 'CREATE YOUR ACCOUNT')}</span>
      {signedIn ? <>
        <h1>{user?.name ? t('Welcome back, {name}!', { name: user.name.trim().split(/\s+/)[0] }) : t('Welcome back!')}</h1>
        <p>{t('You are already signed in on this browser. Carry on where you left off.')}</p>
      </> : <>
        <h1>{t('How will you use SmartCommute?')}</h1>
        <p>{t('Choose your account type, then fill in the form. Drivers and bus owners add their verification details from their profile after signing up.')}</p>
      </>}
    </header>
    {signedIn ? <SignedInCard user={user} navigate={navigate} onSignOutAndRegister={onSignOutAndRegister} /> : <div className="rg-layout">
      <div className="rg-options" role="group" aria-label={t('Account type')}>
        {OPTIONS.map(({ id, icon: Icon, photo, eyebrow, title, text, points, note }) => <label key={id} className={`rg-option is-${id}${role === id ? ' is-selected' : ''}`}>
          <input type="checkbox" value={id} checked={role === id} onChange={(e) => pick(id, e.target.checked)} aria-label={t(title)} />
          <span className="rg-photo"><img src={photo} alt="" loading="lazy" /><span className="rg-icon"><Icon size={20} /></span></span>
          <span className="rg-body">
            <small className="rg-eyebrow">{t(eyebrow)}</small>
            <b className="rg-title">{t(title)}</b>
            <span className="rg-text">{t(text)}</span>
            <ul>{points.map(([PointIcon, label]) => <li key={label}><PointIcon size={15} aria-hidden="true" /> {t(label)}</li>)}</ul>
            <small className="rg-note">{t(note)}</small>
            <a className="rg-credit" href={CREDITS[id].url} target="_blank" rel="noopener noreferrer">{t('Photo')}: {CREDITS[id].by} · {CREDITS[id].license}</a>
          </span>
          <span className="rg-check" aria-hidden="true"><Check size={15} /></span>
          <span className="rg-next" aria-hidden="true"><ChevronRight size={20} /></span>
        </label>)}
      </div>
      <div className="rg-form">
        {mobile && picked && <button type="button" className="rg-back" onClick={() => showStep('choose')}>
          <ArrowLeft size={16} /> {t('Choose account type')}<span className={`rg-back-chip is-${picked.id}`}>{t(picked.title)}</span></button>}
        <AuthModal inline mode="signup" signupRole={signupRole} onMode={() => {}} onClose={() => {}} onSignIn={openSignIn} onSuccess={onSuccess} />
      </div>
    </div>}
  </div>
}
