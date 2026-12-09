import React, { useEffect, useState } from 'react'
import { ArrowLeft, ArrowRight, BusFront, Clock3, CreditCard, IdCard, Loader2, Lock, ShieldCheck, UserCheck, UserPlus } from 'lucide-react'
import { t } from '../../models/i18n'
import { driverApi } from '../../models/driver'
import { DriverRegistrationForm } from '../components/driver/DriverRegistrationForm'

// The driver's profile application: what is needed and how verification works, beside the six-step form.
// Everyone first makes an account with the basic sign-up form (name, email, password); a driver then completes the
// rest here, and an administrator approves it. Not signed in: openSignup('driver') opens that basic form.
// The older one-step registration (account and application together) is still used when no account is given.
export function DriverRegistrationPage({ signedIn, user, token, navigate, onRegistered, notify, openSignup, openSignIn }) {
  const isDriver = signedIn && user?.role === 'driver'
  // Whether this driver already has an application on file: 'loading', 'none' or 'filed'.
  const [filed, setFiled] = useState(isDriver ? 'loading' : 'none')
  useEffect(() => {
    if (!isDriver) return undefined
    let live = true
    setFiled('loading')
    driverApi.status(token).then((data) => { if (live) setFiled(data?.data?.registered ? 'filed' : 'none') })
      .catch(() => { if (live) setFiled('none') })
    return () => { live = false }
  }, [isDriver, token])

  const complete = async (body) => {
    await driverApi.complete(body, token)
    notify(t('Profile completed! Please wait until an administrator verifies your account.'))
    navigate('Driver status')
  }
  const submit = async (body) => {
    const data = await driverApi.register(body)
    // The account now exists, so nothing below may surface as a failed submission (a retry would only hit
    // "email already exists"). Without a sign-in in the reply, send them to sign in instead of a blank page.
    if (!data?.token || !data?.user) {
      notify(t('Your driver registration has been submitted. Please sign in to follow the review.'), 'info')
      navigate('Home')
      return
    }
    onRegistered(data.user, data.token)
    notify(t('Registration submitted! Please wait until an administrator verifies your account.'))
    navigate('Driver status')
  }

  return <div className="page inner-page dv-page">
    <section className="dv-hero">
      <div>
        {!isDriver && <button type="button" className="dv-back" onClick={() => navigate('Register')}><ArrowLeft size={15} /> {t('Choose account type')}</button>}
        <span className="dv-eyebrow"><BusFront size={14} /> {isDriver ? t('COMPLETE YOUR DRIVER PROFILE') : t('DRIVER REGISTRATION')}</span>
        <h1>{t('Drive with SmartCommute Dhaka.')}</h1>
        <p>{t('Register as a bus driver. An administrator verifies your licence and NID before your driver account is activated.')}</p>
      </div>
      <ol className="dv-hero-steps">
        <li><b>1</b><span>{t('Create your account')}</span></li>
        <li><b>2</b><span>{t('Complete your profile & documents')}</span></li>
        <li><b>3</b><span>{t('Admin verifies, then your dashboard opens')}</span></li>
      </ol>
    </section>

    {!signedIn && openSignup ? <div className="dv-panel dv-signed-in">
      <span className="dv-big-icon"><UserPlus size={26} /></span>
      <div><h2>{t('First, create your driver account')}</h2>
        <p>{t('Fill in the basic sign-up form: your name, email and a password. Then complete your driver profile here and send it for verification.')}</p></div>
      <button type="button" className="button button-green" onClick={() => openSignup('driver')}>{t('Create driver account')} <ArrowRight size={15} /></button>
      {openSignIn && <button type="button" className="button button-outline" onClick={openSignIn}>{t('Sign in')}</button>}
    </div> : signedIn && (!isDriver || filed === 'filed') ? <div className="dv-panel dv-signed-in">
      <span className="dv-big-icon"><UserCheck size={26} /></span>
      <div><h2>{t('You are signed in as {name}.', { name: user?.name || user?.email || '' })}</h2>
        <p>{isDriver ? t('Your driver application is already on file.') : t('Sign out first to register a separate driver account.')}</p></div>
      {isDriver && <button type="button" className="button button-green" onClick={() => navigate('Driver status')}>{t('See my application')}</button>}
    </div> : isDriver && filed === 'loading' ? <div className="dv-panel dv-center"><Loader2 size={20} className="dv-spin" /> {t('Loading your application…')}</div>
      : <div className="dv-layout">
      {isDriver ? <DriverRegistrationForm onSubmit={complete} account={user} /> : <DriverRegistrationForm onSubmit={submit} />}
      <aside className="dv-aside" aria-label={t('What you need')}>
        <div className="dv-panel">
          <h3>{t('What you need')}</h3>
          <ul className="dv-needs">
            <li><CreditCard size={18} /><span><b>{t('Driving licence')}</b><small>{t('Number, type, expiry date and a clear photo of the front')}</small></span></li>
            <li><IdCard size={18} /><span><b>{t('National ID (NID)')}</b><small>{t('Number and a clear photo of the front')}</small></span></li>
            <li><BusFront size={18} /><span><b>{t('Your current bus')}</b><small>{t('Name, operator and route')}</small></span></li>
          </ul>
        </div>
        <div className="dv-panel dv-panel-soft">
          <h3><Lock size={16} /> {t('Your privacy')}</h3>
          <p>{t('Licence and NID numbers are encrypted. Document photos are stored privately and are never public. Only administrators can view them to verify you.')}</p>
        </div>
        <div className="dv-panel dv-panel-soft">
          <h3><Clock3 size={16} /> {t('After you submit')}</h3>
          <p>{t('Your account starts as pending verification. You can sign in to follow the review, and you will be notified of the decision.')}</p>
          <p className="dv-small"><ShieldCheck size={14} /> {t('Bus assignment is confirmed separately by an administrator.')}</p>
        </div>
      </aside>
    </div>}
  </div>
}
