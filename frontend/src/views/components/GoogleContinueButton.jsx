import React, { useEffect, useRef, useState } from 'react'
import { getLang, t } from '../../models/i18n'

// The OAuth client ID of the "SmartCommute" Google Cloud project. It is public (it is in every page that shows the
// button); VITE_GOOGLE_CLIENT_ID overrides it for another project.
export const GOOGLE_CLIENT_ID = (import.meta.env.VITE_GOOGLE_CLIENT_ID || '688497769751-p0il6gpqlund90b3ufjn27hk76hgs6n3.apps.googleusercontent.com').trim()

const SCRIPT_URL = 'https://accounts.google.com/gsi/client'
let loading = null

// Loads Google Identity Services once for the whole app.
function loadGoogle() {
  if (window.google?.accounts?.id) return Promise.resolve(window.google)
  if (!loading) {
    loading = new Promise((resolve, reject) => {
      const script = document.createElement('script')
      script.src = `${SCRIPT_URL}?hl=${getLang() === 'bn' ? 'bn' : 'en'}`
      script.async = true
      script.defer = true
      script.onload = () => (window.google?.accounts?.id ? resolve(window.google) : reject(new Error('Google sign-in did not load.')))
      script.onerror = () => { loading = null; reject(new Error('Google sign-in did not load.')) }
      document.head.appendChild(script)
    })
  }
  return loading
}

// "Continue with Google": Google's own button. Pressing it lets the person pick any Google account, and Google hands
// back an ID token (onCredential) that the server checks. Without onCredential nothing is shown.
// below: the button sits under the form, with the "or" line above it. signIn: "Sign in with Google" wording.
export function GoogleContinueButton({ onCredential, orText = 'or', below = false, signIn = false, disabled = false }) {
  const holder = useRef(null)
  const callback = useRef(onCredential)
  callback.current = onCredential
  const [failed, setFailed] = useState(false)

  useEffect(() => {
    if (!onCredential || !GOOGLE_CLIENT_ID) return undefined
    let gone = false
    loadGoogle().then((google) => {
      if (gone || !holder.current) return
      google.accounts.id.initialize({
        client_id: GOOGLE_CLIENT_ID,
        callback: (response) => response?.credential && callback.current?.(response.credential),
        ux_mode: 'popup',
        context: signIn ? 'signin' : 'signup',
        itp_support: true,
      })
      holder.current.innerHTML = ''
      google.accounts.id.renderButton(holder.current, {
        type: 'standard', theme: 'outline', size: 'large', shape: 'rectangular', logo_alignment: 'center',
        text: signIn ? 'signin_with' : 'continue_with',
        width: Math.max(200, Math.min(400, Math.round(holder.current.getBoundingClientRect().width) || 320)),
        locale: getLang() === 'bn' ? 'bn' : 'en_US',
      })
    }).catch(() => { if (!gone) setFailed(true) })
    return () => { gone = true }
  }, [Boolean(onCredential), signIn, getLang()])

  if (!onCredential || !GOOGLE_CLIENT_ID) return null
  const or = <div className="google-auth-or"><span>{t(orText)}</span></div>
  return <div className={`google-auth${below ? ' is-below' : ''}${disabled ? ' is-busy' : ''}`}>
    {below && or}
    <div className="google-auth-slot" ref={holder} aria-label={t(signIn ? 'Sign in with Google' : 'Continue with Google')} />
    {failed && <p className="google-auth-note" role="status">{t('Google sign-in could not load. Check your connection and reload the page.')}</p>}
    {!below && or}
  </div>
}
